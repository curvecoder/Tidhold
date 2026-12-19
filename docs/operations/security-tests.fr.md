# Lancer la suite de tests de sécurité

`scripts/Test-Security.ps1` attaque une copie jetable de Tidhold avec OWASP ZAP et Nuclei et, si on le lui demande, vérifie
la configuration TLS de votre frontal déployé avec testssl.sh. Lancez-le avant chaque version et après une modification de
la connexion, des en-têtes ou des pages publiques. La décision est consignée dans l'ADR 0014.

## Ce qu'il fait

1. Publie le serveur et le démarre sur `https://localhost:<port libre>` avec un dossier de données sous
   `<ARTIFACTS_ROOT>/Tidhold`. L'instance n'écoute que sur l'adresse de bouclage ; les conteneurs Docker l'atteignent par
   `host.docker.internal`. Les variables de votre shell qui la reconfigureraient (`TIDHOLD_SETTINGS`, `Tidhold__*`,
   `Kestrel__*`, `ASPNETCORE_*`) sont mises de côté pendant l'exécution puis rétablies.
2. L'alimente : un administrateur nommé `scanner` avec une application d'authentification, connecté avec deux facteurs, un
   dossier `Documents`, un fichier, un partage et un lien public. Le document OpenAPI est activé
   (`Tidhold:ApiDocument:Enabled`) pour que ZAP connaisse toutes les routes.
3. Lance les scanners :
   - **Analyse d'API ZAP** : attaques actives sur toutes les routes du document OpenAPI, connecté en administrateur. Sont
     exclues : les routes qui mettraient fin à la session du scanner (déconnexion, mot de passe, application
     d'authentification, codes de secours, clés d'accès), ainsi que les emplacements de stockage et les déplacements de
     dossiers personnels, qui acceptent n'importe quel dossier de la machine et permettraient aux attaques d'écrire hors du
     dossier de données jetable. Les tests d'intégration couvrent ces routes. La liste, avec la raison de chaque route, est
     dans `security/excluded-routes.json` : l'alimentation retire ces routes du document d'API que ZAP importe, car la
     liste d'exclusion de ZAP n'arrête pas de façon fiable son analyse d'API, et la même liste écarte ses robots
     d'exploration de ces routes.
   - **Analyses de base ZAP** : contrôles passifs de l'interface et de la page d'un lien public.
   - **Nuclei** : ses modèles, sauf déni de service, contre l'interface et la page du lien public, sans le serveur
     d'interaction (`-ni`), pour que rien ne sorte de la machine.
   - **testssl.sh**, seulement avec `-TlsHost` : protocoles, suites de chiffrement, certificat et failles TLS connues de
     l'hôte indiqué.
4. Vérifie que la session d'administrateur fonctionne toujours, pour que les analyses n'aient pas testé que l'écran de
   connexion, et qu'aucun emplacement de stockage hors du dossier de données n'a été déclaré. L'un ou l'autre échec arrête
   l'exécution.
5. Arrête l'instance, supprime son dossier de données et supprime `session.json`, qui contient le cookie de session du
   scanner.
6. Évalue les rapports : l'exécution échoue quand un constat de risque égal ou supérieur à `-FailOn` ne figure pas dans
   `security/accepted-findings.json`.

L'instance relève la limite de débit et le verrouillage de connexion pour que les scanners ne soient pas bloqués ; les
tests d'intégration vérifient ces protections.

## Prérequis

- Docker Desktop, démarré. Les conteneurs atteignent l'instance sur l'adresse de bouclage de l'hôte par
  `host.docker.internal`, que fournit Docker Desktop. Docker Engine sous Linux ne peut pas atteindre depuis ses conteneurs
  un serveur lié à l'adresse de bouclage : l'exécution s'arrête alors dès que le premier scanner ne peut pas se connecter.
- Le SDK .NET et Node.js, comme pour compiler le serveur.
- Le certificat de développement .NET, approuvé : `dotnet dev-certs https --trust`.
- Les images `zaproxy/zap-stable`, `projectdiscovery/nuclei` et `ghcr.io/testssl/testssl.sh:3.2`. Docker les télécharge au
  premier lancement (environ 5 Go). Nuclei télécharge aussi ses modèles depuis GitHub à son premier lancement et les garde
  dans le volume Docker `tidhold-nuclei`.

