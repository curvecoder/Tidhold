# Lancer les tests de sécurité

Le script `scripts/Test-Security.ps1` attaque une copie jetable de Tidhold avec OWASP ZAP et Nuclei. Si vous le lui
demandez, il vérifie aussi avec testssl.sh la configuration TLS du frontal de votre serveur en production. Lancez-le
avant chaque version, ainsi qu'après toute modification de la connexion, des en-têtes ou des pages publiques. Ce choix
est justifié dans l'ADR 0014.

## Ce que fait le script

1. Il publie le serveur et le démarre sur `https://localhost:<port libre>`, avec un dossier de données placé sous
   `<ARTIFACTS_ROOT>/Tidhold`. L'instance n'écoute que sur l'adresse de bouclage. Les conteneurs Docker y accèdent par
   `host.docker.internal`. Les variables de votre shell qui modifieraient sa configuration (`TIDHOLD_SETTINGS`,
   `Tidhold__*`, `Kestrel__*`, `ASPNETCORE_*`) sont mises de côté pendant l'exécution, puis rétablies.
2. Il crée des données de test : un administrateur nommé `scanner`, doté d'une application d'authentification et
   connecté avec deux facteurs, un dossier `Documents`, un fichier, un partage et un lien public. Il active aussi le
   document OpenAPI (`Tidhold:ApiDocument:Enabled`), pour que ZAP connaisse toutes les routes.
