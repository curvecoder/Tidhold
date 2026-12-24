# Lancer les tests de sécurité

Le script `scripts/Test-Security.ps1` attaque une copie jetable de Tidhold avec OWASP ZAP, Nuclei et Schemathesis. Si
vous le lui demandez, il vérifie aussi avec testssl.sh la configuration TLS du frontal de votre serveur en production.
Lancez-le avant chaque version, ainsi qu'après toute modification de la connexion, des en-têtes ou des pages publiques.
Ces choix sont justifiés dans les ADR 0014 et 0053. Le script `scripts/Test-Fuzz.ps1` soumet quant à lui les analyseurs
eux-mêmes à du fuzzing (voir [Fuzzing des analyseurs](#fuzzing-des-analyseurs)).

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
     - celle qui redémarre le serveur, ce qui interromprait toutes les analyses ;
     - celles des emplacements de stockage et du déplacement des dossiers personnels : elles acceptent n'importe quel
       dossier de la machine, et les attaques pourraient alors écrire hors du dossier de données jetable.

     Les tests d'intégration couvrent ces routes. Leur liste, avec la raison de chaque exclusion, se trouve dans
     `security/excluded-routes.json`. Lors de la création des données de test, ces routes sont retirées du document
     d'API que ZAP importe, car la liste d'exclusion propre à ZAP n'arrête pas son analyse d'API de façon fiable. La
     même liste tient aussi les robots d'exploration de ZAP à l'écart de ces routes.
   - **Analyses de base ZAP** : contrôles passifs de l'interface et de la page d'un lien public.
   - **Nuclei** : tous ses modèles sauf ceux de déni de service, sur l'interface et la page du lien public. Le serveur
     d'interaction est désactivé (`-ni`) pour que rien ne sorte de la machine.
   - **Schemathesis** : des requêtes, valides ou non, construites à partir du même document d'API et envoyées avec la
     session de l'administrateur. Ses contrôles signalent les erreurs du serveur, les données invalides acceptées,
     l'authentification non exigée, l'objet d'un utilisateur renvoyé à un autre et les réponses qui s'écartent du
     document. Les routes WebDAV sont laissées de côté : le document donne leurs chemins sans leurs paramètres, et elles
     sont couvertes par les tests d'intégration et par litmus.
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
- Les images `zaproxy/zap-stable`, `projectdiscovery/nuclei`, `schemathesis/schemathesis:stable` et
  `ghcr.io/testssl/testssl.sh:3.2`. Docker les télécharge au premier lancement (environ 5 Go). Lors de son premier lancement, Nuclei télécharge aussi ses modèles depuis GitHub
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
| `-SchemathesisImage` | `schemathesis/schemathesis:stable` | Image de Schemathesis. |
| `-SchemathesisMaxExamples` | `50` | Nombre de requêtes que Schemathesis construit pour chaque opération et chaque phase. |
| `-SkipZap`, `-SkipNuclei`, `-SkipSchemathesis` | désactivés | Désactivent le scanner correspondant. |

## Lire le résultat

Le script se termine par un résumé, également écrit dans le fichier `summary.md` du dossier des rapports :

- **PASSED** (code de sortie 0) : tous les constats de risque égal ou supérieur à `-FailOn` ont été acceptés.
- **FAILED** (code de sortie 1) : le tableau **Blocking** liste les constats à corriger ou à accepter.
- **INCOMPLETE** (code de sortie 1) : un scanner s'est exécuté sans écrire de rapport. Ce qu'il couvre n'a donc pas été
  testé.
- **NOT RUN** (code de sortie 3) : aucun rapport n'a été trouvé, par exemple si vous avez passé à la fois `-SkipZap`,
  `-SkipNuclei` et `-SkipSchemathesis`. Rien n'a été analysé.

Les rapports complets se trouvent dans le même dossier : `zap-api.html`, `zap-baseline.html`, `zap-public.html` (à
ouvrir dans un navigateur), `nuclei.jsonl`, `schemathesis.xml`, `testssl.json`, ainsi que `server.log` et `security.log`, produits par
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

`tool` vaut `zap`, `nuclei`, `schemathesis` ou `testssl`. `id` est l'identifiant du plugin ZAP, du modèle Nuclei, le
code du contrôle Schemathesis (par exemple `ST101`) ou l'identifiant du contrôle testssl.sh, tel qu'il apparaît dans le
résumé. Les constats de Schemathesis sont classés selon ce que vérifie le contrôle :

- critiques : authentification non exigée ou objet d'un autre utilisateur (`ST401`, `ST402`) ;
- élevés : erreurs du serveur (`ST101`, `ST102`, `ST121`) et serveur qui ne répond plus ;
- moyens : données invalides acceptées (`ST201`, `ST203`, `ST301`) ;
- faibles : réponses qui s'écartent du document.

Le champ facultatif `where` limite l'acceptation aux constats dont l'emplacement contient la valeur indiquée.
Utilisez-le pour ce qui ne concerne que l'instance jetable, comme son certificat de développement
(`"where": "host.docker.internal"`) : le même constat relevé sur votre vrai frontal fera toujours échouer l'exécution.

Le fichier livré accepte de cette façon les quatre constats de testssl.sh obtenus avec `-TlsHost local` qui viennent du
certificat de développement et de la bibliothèque TLS de Windows : `cert_chain_of_trust`, `cert_revocation`,
`overall_grade` et `FS_KEMs`. Les acceptations qui ne correspondent plus à aucun constat sont listées à la fin du
résumé, pour que le fichier ne conserve pas d'entrées périmées.

## Fuzzing des analyseurs

Le script `scripts/Test-Fuzz.ps1` soumet les analyseurs de Tidhold à des entrées qu'AFL++ génère et transforme, en
s'orientant d'après le code que chaque entrée atteint. Les cibles sont les analyseurs qui lisent des octets choisis par
d'autres :

- les objets d'agenda et les contacts (`icalendar`, `vcard`) ;
- les fichiers d'agenda et de contacts (`calendar-file`, `contacts-file`) ;
- les corps des requêtes CalDAV et WebDAV (`pim-xml`, `dav-xml`) ;
- les chemins (`relative-path`) ;
- les fichiers de demande que tidholdctl remet au serveur (`recovery-order`, `nextcloud-order`) et la réponse du
  serveur à tidholdctl (`nextcloud-result`) ;
- les sauvegardes (`backup-status`, `backup-manifest`) ;
- les numéros de version (`release-version`) ;
- l'adresse et les clés de notification fournies par un navigateur (`push-device`).

```powershell
./scripts/Test-Fuzz.ps1
./scripts/Test-Fuzz.ps1 -Target vcard,icalendar -Seconds 900
./scripts/Test-Fuzz.ps1 -Seconds 7200 -Parallel 7
```

Les cinq minutes par cible du réglage par défaut suffisent pour vérifier une modification d'un analyseur. Avant une
version, lancez une campagne de plusieurs heures par cible : la dernière commande donne deux heures à chaque cible, sept
à la fois, soit environ quatre heures au total.

Le script publie `fuzz/Tidhold.Fuzz` pour Linux et construit l'image de `fuzz/Dockerfile` (AFL++ avec .NET et SharpFuzz,
environ 11 Go la première fois). Il passe ensuite les cibles une par une, chacune à partir de ses exemples de départ
rangés dans `fuzz/corpus/<cible>`.

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-Target` | toutes les cibles | Cibles à traiter. |
| `-Seconds` | `300` | Durée consacrée à chaque cible. |
| `-Parallel` | `1` | Nombre de cibles traitées en même temps, chacune dans son propre conteneur limité à un processeur. |
| `-TimeoutMilliseconds` | `5000` | Délai au-delà duquel une entrée est considérée comme bloquante. |
| `-Image` | `tidhold-fuzz` | Nom de l'image construite à partir de `fuzz/Dockerfile`. |
| `-OutputDirectory` | `<ARTIFACTS_ROOT>/Tidhold/fuzz/<date-heure>` | Dossier de sortie d'AFL++. |

Une entrée qui a fait lever à un analyseur une exception qu'il ne traite pas, ou qui l'a fait tourner au-delà du délai,
est copiée dans `fuzz/findings/<cible>`, et le script se termine avec le code 1. Le projet `tests/Tidhold.Fuzz.Tests`
rejoue à chaque compilation tous les exemples de départ et toutes ces entrées : tant que l'analyseur n'est pas corrigé,
`verify.ps1` échoue. Une fois la correction faite, gardez le fichier, qui sert alors de test de non-régression. Un
exemple qui atteint une partie d'un analyseur que les autres n'atteignent pas peut être ajouté à `fuzz/corpus/<cible>`.

## Tester le WebDAV avec un vrai client

`scripts/Test-WebDavClient.ps1` lance rclone, un vrai client WebDAV, contre un serveur jetable dans Docker. Il couvre ce
que les tests d'intégration ne peuvent qu'imiter : les requêtes qu'un client envoie réellement et sa réaction aux réponses
(ADR 0044). Il ne fait pas partie de `verify.ps1`. Lancez-le après toute modification des routes WebDAV, des étiquettes
d'entité, des écritures conditionnelles ou de la limite de dossier des mots de passe d'application.

```powershell
./scripts/Test-WebDavClient.ps1
```

Le script publie le serveur, le démarre sur un réseau Docker privé dans un conteneur limité à 1 processeur et 512 Mo, puis
crée un compte, un dossier `Phone`, un fichier hors de ce dossier et deux mots de passe d'application. L'un ouvre tout le
compte, l'autre seulement `Phone`. Il démarre ensuite rclone (image `rclone/rclone`) sur le même réseau. Le dépôt distant
est décrit par les variables d'environnement du backend `webdav` (`vendor` à `other`, mot de passe obscurci). Les
identifiants sont générés à chaque exécution et jamais affichés. Les conteneurs, le volume et le réseau sont supprimés à la
fin, même si une vérification échoue. Le code de sortie est 1 dès qu'une vérification échoue.

| Partie | Ce qui est vérifié |
|--------|--------------------|
| Opérations de base | `copyto` envoie un fichier, `lsjson` le liste avec sa taille, `cat` rend les mêmes octets, `moveto` le renomme, `deletefile` le supprime et le fichier arrive dans la corbeille. |
| Gros fichier | Un fichier de 50 Mo (`-LargeFileMegabytes`) revient avec le même SHA-256, et `rclone check --download` ne trouve aucune différence. |
| Limite de dossier | Avec le mot de passe limité, `lsf` à la racine ne montre que le contenu de `Phone`. Une écriture arrive dans `Phone`. `../`, les segments `..` encodés et un fichier hors du dossier sont refusés. `/dav-shares/` répond 404, alors qu'il répond 207 au mot de passe complet. |
| Étiquettes d'entité | `HEAD` et `PROPFIND` donnent la même étiquette forte. Un `PUT` ou un `DELETE` avec l'étiquette d'une version plus ancienne répond 412 et ne change rien. `If-None-Match: *` sur un fichier existant répond 412. Un `PUT` avec l'étiquette actuelle réussit. La même vérification passe par rclone avec `--header-upload "If-Match: <étiquette>"`. |
| Mot de passe détaché | Une fois `Phone` supprimé par l'API, le mot de passe limité reçoit 404 et rclone échoue. Recréer `Phone` ne le ramène pas, et le compte affiche le mot de passe comme détaché. |

Le comportement de rclone mérite d'être connu. Il n'envoie pas de `If-Match` de lui-même quand il écrase un fichier. Un
simple `rclone copy` remplace donc une version plus récente, dont le contenu remplacé reste parmi les versions. Avec
`--header-upload`, il porte l'étiquette qu'on lui donne. Sur un 412, il retente l'envoi deux fois puis échoue avec le code 1.
Après chaque tentative ratée, il supprime la destination, sans aucune condition. La version plus récente part alors dans la
corbeille. Le script le vérifie et l'écrit dans son journal.

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-Cpus`, `-MemoryMegabytes` | `1`, `512` | Limites du conteneur du serveur. |
| `-ClientCpus`, `-ClientMemoryMegabytes` | `0.5`, `256` | Limites du conteneur de rclone. |
| `-LargeFileMegabytes` | `50` | Taille du gros fichier. |
| `-SmallFileBytes` | `100000` | Taille du petit fichier. |
| `-HostPort` | `0` | Port de la machine hôte sur lequel le serveur répond. Avec `0`, le script prend un port libre. |
| `-Instance` | `tidhold-webdav` | Préfixe des noms des conteneurs, du réseau et du volume. |
| `-Subnet` | `172.31.251.0/24` | Plage d'adresses du réseau de test, que le serveur reçoit aussi comme réseau de proxys connus. |
| `-ServerImage` | `tidhold-load-server` | Image du serveur, construite par `scripts/Test-Load.ps1`. |
| `-RcloneImage` | `rclone/rclone:latest` | Image de rclone. |
| `-StartTimeoutSeconds` | `120` | Délai accordé au serveur pour répondre après son démarrage. |
| `-CommandTimeoutSeconds` | `600` | Délai accordé à chaque commande rclone. |
| `-SkipPublish` | désactivé | Réutilise la publication de l'exécution précédente. |
| `-OutputRoot` | `<ARTIFACTS_ROOT>/Tidhold/webdav-client` | Dossier du journal (`run.log`), des résultats (`results.json`) et des en-têtes envoyés par rclone (`rclone-*.dump.txt`, sans identifiants). |

Le script ne télécharge rien. Il faut Docker, le SDK .NET, l'image `rclone/rclone` et l'image `tidhold-load-server`, que
`scripts/Test-Load.ps1` construit à partir de `tests/load/server/Dockerfile`. Le serveur y est monté par-dessus, ce qui
évite de reconstruire l'image après une modification.
