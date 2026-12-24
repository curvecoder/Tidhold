# Lancer les tests de sécurité

Le script `scripts/Test-Security.ps1` attaque une copie jetable de Tidhold avec OWASP ZAP, Nuclei, Schemathesis et un
fuzzer WebDAV, CalDAV et CardDAV. Si vous le lui demandez, il vérifie aussi avec testssl.sh la configuration TLS du
frontal de votre serveur en production. Lancez-le avant chaque version, ainsi qu'après toute modification de la
connexion, des en-têtes ou des pages publiques. Ces choix sont justifiés dans les ADR 0014 et 0053. Le script
`scripts/Test-Fuzz.ps1` soumet quant à lui les analyseurs eux-mêmes à du fuzzing (voir
[Fuzzing des analyseurs](#fuzzing-des-analyseurs)). Les tests des droits d'accès, l'analyse statique et les tests de
mutation sont décrits dans
[Tests d'accès, analyse statique et tests de mutation](#tests-daccès-analyse-statique-et-tests-de-mutation).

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
     sont couvertes par le fuzzer WebDAV, les tests d'intégration et litmus.
   - **Fuzzer WebDAV** : des requêtes tirées d'une graine et envoyées à WebDAV, CalDAV et CardDAV, avec des mots de
     passe d'application (voir [Fuzzing de WebDAV, CalDAV et CardDAV](#fuzzing-de-webdav-caldav-et-carddav)). Il
     s'exécute sur la machine hôte, pas dans Docker.
   - **testssl.sh**, seulement avec `-TlsHost` : protocoles, suites de chiffrement, certificat et failles TLS connues
     de l'hôte indiqué.
4. Il vérifie que la session de l'administrateur fonctionne toujours, pour s'assurer que les analyses n'ont pas
   seulement testé l'écran de connexion. Il vérifie aussi qu'aucun emplacement de stockage n'a été déclaré hors du
   dossier de données. Si l'un de ces contrôles échoue, l'exécution s'arrête.
5. Il arrête l'instance, puis supprime son dossier de données et le fichier `session.json`, qui contient le cookie de
   session et le mot de passe du scanner.
6. Il évalue les rapports. L'exécution échoue si un constat de risque égal ou supérieur à `-FailOn` ne figure pas dans
   `security/accepted-findings.json`.

L'instance relève la limite de débit et le seuil de verrouillage de la connexion, pour que les scanners ne soient pas
bloqués. Ces protections sont vérifiées par les tests d'intégration.

## Prérequis

- Docker Desktop, démarré, sauf si ZAP, Nuclei et Schemathesis sont tous trois désactivés et que `-TlsHost` n'est pas
  indiqué. Les conteneurs accèdent à l'instance, sur l'adresse de bouclage de l'hôte, par `host.docker.internal`, que
  fournit Docker Desktop. Sous Linux, les conteneurs de Docker Engine ne peuvent pas joindre un serveur qui n'écoute que
  sur l'adresse de bouclage : l'exécution s'arrête alors dès que le premier scanner échoue à se connecter.
- Le SDK .NET et Node.js, comme pour compiler le serveur.
- Le certificat de développement .NET, approuvé : `dotnet dev-certs https --trust`.
- Les images `zaproxy/zap-stable`, `projectdiscovery/nuclei`, `schemathesis/schemathesis:stable` et
  `ghcr.io/testssl/testssl.sh:3.2`. Docker les télécharge au premier lancement (environ 5 Go). Au premier lancement,
  Nuclei télécharge aussi ses modèles depuis GitHub et les conserve dans le volume Docker `tidhold-nuclei`.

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
| `-SkipZap`, `-SkipNuclei`, `-SkipSchemathesis`, `-SkipDavFuzz` | désactivés | Désactivent le scanner correspondant. |
| `-DavFuzzSeconds` | `600` | Durée pendant laquelle le fuzzer WebDAV envoie des requêtes. |
| `-DavFuzzSeed` | tirée au hasard | Graine du fuzzer WebDAV. Le script l'affiche : redonnez-la pour renvoyer les mêmes requêtes. |
| `-DavFuzzTimeoutSeconds` | `30` | Délai au-delà duquel une requête du fuzzer WebDAV restée sans réponse compte comme un blocage. |

## Lire le résultat

Le script se termine par un résumé, également écrit dans le fichier `summary.md` du dossier des rapports :

- **PASSED** (code de sortie 0) : tous les constats de risque égal ou supérieur à `-FailOn` ont été acceptés.
- **FAILED** (code de sortie 1) : le tableau **Blocking** liste les constats à corriger ou à accepter.
- **INCOMPLETE** (code de sortie 1) : un scanner s'est exécuté sans écrire de rapport. Ce qu'il couvre n'a donc pas été
  testé.
- **NOT RUN** (code de sortie 3) : aucun rapport n'a été trouvé, par exemple si vous avez passé à la fois `-SkipZap`,
  `-SkipNuclei`, `-SkipSchemathesis` et `-SkipDavFuzz`. Rien n'a été analysé.

Les rapports détaillés se trouvent dans le même dossier : `zap-api.html`, `zap-baseline.html`, `zap-public.html` (à
ouvrir dans un navigateur), `nuclei.jsonl`, `schemathesis.xml`, `dav-fuzz.json` accompagné des requêtes à rejouer
rangées dans `dav-fuzz/`, `testssl.json`, ainsi que `server.log` et `security.log`, produits par l'instance.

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

`tool` vaut `zap`, `nuclei`, `schemathesis`, `dav-fuzz` ou `testssl`. `id` est, selon l'outil, l'identifiant du
plugin ZAP, l'identifiant du modèle Nuclei, le code du contrôle Schemathesis (par exemple `ST101`), le type de constat
du fuzzer WebDAV (par exemple `dav-500`) ou l'identifiant du contrôle testssl.sh, tel qu'il apparaît dans le résumé.

Le risque d'un constat de Schemathesis dépend de ce que vérifie le contrôle :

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

## Fuzzing de WebDAV, CalDAV et CardDAV

Schemathesis ne connaît que les routes du document d'API, où WebDAV ne figure pas. L'étape « WebDAV protocol fuzzing »
comble ce manque avec la commande `dav-fuzz` de `tools/Tidhold.SecurityScan`, lancée depuis la machine hôte contre
l'instance jetable :

1. Avec la session et le mot de passe du scanner, elle crée deux mots de passe d'application, l'un pour les fichiers,
   l'autre pour les agendas et les contacts. Elle crée aussi un agenda et un carnet d'adresses, que visent ensuite ses
   requêtes `REPORT` et ses envois.
2. Elle dépose dans le sous-dossier `dav-fuzz/` du dossier des rapports un fichier témoin, qui contient un jeton tiré au
   hasard.
3. Pendant `-DavFuzzSeconds`, elle envoie une requête à la fois, tirée de la graine `-DavFuzzSeed` :
   - les méthodes de WebDAV, CalDAV et CardDAV (`PROPFIND`, `PROPPATCH`, `MKCOL`, `MKCALENDAR`, `REPORT`, `LOCK`,
     `UNLOCK`, `COPY`, `MOVE`, `PUT`, `DELETE` et les autres), ainsi que des méthodes inconnues.
   - des chemins sous `/dav`, `/dav-shares/<partage>`, `/dav-calendars`, `/dav-contacts`, `/dav-principal` et les
     adresses `.well-known`, modifiés de temps à autre pour tenter d'en sortir : `..` et `%2e%2e`, `%2f`, barres
     obliques inverses, `%00`, barres doublées, segments très longs, Unicode et UTF-8 invalide, noms d'autres partages.
   - les en-têtes `Depth`, `Destination`, `Overwrite`, `If`, `Lock-Token`, `Timeout`, `Range`, `If-Match` et
     `If-None-Match`, valides ou non, avec les jetons de verrou que le serveur a délivrés pendant l'exécution.
   - des corps XML pour chaque rapport et chaque requête de propriétés, des objets iCalendar et vCard et des octets
     aléatoires. Ils sont d'abord valides, puis tronqués, profondément imbriqués, garnis d'UTF-8 invalide, d'un texte
     énorme, d'espaces de noms inconnus, d'une entité qui se démultiplie ou d'une entité externe qui désigne le fichier
     témoin. La plupart restent sous les limites du serveur, quelques-uns les dépassent.
   - le plus souvent avec le bon mot de passe d'application, parfois avec l'autre, avec un en-tête `Authorization`
     abîmé ou sans en-tête du tout.
4. À la fin, elle vérifie que l'instance répond toujours à `/health/ready`. Elle vérifie aussi que rien n'est apparu à
   la racine du dossier de données que le serveur ne crée pas lui-même, ni aux alentours sous un nom choisi par le
   fuzzer.

Toutes les 250 requêtes, le fuzzer recrée le dossier et le fichier de départ, que ses propres `DELETE` et `MOVE` font
disparaître.

| Id | Risque | Levé quand |
|----|--------|------------|
| `dav-500` | élevé | Le serveur a répondu 500. |
| `dav-5xx` | élevé | Le serveur a répondu un autre code 5xx, que son code ne renvoie jamais volontairement. Sont attendus : 502 à un `COPY` ou un `MOVE` vers un autre espace WebDAV, 507 quand l'espace est plein, 503 à un `LOCK` au-delà du nombre de verrous permis au compte et 503 accompagné de `Retry-After`. |
| `dav-hang` | moyen | Aucune réponse n'est arrivée dans le délai `-DavFuzzTimeoutSeconds`, ou la connexion a été perdue. Une connexion perdue pendant l'envoi d'un corps de plus de 16 Kio, la plus petite limite d'une route, est attendue : le serveur peut refuser la requête sans lire son corps. |
| `dav-xxe` | critique | Une réponse contenait le jeton du fichier témoin : une entité XML a lu un fichier du serveur. |
| `dav-unready` | élevé | L'instance ne répondait plus à `/health/ready` après l'exécution. |
| `dav-bounds` | élevé | L'exécution a écrit hors du compte. |

Chaque constat n'apparaît qu'une fois par type, méthode, code de réponse et route, avec le nombre de requêtes qui l'ont
provoqué. La première d'entre elles est conservée dans `dav-fuzz/<id>-<numéro>.http`, et son corps à côté, dans
`<id>-<numéro>.body`. L'erreur telle que le serveur l'a consignée, avec sa pile d'appels, se trouve dans le fichier
`server.log` du dossier des rapports.

Pour rejouer une requête, démarrez une instance comme le fait le script, ou gardez celle d'une exécution. Ouvrez ensuite
le fichier `.http` dans Visual Studio, dans Rider ou dans VS Code avec l'extension REST Client. Donnez à `@origin`
l'adresse de l'instance. Remplacez `[redacted]` par le mot `Basic`, un espace, puis l'encodage Base64 de
`scanner:<mot de passe d'application>`, avec un mot de passe de la portée que nomme le fichier. Ces fichiers ne
contiennent jamais de mot de passe d'application ni de cookie. Avec curl, reprenez la méthode, le chemin et les en-têtes
indiqués dans le fichier, puis ajoutez `--data-binary @<id>-<numéro>.body` et `--path-as-is`, pour que curl ne résolve
pas les segments `..` envoyés par le fuzzer.

Pour renvoyer toute l'exécution, redonnez au script la même valeur de `-DavFuzzSeed`. Les requêtes arrivent dans le même
ordre. Seuls changent les adresses de l'agenda et du carnet d'adresses et les jetons de verrou, car chaque instance
choisit les siens. Le nombre de requêtes envoyées en `-DavFuzzSeconds` dépend, lui, de la machine.

## Fuzzing des analyseurs

Le script `scripts/Test-Fuzz.ps1` soumet les analyseurs de Tidhold à des entrées qu'AFL++ génère et transforme, en se
guidant sur le code que chaque entrée atteint. Les cibles sont les analyseurs qui lisent des octets choisis par
d'autres :

- les objets d'agenda et les contacts (`icalendar`, `vcard`) ;
- les fichiers d'agenda et de contacts (`calendar-file`, `contacts-file`) ;
- les corps des requêtes CalDAV et WebDAV (`pim-xml`, `dav-xml`) ;
- les chemins (`relative-path`) ;
- les fichiers de demande que tidholdctl remet au serveur (`recovery-order`, `nextcloud-order`) et la réponse du
  serveur à tidholdctl (`nextcloud-result`) ;
- les sauvegardes (`backup-status`, `backup-manifest`) ;
- les numéros de version (`release-version`) ;
- l'adresse et les clés de notification fournies par un navigateur (`push-device`) ;
- les identifiants WebDAV et les en-têtes `Destination` et `If` (`dav-credentials`, `dav-destination`, `dav-if`) ;
- les codes de langue (`language`) ;
- les valeurs qu'un administrateur saisit dans les réglages (`admin-values`) ;
- l'adresse d'un serveur Nextcloud (`nextcloud-address`) ;
- les archives de version, extraites dans un dossier jetable, avec un échec dès qu'une entrée atterrit hors de ce
  dossier (`release-archive`).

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

Quand une entrée provoque dans un analyseur une exception qu'il ne gère pas, ou le fait dépasser le délai, elle est
copiée dans `fuzz/findings/<cible>` et le script se termine avec le code 1. Le projet `tests/Tidhold.Fuzz.Tests` rejoue
à chaque compilation tous les exemples de départ et toutes ces entrées. Tant que l'analyseur n'est pas corrigé,
`verify.ps1` échoue. Une fois la correction faite, gardez le fichier : il sert de test de non-régression. Vous pouvez
ajouter à `fuzz/corpus/<cible>` un exemple qui atteint une partie d'un analyseur que les autres n'atteignent pas.

## Tests d'accès, analyse statique et tests de mutation

Les scanners et les fuzzers voient ce que voit quelqu'un de l'extérieur. Ils ne savent pas qu'un fichier appartient à
un compte et pas à un autre. Quatre contrôles de plus couvrent ce terrain (ADR 0057).

**Matrice d'autorisation.** `tests/Tidhold.Server.Tests/Authorization` s'exécute dans `verify.ps1`. Elle relève toutes les
routes du serveur en marche et appelle chacune avec les identifiants et les chemins d'un autre compte : depuis un autre
compte connecté, avec un jeton d'API, en lecteur d'un partage et sans session, soit environ 14 000 requêtes. Aucune
réponse ne doit montrer ni modifier ce que possède le propriétaire, et aucune ne doit être une erreur du serveur. Deux
autres tests vérifient qu'un jeton auquel manque un droit est refusé sur toutes les routes qui l'exigent, et qu'un jeton
n'atteint jamais une route réservée à l'interface. Un troisième envoie les douze méthodes WebDAV vers les fichiers, les
partages, les agendas et les carnets d'adresses d'un autre compte. Une nouvelle route est testée dès son ajout, sans
toucher aux tests.

**Analyse statique.** `scripts/Test-StaticAnalysis.ps1` lance Semgrep CE dans Docker et CodeQL avec ses requêtes
`security-extended`, sur le C# et sur le TypeScript de l'interface. Lancez-le avant chaque version.

```powershell
./scripts/Test-StaticAnalysis.ps1 -CodeQL <chemin de codeql.exe>
```

Le script n'installe pas CodeQL. Téléchargez l'archive dans les versions publiées de `github/codeql-action`, comparez son
SHA-256 à la somme publiée, puis donnez le chemin de `codeql.exe` (`codeql` sous Linux). Chaque résultat est corrigé, ou
inscrit dans `security/accepted-sast.json` avec l'outil, la règle, le fichier et la raison. Un résultat qui n'est ni
corrigé ni inscrit fait sortir le script avec le code 1. CodeQL ne lit pas les composants Svelte : c'est pourquoi
`tests/Tidhold.Architecture.Tests` interdit le HTML brut dans l'interface (`{@html}`, `innerHTML`, `eval` et
apparentés).

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-CodeQL` | `codeql` | Chemin de la commande CodeQL. |
| `-SemgrepImage` | `semgrep/semgrep:latest` | Image de Semgrep CE. |
| `-SemgrepConfig` | `p/csharp`, `p/typescript`, `p/javascript`, `p/secrets`, `p/owasp-top-ten`, `p/dockerfile` | Jeux de règles de Semgrep. |
| `-SkipSemgrep`, `-SkipCodeQL` | désactivé | Laisse de côté l'un des deux outils. |
| `-OutputDirectory` | `<ARTIFACTS_ROOT>/Tidhold/sast/<date-heure>` | Dossier des rapports et des bases CodeQL. |

Semgrep s'exécute sans envoyer de statistiques et lit les sources montées en lecture seule. Rien du code ne quitte la
machine, hormis le téléchargement des jeux de règles.

**Tests de mutation.** Stryker.NET modifie le code des fichiers qui décident des accès (contrôle des chemins, accès aux
fichiers, partages, liens publics, droits des jetons), une modification à la fois, et lance les tests qui le couvrent.
Une modification qu'aucun test ne remarque révèle un contrôle que les tests ne protègent pas. Lancez-le avant chaque
version, seul, car il utilise les sorties de compilation. Lancez-le depuis le projet de tests du serveur, pour laisser de
côté les tests de navigateur :

```powershell
cd tests/Tidhold.Server.Tests
dotnet tool run dotnet-stryker --config-file ../../stryker-config.json --output <dossier>
```

La liste des fichiers est dans `stryker-config.json`. Ouvrez `reports/mutation-report.html` dans le dossier de sortie et
regardez d'abord les mutants survivants. Stryker relie un mutant aux tests qui exécutent son code dans le processus de
test. Le code que seul le serveur de test exécute, comme `FileRequestResolver` ou `ShareAccessReader`, apparaît « sans
couverture » alors que la matrice d'autorisation l'appelle sur chaque route : c'est une absence de mesure, pas une
absence de test.

**Revue adverse.** Avant chaque version, des revues indépendantes lisent chacune un domaine (connexion, fichiers et
partages, liens publics, WebDAV, installation et mises à jour) avec une seule consigne : trouver un moyen d'entrer.
Chaque constat devient un test qui échoue avant la correction.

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
compte, l'autre seulement `Phone`. Il démarre ensuite rclone (image `rclone/rclone`) sur le même réseau. Le stockage
distant est défini par les variables d'environnement du backend `webdav` (`vendor` à `other`, mot de passe obscurci). Les
identifiants sont générés à chaque exécution et jamais affichés. Les conteneurs, le volume et le réseau sont supprimés à la
fin, même si une vérification échoue. Le code de sortie est 1 dès qu'une vérification échoue.

| Partie | Ce qui est vérifié |
|--------|--------------------|
| Opérations de base | `copyto` envoie un fichier, `lsjson` le liste avec sa taille, `cat` rend les mêmes octets, `moveto` le renomme, `deletefile` le supprime et le fichier arrive dans la corbeille. |
| Gros fichier | Un fichier de 50 Mo (`-LargeFileMegabytes`) revient avec le même SHA-256, et `rclone check --download` ne trouve aucune différence. |
| Limite de dossier | Avec le mot de passe limité, `lsf` à la racine ne montre que le contenu de `Phone`. Une écriture arrive dans `Phone`. `../`, les segments `..` encodés et un fichier hors du dossier sont refusés. `/dav-shares/` répond 404, alors qu'il répond 207 au mot de passe qui ouvre tout le compte. |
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