3. Il lance les scanners :
   - **Analyse d'API ZAP** : attaques actives sur toutes les routes du document OpenAPI, avec la session de
     l'administrateur. Certaines routes sont exclues :
     - celles qui mettraient fin à la session du scanner (déconnexion, mot de passe, application d'authentification,
       codes de secours, clés d'accès) ;
     - celles des emplacements de stockage et du déplacement des dossiers personnels : elles acceptent n'importe quel
       dossier de la machine, et les attaques pourraient alors écrire hors du dossier de données jetable.

     Les tests d'intégration couvrent ces routes. Leur liste, avec la raison de chaque exclusion, se trouve dans
     `security/excluded-routes.json`. Lors de la création des données de test, ces routes sont retirées du document
     d'API que ZAP importe, car la liste d'exclusion propre à ZAP n'arrête pas son analyse d'API de façon fiable. La
     même liste tient aussi les robots d'exploration de ZAP à l'écart de ces routes.
   - **Analyses de base ZAP** : contrôles passifs de l'interface et de la page d'un lien public.
   - **Nuclei** : tous ses modèles sauf ceux de déni de service, sur l'interface et la page du lien public. Le serveur
     d'interaction est désactivé (`-ni`) pour que rien ne sorte de la machine.
   - **testssl.sh**, seulement avec `-TlsHost` : protocoles, suites de chiffrement, certificat et failles TLS connues
     de l'hôte indiqué.
4. Il vérifie que la session de l'administrateur fonctionne toujours, pour s'assurer que les analyses n'ont pas
   seulement testé l'écran de connexion. Il vérifie aussi qu'aucun emplacement de stockage n'a été déclaré hors du
   dossier de données. Si l'un de ces contrôles échoue, l'exécution s'arrête.
5. Il arrête l'instance, puis supprime son dossier de données et le fichier `session.json`, qui contient le cookie de
   session du scanner.
6. Il évalue les rapports. L'exécution échoue si un constat de risque égal ou supérieur à `-FailOn` ne figure pas dans
   `security/accepted-findings.json`.

L'instance relève la limite de débit et le seuil de verrouillage de la connexion, pour que les scanners ne soient pas
bloqués. Ces protections sont vérifiées par les tests d'intégration.

## Prérequis

- Docker Desktop, démarré. Les conteneurs accèdent à l'instance, sur l'adresse de bouclage de l'hôte, par
  `host.docker.internal`, que fournit Docker Desktop. Sous Linux, depuis ses conteneurs, Docker Engine ne peut pas
  joindre un serveur qui n'écoute que sur l'adresse de bouclage : l'exécution s'arrête alors dès que le premier scanner
  échoue à se connecter.
- Le SDK .NET et Node.js, comme pour compiler le serveur.
- Le certificat de développement .NET, approuvé : `dotnet dev-certs https --trust`.
- Les images `zaproxy/zap-stable`, `projectdiscovery/nuclei` et `ghcr.io/testssl/testssl.sh:3.2`. Docker les télécharge
  au premier lancement (environ 5 Go). Lors de son premier lancement, Nuclei télécharge aussi ses modèles depuis GitHub
  et les conserve dans le volume Docker `tidhold-nuclei`.

## Lancement

```powershell
./scripts/Test-Security.ps1
```

Pour ajouter le contrôle TLS de votre propre serveur :

```powershell
./scripts/Test-Security.ps1 -TlsHost cloud.example.com
```

N'indiquez dans `-TlsHost` qu'un hôte qui vous appartient : testssl.sh lui envoie un grand nombre de négociations TLS.
`-TlsHost local` teste l'instance jetable elle-même, ce qui vérifie le script et les réglages TLS par défaut de
Kestrel. Derrière Nginx Proxy Manager, c'est toutefois le frontal que les visiteurs atteignent.

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-FailOn` | `medium` | Niveau de risque le plus bas qui fait échouer l'exécution si le constat n'est pas accepté : `info`, `low`, `medium`, `high` ou `critical`. |
| `-TlsHost` | vide | Hôte testé par testssl.sh, avec un `:port` facultatif. Vide, testssl.sh n'est pas lancé. `local` teste l'instance jetable. |
| `-ReportDirectory` | `<ARTIFACTS_ROOT>/Tidhold/security/<date-heure>` | Dossier des rapports. |
| `-StartTimeoutSeconds` | `90` | Délai accordé à l'instance pour répondre à `/health/ready`. |
| `-RequestTimeoutSeconds` | `100` | Délai accordé à chaque requête lors de la création des données de test. |
| `-ZapMaxScanMinutes` | `30` | Durée maximale de l'analyse active. Au-delà, ZAP cesse ses attaques. |
| `-ZapImage` | `zaproxy/zap-stable` | Image de ZAP. |
| `-NucleiImage` | `projectdiscovery/nuclei` | Image de Nuclei. |
| `-TestsslImage` | `ghcr.io/testssl/testssl.sh:3.2` | Image de testssl.sh. |
| `-NucleiVolume` | `tidhold-nuclei` | Volume Docker qui conserve les modèles de Nuclei d'une exécution à l'autre. |
| `-SkipZap`, `-SkipNuclei` | désactivés | Écartent un scanner. |

## Lire le résultat

Le script se termine par un résumé, également écrit dans le fichier `summary.md` du dossier des rapports :

- **PASSED** (code de sortie 0) : tous les constats de risque égal ou supérieur à `-FailOn` ont été acceptés.
- **FAILED** (code de sortie 1) : le tableau **Blocking** liste les constats à corriger ou à accepter.
- **INCOMPLETE** (code de sortie 1) : un scanner s'est exécuté sans écrire de rapport. Ce qu'il couvre n'a donc pas été
  testé.
- **NOT RUN** (code de sortie 3) : aucun rapport n'a été trouvé, par exemple si vous avez passé à la fois `-SkipZap` et
  `-SkipNuclei`. Rien n'a été analysé.

Les rapports complets se trouvent dans le même dossier : `zap-api.html`, `zap-baseline.html`, `zap-public.html` (à
ouvrir dans un navigateur), `nuclei.jsonl`, `testssl.json`, ainsi que `server.log` et `security.log`, produits par
l'instance.

## Accepter un constat

Si un constat ne correspond pas à une faille de Tidhold (une règle de scanner qui ne s'applique pas, un en-tête ajouté
par le proxy), ajoutez-le à `security/accepted-findings.json` avec sa justification. Relisez ce changement dans le
commit avec autant de soin que du code :

```json
{
  "accepted": [
    { "tool": "zap", "id": "10049", "reason": "Pourquoi ce constat ne s'applique pas à Tidhold." }
  ]
}
```

`tool` vaut `zap`, `nuclei` ou `testssl`. `id` est l'identifiant du plugin ZAP, du modèle Nuclei ou du contrôle
testssl.sh, tel qu'il apparaît dans le résumé. Le champ facultatif `where` limite l'acceptation aux constats dont
l'emplacement contient la valeur indiquée. Utilisez-le pour ce qui ne concerne que l'instance jetable, comme son
certificat de développement (`"where": "host.docker.internal"`) : le même constat relevé sur votre vrai frontal fera
toujours échouer l'exécution.

Le fichier livré accepte de cette façon les quatre constats de testssl.sh obtenus avec `-TlsHost local` qui viennent du
certificat de développement et de la bibliothèque TLS de Windows : `cert_chain_of_trust`, `cert_revocation`,
`overall_grade` et `FS_KEMs`. Les acceptations qui ne correspondent plus à aucun constat sont listées à la fin du
résumé, pour que le fichier ne conserve pas d'entrées périmées.