## Lancement

```powershell
./scripts/Test-Security.ps1
```

Avec le contrôle TLS de votre propre déploiement :

```powershell
./scripts/Test-Security.ps1 -TlsHost cloud.example.com
```

Ne donnez à `-TlsHost` qu'un hôte qui vous appartient : testssl.sh lui envoie de nombreuses négociations TLS.
`-TlsHost local` teste l'instance jetable elle-même, ce qui vérifie le script et les réglages TLS par défaut de Kestrel ;
derrière Nginx Proxy Manager, c'est le frontal que les visiteurs atteignent.

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-FailOn` | `medium` | Risque le plus bas qui fait échouer l'exécution s'il n'est pas accepté : `info`, `low`, `medium`, `high` ou `critical`. |
| `-TlsHost` | vide | Hôte, avec un `:port` facultatif, testé par testssl.sh. Vide saute testssl.sh ; `local` teste l'instance jetable. |
| `-ReportDirectory` | `<ARTIFACTS_ROOT>/Tidhold/security/<date-heure>` | Dossier des rapports. |
| `-StartTimeoutSeconds` | `90` | Délai accordé à l'instance pour répondre à `/health/ready`. |
| `-RequestTimeoutSeconds` | `100` | Délai accordé à chaque requête de l'alimentation. |
| `-ZapMaxScanMinutes` | `30` | Durée maximale de l'analyse active ; ZAP cesse d'attaquer au-delà. |
| `-ZapImage` | `zaproxy/zap-stable` | Image de ZAP. |
| `-NucleiImage` | `projectdiscovery/nuclei` | Image de Nuclei. |
| `-TestsslImage` | `ghcr.io/testssl/testssl.sh:3.2` | Image de testssl.sh. |
| `-NucleiVolume` | `tidhold-nuclei` | Volume Docker qui garde les modèles Nuclei d'une exécution à l'autre. |
| `-SkipZap`, `-SkipNuclei` | désactivés | Laissent un scanner de côté. |

## Lire le résultat

Le script se termine par un résumé, écrit aussi dans `summary.md` dans le dossier des rapports :

- **PASSED** (code de sortie 0) : aucun constat de risque égal ou supérieur à `-FailOn` n'est resté sans acceptation.
- **FAILED** (code de sortie 1) : le tableau **Blocking** liste les constats à corriger ou à accepter.
- **INCOMPLETE** (code de sortie 1) : un scanner a tourné sans écrire de rapport, donc ce qu'il couvre n'a pas été testé.
- **NOT RUN** (code de sortie 3) : aucun rapport n'a été trouvé, par exemple avec `-SkipZap` et `-SkipNuclei` à la fois.
  Rien n'a été analysé.

Les rapports complets restent à côté : `zap-api.html`, `zap-baseline.html`, `zap-public.html` (à ouvrir dans un
navigateur), `nuclei.jsonl`, `testssl.json`, ainsi que `server.log` et `security.log` de l'instance.

## Accepter un constat

Quand un constat n'est pas une faille de Tidhold (une règle de scanner qui ne s'applique pas, un en-tête posé par le proxy),
ajoutez-le à `security/accepted-findings.json` avec la raison, et relisez-le dans le commit comme du code :

```json
{
  "accepted": [
    { "tool": "zap", "id": "10049", "reason": "Pourquoi ce constat ne s'applique pas à Tidhold." }
  ]
}
```

`tool` vaut `zap`, `nuclei` ou `testssl` ; `id` est l'identifiant du plugin ZAP, du modèle Nuclei ou du contrôle
testssl.sh, tel qu'affiché dans le résumé. Un champ `where` facultatif limite l'acceptation aux constats dont
l'emplacement le contient. Utilisez-le pour ce qui ne concerne que l'instance jetable, comme son certificat de
développement (`"where": "host.docker.internal"`), pour que le même constat sur votre vrai frontal fasse toujours échouer
l'exécution. Le fichier livré accepte ainsi les quatre constats testssl.sh de `-TlsHost local` qui viennent du
certificat de développement et de la bibliothèque TLS de Windows : `cert_chain_of_trust`, `cert_revocation`,
`overall_grade` et `FS_KEMs`. Les acceptations qu'aucun constat ne rejoint plus sont listées à la fin du
résumé, pour que le fichier ne garde pas d'entrées périmées.
