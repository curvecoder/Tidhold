# Lancer les tests de sécurité

[Documentation](../README.fr.md) · [English version](security-tests.md)

Ces tests attaquent Tidhold pour trouver ses failles avant quelqu'un d'autre. Ils se lancent sur votre machine, contre
une copie jetable du serveur, sans toucher à vos données.

Le script principal est `scripts/Test-Security.ps1`. Lancez-le avant chaque version, et après toute modification de la
connexion, des en-têtes ou des pages publiques. Il utilise OWASP ZAP, Nuclei, Schemathesis et un fuzzer WebDAV, CalDAV
et CardDAV. Si vous le demandez, testssl.sh contrôle aussi la configuration TLS de votre serveur en production.

Les autres tests ont chacun leur partie plus bas :

- `scripts/Test-Fuzz.ps1` envoie des entrées déformées aux analyseurs eux-mêmes
  ([Fuzzing des analyseurs](#fuzzing-des-analyseurs)).
- D'autres outils contrôlent les droits d'accès, relisent le code et vérifient les tests eux-mêmes ([Tests d'accès,
  analyse statique et tests de mutation](#tests-daccès-analyse-statique-et-tests-de-mutation)).

Les ADR 0014 et 0053 expliquent ces choix.

## Ce que fait le script

1. Il publie le serveur et le démarre sur `https://localhost:<port libre>`, avec un dossier de données placé sous
   `<ARTIFACTS_ROOT>/Tidhold`. Cette instance n'écoute que sur l'adresse de bouclage, et les conteneurs Docker y
   accèdent par `host.docker.internal`. Certaines variables de votre shell changeraient sa configuration
   (`TIDHOLD_SETTINGS`, `Tidhold__*`, `Kestrel__*`, `ASPNETCORE_*`). Le script les met de côté, puis les rétablit à la
   fin.
2. Il crée de quoi tester : un dossier `Documents`, un fichier, un partage, un lien public et un administrateur nommé
   `scanner`, connecté avec un mot de passe et une application d'authentification. Il active aussi le document OpenAPI
   (`Tidhold:ApiDocument:Enabled`), où ZAP trouve la liste des routes.
3. Il lance les scanners :
   - **Analyse d'API ZAP** : ZAP attaque les routes du document OpenAPI, avec la session de l'administrateur.
     Quelques-unes sont exclues :
     - celles qui mettraient fin à la session du scanner (déconnexion, mot de passe, application d'authentification,
       codes de secours, clés d'accès) ;
     - celle qui redémarre le serveur, ce qui interromprait toutes les analyses ;
     - celles des emplacements de stockage et du déplacement des dossiers personnels : elles acceptent n'importe quel
       dossier de la machine, et une attaque pourrait écrire hors du dossier de données jetable.

     Les tests d'intégration couvrent ces routes. `security/excluded-routes.json` en donne la liste et la raison. Le
     script les retire du document d'API que ZAP importe, car la liste d'exclusion de ZAP n'arrête pas toujours son
     analyse d'API. Cette même liste tient aussi à l'écart les robots d'exploration de ZAP.
   - **Analyses de base ZAP** : ZAP observe l'interface et la page d'un lien public, sans les attaquer.
   - **Nuclei** : il essaie tous ses modèles sur l'interface et la page du lien public, sauf ceux de déni de service.
     Son serveur d'interaction est désactivé (`-ni`), pour que rien ne sorte de la machine.
   - **Schemathesis** : il construit des requêtes, valides ou non, à partir du même document d'API, et les envoie avec
     la session de l'administrateur. Il signale les erreurs du serveur, les données invalides acceptées,
     l'authentification non exigée, l'objet d'un utilisateur renvoyé à un autre et les réponses qui s'écartent du
     document. Il laisse de côté les routes WebDAV, dont le document ne donne que les chemins, sans les paramètres. Le
     fuzzer WebDAV, les tests d'intégration et litmus s'en chargent.
   - **Fuzzer WebDAV** : il envoie à WebDAV, CalDAV et CardDAV des requêtes tirées d'une graine, avec des mots de passe
     d'application (voir [Fuzzing de WebDAV, CalDAV et CardDAV](#fuzzing-de-webdav-caldav-et-carddav)). Il s'exécute sur
     la machine hôte, pas dans Docker.
   - **testssl.sh**, seulement avec `-TlsHost` : il contrôle les protocoles, les suites de chiffrement, le certificat et
     les failles TLS connues de l'hôte indiqué.
4. Il vérifie que les analyses ont servi à quelque chose. La session de l'administrateur doit fonctionner encore, sinon
   les outils n'ont peut-être vu que l'écran de connexion. Aucun emplacement de stockage ne doit avoir été déclaré hors
   du dossier de données. Si l'un de ces contrôles échoue, l'exécution s'arrête.
5. Il arrête l'instance, puis supprime son dossier de données et le fichier `session.json`, qui contient le cookie de
   session et le mot de passe du scanner.
6. Il lit les rapports. Si un constat atteint le niveau de risque `-FailOn` et ne figure pas dans
   `security/accepted-findings.json`, l'exécution échoue.

Pour que les scanners ne soient pas bloqués, l'instance accepte plus de requêtes et plus d'échecs de connexion qu'un
vrai serveur. Ce sont les tests d'intégration qui vérifient ces protections.

## Prérequis

- Docker Desktop, démarré. Vous pouvez vous en passer si vous désactivez à la fois ZAP, Nuclei et Schemathesis, sans
  indiquer `-TlsHost`. Docker Engine sous Linux ne convient pas : ses conteneurs ne peuvent pas joindre un serveur qui
  n'écoute que sur l'adresse de bouclage de l'hôte, et l'exécution s'arrête au premier scanner. Docker Desktop leur en
  donne l'accès par `host.docker.internal`.
- Le SDK .NET et Node.js, comme pour compiler le serveur.
- Le certificat de développement .NET, approuvé : `dotnet dev-certs https --trust`.
- Une connexion à Internet au premier lancement. Docker télécharge alors les images `zaproxy/zap-stable`,
  `projectdiscovery/nuclei`, `schemathesis/schemathesis:stable` et `ghcr.io/testssl/testssl.sh:3.2` (environ 5 Go).
  Nuclei télécharge ses modèles depuis GitHub et les garde dans le volume Docker `tidhold-nuclei`.

## Lancement

```powershell
./scripts/Test-Security.ps1
```

Pour ajouter le contrôle TLS de votre propre serveur :

```powershell
./scripts/Test-Security.ps1 -TlsHost cloud.example.com
```

N'indiquez dans `-TlsHost` qu'un hôte qui vous appartient : testssl.sh lui envoie un grand nombre de négociations TLS.
Choisissez l'adresse que vos visiteurs utilisent, donc celle de Nginx Proxy Manager si Tidhold est derrière lui. Avec
`-TlsHost local`, vous testez l'instance jetable. Cela sert seulement à vérifier le script et les réglages TLS par
défaut de Kestrel.

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-FailOn` | `medium` | Niveau de risque à partir duquel un constat non accepté fait échouer l'exécution : `info`, `low`, `medium`, `high` ou `critical`. |
| `-TlsHost` | vide | Hôte testé par testssl.sh, avec un `:port` facultatif. Vide, testssl.sh n'est pas lancé. `local` teste l'instance jetable. |
| `-ReportDirectory` | `<ARTIFACTS_ROOT>/Tidhold/security/<date-heure>` | Dossier des rapports. |
| `-StartTimeoutSeconds` | `90` | Délai accordé à l'instance pour répondre à `/health/ready`. |
| `-RequestTimeoutSeconds` | `100` | Délai accordé à chaque requête lors de la création des données de test. |
| `-ZapMaxScanMinutes` | `30` | Durée maximale des attaques de ZAP. |
| `-ZapImage` | `zaproxy/zap-stable` | Image de ZAP. |
| `-NucleiImage` | `projectdiscovery/nuclei` | Image de Nuclei. |
| `-TestsslImage` | `ghcr.io/testssl/testssl.sh:3.2` | Image de testssl.sh. |
| `-NucleiVolume` | `tidhold-nuclei` | Volume Docker qui conserve les modèles de Nuclei d'une exécution à l'autre. |
| `-SchemathesisImage` | `schemathesis/schemathesis:stable` | Image de Schemathesis. |
| `-SchemathesisMaxExamples` | `50` | Nombre de requêtes que Schemathesis construit pour chaque opération et chaque phase. |
| `-SkipZap`, `-SkipNuclei`, `-SkipSchemathesis`, `-SkipDavFuzz` | désactivés | Désactivent le scanner correspondant. |
| `-DavFuzzSeconds` | `600` | Durée pendant laquelle le fuzzer WebDAV envoie des requêtes. |
| `-DavFuzzSeed` | tirée au hasard | Graine du fuzzer WebDAV. Le script l'affiche : redonnez-la pour renvoyer les mêmes requêtes. |
| `-DavFuzzTimeoutSeconds` | `30` | Une requête du fuzzer WebDAV restée sans réponse pendant ce délai compte comme un blocage. |

## Lire le résultat

Le script affiche un résumé à la fin, et l'enregistre dans le fichier `summary.md` du dossier des rapports. Il commence
par l'un de ces mots :

- **PASSED** (code de sortie 0) : rien à faire. Les constats qui atteignent le niveau `-FailOn` ont tous été acceptés.
- **FAILED** (code de sortie 1) : corrigez ou acceptez les constats du tableau **Blocking**.
- **INCOMPLETE** (code de sortie 1) : un scanner s'est exécuté sans écrire de rapport, ou Nuclei a laissé le sien vide. Ce
  qu'il couvre n'a donc pas été testé.
- **NOT RUN** (code de sortie 3) : il n'y a aucun rapport, donc rien n'a été analysé. C'est le cas si vous passez à la
  fois `-SkipZap`, `-SkipNuclei`, `-SkipSchemathesis` et `-SkipDavFuzz`.

Les rapports détaillés se trouvent dans le même dossier :

- `zap-api.html`, `zap-baseline.html` et `zap-public.html`, à ouvrir dans un navigateur ;
- `nuclei.jsonl`, `schemathesis.xml` et `testssl.json` ;
- `dav-fuzz.json`, avec les requêtes à rejouer dans `dav-fuzz/` ;
- `server.log` et `security.log`, les journaux de l'instance.

## Accepter un constat

Certains constats ne sont pas des failles de Tidhold : une règle du scanner qui ne s'applique pas, ou un en-tête ajouté
par le proxy. Ajoutez-les à `security/accepted-findings.json`, avec la raison. Relisez ce changement avec autant de soin
que du code, car il fait taire une alerte :

```json
{
  "accepted": [
    { "tool": "zap", "id": "10049", "reason": "Pourquoi ce constat ne s'applique pas à Tidhold." }
  ]
}
```

`tool` vaut `zap`, `nuclei`, `schemathesis`, `dav-fuzz` ou `testssl`. Pour `id`, recopiez l'identifiant affiché dans le
résumé. Selon l'outil, c'est le plugin ZAP, le modèle Nuclei, le contrôle Schemathesis (par exemple `ST101`), le type de
constat du fuzzer WebDAV (par exemple `dav-500`) ou le contrôle testssl.sh.

Pour Schemathesis, le risque dépend de ce que vérifie le contrôle :

- critiques : authentification non exigée ou objet d'un autre utilisateur (`ST401`, `ST402`) ;
- élevés : erreurs du serveur (`ST101`, `ST102`, `ST121`) et serveur qui ne répond plus ;
- moyens : données invalides acceptées (`ST201`, `ST203`, `ST301`) ;
- faibles : réponses qui s'écartent du document.

Avec le champ facultatif `where`, l'acceptation ne vaut que pour les constats dont l'emplacement contient cette valeur.
Utilisez-le pour ce qui ne concerne que l'instance jetable, comme son certificat de développement
(`"where": "host.docker.internal"`). Le même constat sur votre vrai serveur fera toujours échouer l'exécution.

Le fichier livré accepte ainsi quatre constats de testssl.sh obtenus avec `-TlsHost local`, qui viennent du certificat
de développement et de la bibliothèque TLS de Windows : `cert_chain_of_trust`, `cert_revocation`, `overall_grade` et
`FS_KEMs`.

Faites le ménage de temps en temps. La fin du résumé liste les acceptations qui ne correspondent plus à aucun constat,
et que vous pouvez retirer du fichier.

## Fuzzing de WebDAV, CalDAV et CardDAV

Schemathesis ne connaît que le document d'API, qui en dit trop peu sur WebDAV pour qu'il puisse le tester. C'est la commande `dav-fuzz` de
`tools/Tidhold.SecurityScan` qui s'en occupe, à l'étape « WebDAV protocol fuzzing ». Elle s'exécute sur la machine hôte,
contre l'instance jetable :

1. Elle crée deux mots de passe d'application avec la session et le mot de passe du scanner, l'un pour les fichiers,
   l'autre pour les agendas et les contacts. Elle crée aussi un agenda et un carnet d'adresses, qui serviront de cibles
   aux requêtes `REPORT` et aux envois.
2. Elle place un fichier témoin dans le sous-dossier `dav-fuzz/` du dossier des rapports. Ce fichier contient un jeton
   tiré au hasard. Si ce jeton revient dans une réponse, c'est que le serveur a lu un fichier qu'il n'aurait pas dû
   lire.
3. Pendant `-DavFuzzSeconds`, elle envoie une requête à la fois, tirée de la graine `-DavFuzzSeed`. Chaque requête
   combine :
   - une méthode de WebDAV, CalDAV ou CardDAV (`PROPFIND`, `PROPPATCH`, `MKCOL`, `MKCALENDAR`, `REPORT`, `LOCK`,
     `UNLOCK`, `COPY`, `MOVE`, `PUT`, `DELETE` et les autres), ou une méthode inconnue.
   - un chemin sous `/dav`, `/dav-shares/<partage>`, `/dav-calendars`, `/dav-contacts`, `/dav-principal` ou une adresse
     `.well-known`. De temps en temps, ce chemin est modifié pour tenter d'en sortir : `..` et `%2e%2e`, `%2f`, barres
     obliques inverses, `%00`, barres doublées, segments très longs, Unicode et UTF-8 invalide, noms d'autres partages.
   - une requête sur cinq vise les routes de Tidhold Sync (`/dav-sync`) : listes, changements et envois en plusieurs
     parties, avec des tailles, des positions, des empreintes et des dates fausses. Le flux d'événements est laissé de
     côté, car il reste ouvert exprès.
   - des en-têtes `Depth`, `Destination`, `Overwrite`, `If`, `Lock-Token`, `Timeout`, `Range`, `If-Match` et
     `If-None-Match`, valides ou non, avec les jetons de verrou que le serveur a donnés pendant l'exécution.
   - un corps : XML pour chaque rapport et chaque requête de propriétés, objet iCalendar ou vCard, ou octets au hasard.
     D'abord valide, il est ensuite tronqué, imbriqué très profondément, ou garni d'UTF-8 invalide, d'un texte énorme,
     d'espaces de noms inconnus, d'une entité qui se démultiplie ou d'une entité externe qui désigne le fichier témoin.
     La plupart des corps restent sous les limites du serveur, quelques-uns les dépassent.
   - un mot de passe d'application : le plus souvent le bon, parfois l'autre. L'en-tête `Authorization` est parfois
     abîmé ou absent.
4. À la fin, elle vérifie que l'instance répond toujours à `/health/ready`. Elle cherche aussi les fichiers qui
   n'auraient pas dû apparaître : à la racine du dossier de données, tout ce que le serveur ne crée pas lui-même, et aux
   alentours, tout ce qui porte un nom choisi par le fuzzer.

Les propres `DELETE` et `MOVE` du fuzzer font disparaître le dossier et le fichier de départ. Il les recrée donc toutes
les 250 requêtes.

| Id | Risque | Levé quand |
|----|--------|------------|
| `dav-500` | élevé | Le serveur a répondu 500. |
| `dav-5xx` | élevé | Le serveur a répondu un autre code 5xx, qu'il ne renvoie jamais volontairement. Quatre réponses sont normales : 502 à un `COPY` ou un `MOVE` vers un autre espace WebDAV, 507 quand l'espace est plein, 503 à un `LOCK` quand le compte a déjà tous les verrous permis, et 503 avec `Retry-After`. |
| `dav-hang` | moyen | Aucune réponse n'est arrivée dans le délai `-DavFuzzTimeoutSeconds`, ou la connexion a été perdue. C'est normal si elle se perd pendant l'envoi d'un corps de plus de 16 Kio, la plus petite limite d'une route : le serveur peut refuser la requête sans lire son corps. |
| `dav-xxe` | critique | Une réponse contenait le jeton du fichier témoin : une entité XML a lu un fichier du serveur. |
| `dav-unready` | élevé | L'instance ne répondait plus à `/health/ready` après l'exécution. |
| `dav-bounds` | élevé | L'exécution a écrit hors du compte. |

Le fuzzer regroupe les requêtes qui ont le même type de constat, la même méthode, le même code de réponse et la même
route. Il n'affiche qu'un constat pour toutes, avec leur nombre. La première requête est conservée dans
`dav-fuzz/<id>-<numéro>.http`, et son corps à côté, dans `<id>-<numéro>.body`. Pour lire l'erreur du serveur et sa pile
d'appels, ouvrez `server.log` dans le dossier des rapports.

Pour rejouer une requête, il vous faut une instance : gardez celle d'une exécution, ou démarrez-en une comme le fait le
script.

- Avec Visual Studio, Rider ou VS Code (extension REST Client), ouvrez le fichier `.http` et donnez à `@origin`
  l'adresse de l'instance. Ce fichier ne contient jamais de mot de passe d'application ni de cookie. Remplacez donc
  `[redacted]` par le mot `Basic`, un espace, puis `scanner:<mot de passe d'application>` encodé en Base64. Prenez un
  mot de passe de la portée que nomme le fichier.
- Avec curl, reprenez la méthode, le chemin et les en-têtes du fichier, puis ajoutez `--data-binary @<id>-<numéro>.body`
  et `--path-as-is`. Sans cette dernière option, curl résoudrait lui-même les segments `..` envoyés par le fuzzer.

Pour relancer toute l'exécution, redonnez au script la même valeur de `-DavFuzzSeed`. Les mêmes requêtes partent dans le
même ordre. Seules les adresses de l'agenda et du carnet d'adresses et les jetons de verrou changent, car chaque
instance choisit les siens. Selon la vitesse de la machine, il en part plus ou moins pendant `-DavFuzzSeconds`.

## Fuzzing des analyseurs

Un analyseur lit des données venues d'ailleurs : un agenda, un en-tête, une archive. Une entrée déformée ne doit ni le
faire planter, ni le bloquer. Le script `scripts/Test-Fuzz.ps1` le vérifie avec AFL++, qui fabrique des entrées et garde
celles qui atteignent une nouvelle partie du code. Voici ce qu'il teste :

- les objets d'agenda et les contacts (`icalendar`, `vcard`) ;
- les fichiers d'agenda et de contacts (`calendar-file`, `contacts-file`) ;
- les corps des requêtes CalDAV et WebDAV (`pim-xml`, `dav-xml`) ;
- les chemins (`relative-path`) ;
- les fichiers de demande que tidholdctl remet au serveur (`recovery-order`, `nextcloud-order`) et la réponse du serveur
  à tidholdctl (`nextcloud-result`) ;
- les sauvegardes (`backup-status`, `backup-manifest`) ;
- les numéros de version (`release-version`) ;
- l'adresse et les clés de notification données par un navigateur (`push-device`) ;
- les identifiants WebDAV et les en-têtes `Destination` et `If` (`dav-credentials`, `dav-destination`, `dav-if`) ;
- les codes de langue (`language`) ;
- les valeurs qu'un administrateur saisit dans les réglages (`admin-values`) ;
- l'adresse d'un serveur Nextcloud (`nextcloud-address`) ;
- les archives de version, extraites dans un dossier jetable (`release-archive`). Le test échoue aussi dès qu'un fichier
  de l'archive arrive hors de ce dossier.

```powershell
./scripts/Test-Fuzz.ps1
./scripts/Test-Fuzz.ps1 -Target vcard,icalendar -Seconds 900
./scripts/Test-Fuzz.ps1 -Seconds 7200 -Parallel 7
```

Par défaut, chaque cible est testée pendant cinq minutes. C'est assez pour vérifier une modification d'un analyseur.
Avant une version, donnez plusieurs heures à chaque cible. La dernière commande en donne deux, à sept cibles à la fois,
et prend environ quatre heures en tout.

Le premier lancement est plus long : le script construit l'image de `fuzz/Dockerfile` (AFL++ avec .NET et SharpFuzz,
environ 11 Go). Chaque cible part ensuite d'exemples rangés dans `fuzz/corpus/<cible>`, et utilise `fuzz/Tidhold.Fuzz`,
que le script publie pour Linux.

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-Target` | toutes les cibles | Cibles à tester. |
| `-Seconds` | `300` | Durée consacrée à chaque cible. |
| `-Parallel` | `1` | Nombre de cibles testées en même temps, chacune dans son propre conteneur limité à un processeur. |
| `-TimeoutMilliseconds` | `5000` | Au-delà de ce délai, l'analyseur est considéré comme bloqué par l'entrée. |
| `-Image` | `tidhold-fuzz` | Nom de l'image construite à partir de `fuzz/Dockerfile`. |
| `-OutputDirectory` | `<ARTIFACTS_ROOT>/Tidhold/fuzz/<date-heure>` | Dossier de sortie d'AFL++. |

Si une entrée fait planter un analyseur ou le bloque trop longtemps, le script la copie dans `fuzz/findings/<cible>` et
se termine avec le code 1. `verify.ps1` échoue alors tant que l'analyseur n'est pas corrigé, car le projet
`tests/Tidhold.Fuzz.Tests` rejoue à chaque compilation toutes ces entrées et tous les exemples de départ. Une fois la
correction faite, gardez le fichier : il évitera que le défaut revienne.

Si vous trouvez un exemple qui atteint une partie du code que les autres n'atteignent pas, ajoutez-le à
`fuzz/corpus/<cible>`.

## Tests d'accès, analyse statique et tests de mutation

Les scanners et les fuzzers voient Tidhold de l'extérieur. Ils ne savent pas qu'un fichier appartient à un compte et pas
à un autre. Quatre autres contrôles s'en chargent (ADR 0057).

**Matrice d'autorisation.** Ce test cherche une route qui montrerait les données d'un autre compte. Il s'exécute dans
`verify.ps1` et se trouve dans `tests/Tidhold.Server.Tests/Authorization`. Il relève toutes les routes du serveur en
marche et appelle chacune avec les identifiants et les chemins d'un autre compte : depuis un compte connecté, avec un
jeton d'API, en lecteur d'un partage et sans session. Cela fait environ 14 000 requêtes. Aucune réponse ne doit montrer
ni modifier ce qui appartient au propriétaire, et aucune ne doit être une erreur du serveur. Une nouvelle route est
testée dès son ajout, sans toucher aux tests.

Trois autres tests le complètent :

- Un jeton auquel manque un droit doit être refusé sur toutes les routes qui l'exigent.
- Un jeton ne doit jamais atteindre une route réservée à l'interface.
- Les douze méthodes WebDAV sont envoyées vers les fichiers, les partages, les agendas et les carnets d'adresses d'un
  autre compte.

**Analyse statique.** Deux outils relisent le code sans l'exécuter : Semgrep CE, dans Docker, et CodeQL avec ses
requêtes `security-extended`, sur le C# et sur le TypeScript de l'interface. Lancez-les avant chaque version avec
`scripts/Test-StaticAnalysis.ps1` :

```powershell
./scripts/Test-StaticAnalysis.ps1 -CodeQL <chemin de codeql.exe>
```

CodeQL n'est pas installé par le script. Téléchargez l'archive dans les versions publiées de `github/codeql-action`,
comparez son SHA-256 à la somme publiée, puis donnez le chemin de `codeql.exe` (`codeql` sous Linux).

Corrigez chaque résultat, ou inscrivez-le dans `security/accepted-sast.json` avec l'outil, la règle, le fichier et la
raison. S'il en reste un seul, le script se termine avec le code 1. CodeQL ne lit pas les composants Svelte. Pour cette
partie, `tests/Tidhold.Architecture.Tests` interdit le HTML brut dans l'interface (`{@html}`, `innerHTML`, `eval` et
apparentés).

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-CodeQL` | `codeql` | Chemin de la commande CodeQL. |
| `-SemgrepImage` | `semgrep/semgrep:latest` | Image de Semgrep CE. |
| `-SemgrepConfig` | `p/csharp`, `p/typescript`, `p/javascript`, `p/secrets`, `p/owasp-top-ten`, `p/dockerfile` | Jeux de règles de Semgrep. |
| `-SkipSemgrep`, `-SkipCodeQL` | désactivé | Laisse de côté l'un des deux outils. |
| `-OutputDirectory` | `<ARTIFACTS_ROOT>/Tidhold/sast/<date-heure>` | Dossier des rapports et des bases CodeQL. |

Votre code ne quitte pas la machine. Semgrep le lit sans pouvoir le modifier et n'envoie pas de statistiques. Il
télécharge seulement ses jeux de règles.

**Tests de mutation.** Un test qui passe toujours ne protège rien. Pour le savoir, Stryker.NET modifie volontairement le
code qui décide des accès (contrôle des chemins, accès aux fichiers, partages, liens publics, droits des jetons), une
modification à la fois, et relance les tests qui le couvrent. Si aucun test ne s'en aperçoit, il manque une
vérification.

Lancez-le avant chaque version, sans rien compiler d'autre en même temps, car il utilise les sorties de compilation.
Placez-vous dans le projet de tests du serveur, pour laisser de côté les tests de navigateur :

```powershell
cd tests/Tidhold.Server.Tests
dotnet tool run dotnet-stryker --config-file ../../stryker-config.json --output <dossier>
```

Ouvrez ensuite `reports/mutation-report.html` dans le dossier de sortie, et regardez d'abord les mutants survivants,
c'est-à-dire les modifications passées inaperçues. La liste des fichiers modifiés est dans `stryker-config.json`.

Certains mutants sont marqués « sans couverture » à tort. Stryker ne compte que le code exécuté dans le processus de
test. Or `FileRequestResolver` ou `ShareAccessReader`, par exemple, ne s'exécutent que dans le serveur de test. La
matrice d'autorisation les appelle pourtant sur chaque route : la mesure manque, pas le test.

**Revue adverse.** Avant chaque version, le code est relu domaine par domaine : connexion, fichiers et partages, liens
publics, WebDAV, installation et mises à jour. Ces relectures sont indépendantes les unes des autres et n'ont qu'une
consigne : trouver un moyen d'entrer. Pour chaque faille trouvée, on écrit d'abord un test qui échoue, puis la
correction.

**Relecture à l'aveugle.** Avant chaque version majeure, un autre modèle d'IA que celui qui écrit le code le relit en
entier, sans la documentation. Avant une version mineure, il relit ce qui a changé. L'angle change à chaque fois : sécurité, perte de données, requêtes simultanées,
pannes de disque ou de réseau. Chaque constat est vérifié dans le code avant toute correction.

## Tester le WebDAV avec un vrai client

Les tests d'intégration imitent un client WebDAV. `scripts/Test-WebDavClient.ps1` en utilise un vrai, rclone, contre un
serveur jetable dans Docker. Vous voyez ainsi les requêtes qu'un client envoie réellement, et comment il réagit aux
réponses (ADR 0044). Ce script ne fait pas partie de `verify.ps1`. Lancez-le après toute modification des routes WebDAV,
des étiquettes d'entité, des écritures conditionnelles ou de la limite de dossier des mots de passe d'application.

```powershell
./scripts/Test-WebDavClient.ps1
```

Le script démarre le serveur sur un réseau Docker privé, dans un conteneur limité à 1 processeur et 512 Mo. Il crée un
compte, un dossier `Phone`, un fichier hors de ce dossier et deux mots de passe d'application : l'un ouvre tout le
compte, l'autre seulement `Phone`. rclone (image `rclone/rclone`) démarre ensuite sur le même réseau. Des variables
d'environnement lui décrivent le serveur (backend `webdav`, `vendor` à `other`, mot de passe obscurci).

Les mots de passe changent à chaque exécution et ne s'affichent jamais. À la fin, le script supprime les conteneurs, le
volume et le réseau, même si une vérification a échoué. Il se termine alors avec le code 1. Voici ce qu'il vérifie :

| Partie | Ce qui est vérifié |
|--------|--------------------|
| Opérations de base | `copyto` envoie un fichier, `lsjson` le liste avec sa taille, `cat` rend les mêmes octets, `moveto` le renomme, `deletefile` le supprime et le fichier arrive dans la corbeille. |
| Gros fichier | Un fichier de 50 Mo (`-LargeFileMegabytes`) revient avec le même SHA-256, et `rclone check --download` ne trouve aucune différence. |
| Limite de dossier | Avec le mot de passe limité, `lsf` à la racine ne montre que le contenu de `Phone`. Une écriture arrive dans `Phone`. `../`, les segments `..` encodés et un fichier hors du dossier sont refusés. `/dav-shares/` répond 404, alors qu'il répond 207 au mot de passe qui ouvre tout le compte. |
| Étiquettes d'entité | `HEAD` et `PROPFIND` donnent la même étiquette forte. Un `PUT` ou un `DELETE` avec l'étiquette d'une version plus ancienne répond 412 et ne change rien. `If-None-Match: *` sur un fichier existant répond 412. Un `PUT` avec l'étiquette actuelle réussit. La même vérification passe par rclone avec `--header-upload "If-Match: <étiquette>"`. |
| Mot de passe détaché | Une fois `Phone` supprimé par l'API, le mot de passe limité reçoit 404 et rclone échoue. Recréer `Phone` n'y change rien, et le compte affiche le mot de passe comme détaché. |

Si vous utilisez rclone, sachez qu'il peut remplacer une version plus récente d'un fichier. Un simple `rclone copy`
n'envoie pas de `If-Match`, et Tidhold accepte donc l'écriture. Le contenu remplacé reste parmi les versions du fichier.

Avec `--header-upload`, rclone envoie l'étiquette que vous lui donnez, et reçoit une 412 si le fichier a changé. Il
retente l'envoi deux fois, puis échoue avec le code 1. Mais après chaque tentative ratée, il supprime la destination,
sans aucune condition : la version plus récente part alors dans la corbeille. Le script le vérifie et l'écrit dans son
journal.

| Paramètre | Défaut | Effet |
|-----------|--------|-------|
| `-Cpus`, `-MemoryMegabytes` | `1`, `512` | Limites du conteneur du serveur. |
| `-ClientCpus`, `-ClientMemoryMegabytes` | `0.5`, `256` | Limites du conteneur de rclone. |
| `-LargeFileMegabytes` | `50` | Taille du gros fichier. |
| `-SmallFileBytes` | `100000` | Taille du petit fichier. |
| `-HostPort` | `0` | Port de la machine hôte sur lequel le serveur répond. Avec `0`, le script prend un port libre. |
| `-Instance` | `tidhold-webdav` | Préfixe des noms des conteneurs, du réseau et du volume. |
| `-Subnet` | `172.31.251.0/24` | Plage d'adresses du réseau de test. Le serveur la reçoit aussi comme réseau de proxys connus. |
| `-ServerImage` | `tidhold-load-server` | Image du serveur, construite par `scripts/Test-Load.ps1`. |
| `-RcloneImage` | `rclone/rclone:latest` | Image de rclone. |
| `-StartTimeoutSeconds` | `120` | Délai accordé au serveur pour répondre après son démarrage. |
| `-CommandTimeoutSeconds` | `600` | Délai accordé à chaque commande rclone. |
| `-SkipPublish` | désactivé | Réutilise la publication de l'exécution précédente. |
| `-OutputRoot` | `<ARTIFACTS_ROOT>/Tidhold/webdav-client` | Dossier du journal (`run.log`), des résultats (`results.json`) et des en-têtes envoyés par rclone (`rclone-*.dump.txt`, sans identifiants). |

Avant le premier lancement, préparez Docker, le SDK .NET et deux images, car le script ne télécharge rien :
`rclone/rclone`, et `tidhold-load-server`, que `scripts/Test-Load.ps1` construit à partir de
`tests/load/server/Dockerfile`. Après une modification du serveur, vous n'avez pas à reconstruire cette image : le
script y monte la version qu'il vient de publier.
