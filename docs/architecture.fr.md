# Architecture

Ce document explique comment Tidhold est construit : ses parties, le chemin d'une requête, l'emplacement des données, leur
protection, ce qui tourne en arrière-plan, l'installation des versions et la façon dont le code est testé. Les raisons de
chaque choix sont dans les [enregistrements de décisions d'architecture](adr/README.md) (en anglais). Les réglages sont
décrits dans la [référence de configuration](configuration.fr.md). L'utilisation de l'application est décrite dans le
[guide utilisateur](user-guide.fr.md).

## 1. Objectif et contraintes

Tidhold est un cloud de fichiers auto-hébergé pour une famille : fichiers, partages entre comptes, liens publics, une
messagerie et un accès WebDAV, servis depuis un petit conteneur Linux derrière un proxy inverse. La conception découle de
quelques contraintes :

- **Un seul processus.** Un serveur ASP.NET Core (.NET 10) sert l'API, l'interface Svelte compilée, WebDAV et les pages
  des liens publics. Il n'y a ni PHP, ni Redis, ni cron, ni serveur de base de données séparé. Le travail d'arrière-plan
  tourne dans le même processus.
- **Peu de mémoire.** Le service tourne avec le ramasse-miettes de poste de travail (`DOTNET_gcServer=0`), les travaux
  coûteux comme les vignettes et les conversions de documents sont limités en nombre, et la messagerie et WebDAV peuvent
  être désactivés quand ils ne servent pas.
- **SQLite pour les métadonnées, les fichiers sur le disque.** Les fichiers restent des fichiers ordinaires dans des
  dossiers, lisibles et sauvegardables sans Tidhold.
- **La sécurité d'abord.** Le serveur est exposé à Internet à travers le proxy. Chaque limite est un réglage avec une
  valeur par défaut sûre, vérifiée au démarrage, et une instance refuse ce qu'elle n'attend pas. Voir
  [Modèle de sécurité](#5-modèle-de-sécurité).

## 2. Composants

```mermaid
flowchart LR
    browser["Navigateur ou téléphone<br/>application installable, service worker"]
    davClient["Clients WebDAV<br/>mots de passe d'application"]
    proxy["Proxy inverse<br/>Nginx Proxy Manager, TLS"]

    subgraph host["Hôte Linux ou conteneur LXC"]
        systemd["systemd<br/>tidhold.service"]
        ctl["tidholdctl<br/>update, rollback, status, prune"]
        settings["/etc/tidhold<br/>tidhold.json, tidholdctl.json,<br/>release-signing.pub"]

        subgraph server["Tidhold.Server, un seul processus Kestrel"]
            pipeline["Chaîne de traitement des requêtes<br/>Network, Blocking, Security, Accounts"]
            features["Points d'accès par fonctionnalité<br/>Accounts, Administration, Groups, Files,<br/>Links, Previews, Chat, Dav, Activity"]
            shared["Services partagés<br/>Data, Storage, Settings, Operations,<br/>Health, Localization, Hosting, Interface"]
        end

        db[("SQLite<br/>tidhold.db")]
        data[("Dossier de données et<br/>emplacements de stockage")]
        thumb["Processus des vignettes<br/>même programme, libvips,<br/>dans bubblewrap"]
        office["LibreOffice<br/>dans bubblewrap"]
    end

    browser -- HTTPS --> proxy
    davClient -- HTTPS --> proxy
    proxy -- HTTP --> pipeline
    pipeline --> features
    features --> shared
    shared --> db
    shared --> data
    features -- "copie d'une image" --> thumb
    features -- "copie d'un document" --> office
    systemd -- "lance tidhold-start" --> server
    settings --> server
    ctl -- "restart, start, stop" --> systemd
    ctl -- "contrôles de santé et de fonctionnement" --> pipeline
```

L'interface est une application Svelte 5 dans `web/`, compilée par Vite dans `src/Tidhold.Server/wwwroot` et servie
comme fichiers statiques par le serveur ([ADR 0001](adr/0001-aspnet-core-api-with-svelte-interface.md)). Elle route dans
le fragment de l'URL et parle au serveur par un seul client d'API
([ADR 0007](adr/0007-interface-routing-and-api-client.md)). Son service worker ne garde que la coquille de l'application,
jamais de fichiers, de listes ni de réponses de l'API ([ADR 0035](adr/0035-installable-app.md)). Les pages qu'ouvre un
lien public sont produites par le serveur lui-même, sans script.

Le serveur est un monolithe modulaire ([ADR 0002](adr/0002-modular-monolith.md)). Chaque dossier de `src/Tidhold.Server`
porte une fonctionnalité avec ses points d'accès, ses services, ses classes de réglages et ses méthodes d'enregistrement
(`AddTidhold...` et `MapTidhold...`), que `Program.cs` appelle tour à tour. La messagerie et WebDAV peuvent être
désactivés. Un module désactivé n'expose aucune route, et l'interface le masque.

| Dossier | Responsabilité |
|---------|----------------|
| `Access` | Réseaux autorisés de l'administration et de l'espace connecté, enregistrés dans la base, et demande de remise à zéro lue au démarrage. |
| `Accounts` | ASP.NET Core Identity, connexion par mot de passe, second facteur et clé d'accès, premier administrateur avec un code d'installation, liens d'invitation et de réinitialisation du mot de passe, sessions, contrôle anti-falsification. |
| `Activity` | Fil d'activité de chaque compte, avis d'expiration des liens, résumés par e-mail ou ntfy. |
| `Administration` | Administration des utilisateurs, suppression de compte, règle d'accès à l'administration, document OpenAPI facultatif. |
| `Blocking` | Liste de blocage de réseaux, gardée en mémoire et modifiée depuis l'administration, bannissements automatiques après des blocages répétés, suppression des entrées expirées. |
| `Chat` | Conversations et messages, livraison en direct par événements envoyés par le serveur (server-sent events). |
| `Data` | Modèle Entity Framework Core sur SQLite, migrations, migration au démarrage, sauvegardes de la base, contrôle de santé de la base. |
| `Dav` | WebDAV sur le dossier personnel (`/dav/`) et sur les dossiers partagés (`/dav-shares/`), mots de passe d'application, verrous. |
| `Files` | Dossiers personnels, dossiers, envois, téléchargements, partages, corbeille, versions, quotas, recherche par nom, emplacements de stockage, déplacement d'un dossier personnel entre emplacements. |
| `Groups` | Groupes de comptes, utilisés par les partages et la messagerie. |
| `Health` | `/health/live` et `/health/ready`, et les contrôles qui les fondent. |
| `Hosting` | Fichier de réglages de l'administrateur désigné par `TIDHOLD_SETTINGS`, liste des modules activés. |
| `Interface` | Service de l'interface compilée et de sa page de repli. |
| `Links` | Liens publics et liens de dépôt, les pages et téléchargements qu'un visiteur atteint sous `/s/`. |
| `Localization` | Textes du serveur dans la langue du compte, lus dans les fichiers de langue de l'interface. |
| `Network` | En-têtes transmis par les proxys de confiance, limitation du débit par compte et par adresse. |
| `Operations` | Page de diagnostic, comptage des erreurs, alertes par ntfy ou e-mail, rapport d'une mise à jour échouée. |
| `Previews` | Vignettes, aperçus de documents, médias servis au navigateur, cache des aperçus. |
| `Security` | En-têtes de sécurité, HSTS, journal de sécurité, clés Data Protection, jetons aléatoires. |
| `Settings` | Réglages modifiés depuis l'administration, enregistrés dans la base. |
| `Storage` | Dossier de données, son contrôle au démarrage et l'espace libre. |

`src/Tidhold.Ctl` est `tidholdctl`, l'outil de contrôle des versions décrit dans
[Mise à jour et retour arrière](#7-mise-à-jour-et-retour-arrière). `deploy/` contient les scripts d'installation,
l'unité systemd, les lanceurs, les enveloppes d'isolation et le filtre et la prison fail2ban.

## 3. Chaîne de traitement des requêtes

`Program.cs` construit la chaîne ci-dessous. Le routage n'y figure pas : quand `UseRouting` n'est pas appelé,
ASP.NET Core le place au début de la chaîne, si bien que chaque étape connaît déjà le point d'accès visé par la requête.

1. **En-têtes transmis** (`UseTidholdForwardedHeaders`). En premier, pour que chaque étape suivante voie l'adresse et le
   schéma du client envoyés par un proxy de confiance. Les en-têtes `X-Original-*` envoyés par un client sont retirés.
   `X-Forwarded-For` et `X-Forwarded-Proto` ne sont appliqués que s'ils viennent des proxys déclarés dans
   `Tidhold:ReverseProxy`, et pas du tout tant qu'aucun n'est déclaré. Une adresse non déclarée qui les envoie est
   signalée une fois dans le journal.
2. **Gestionnaire d'exceptions.** Transforme une exception non gérée en réponse d'erreur. Un corps de requête mal formé
   garde son code 400 au lieu de devenir une erreur 500.
3. **Liste de blocage** (`UseTidholdBlockList`). Un réseau bloqué reçoit un 403 et plus aucun travail, et l'événement va
   au journal de sécurité. Elle se trouve à l'intérieur du gestionnaire d'exceptions, donc une panne de la base pendant
   la lecture de la liste reçoit la même réponse que toute autre erreur.
4. **En-têtes de sécurité** (`UseSecurityHeaders`). Ajoute les en-têtes configurés à chaque réponse, et
   `Cache-Control: no-store` aux réponses de l'API qui ne fixent pas leur propre mise en cache.
5. **HSTS**, hors de l'environnement de développement.
6. **Authentification.** Lit le cookie de session d'ASP.NET Core Identity.
7. **Connexion WebDAV** (`UseTidholdDavSignIn`), quand WebDAV est activé. Une requête sous `/dav/` est connectée par son
   seul mot de passe d'application, et un cookie de session envoyé avec elle est ignoré, donc une session du navigateur
   n'ouvre jamais WebDAV.
8. **Limiteur de débit.** Après l'authentification, pour qu'une requête connectée compte pour son compte et les autres
   pour leur adresse.
9. **Fichiers de l'interface** (`UseTidholdInterfaceFiles`). L'interface compilée est publique et servie avant
   l'autorisation. Les fichiers sous `/assets`, dont le nom porte une empreinte de leur contenu, sont mis en cache
   longtemps. Les autres fichiers sont vérifiés à chaque visite, donc une mise à jour atteint le navigateur aussitôt.
10. **Contrôle anti-falsification** (`UseAntiforgeryHeaderCheck`). Une requête d'API qui modifie l'état doit porter le
    jeton anti-falsification dans l'en-tête `X-XSRF-TOKEN`. ASP.NET Core ne le vérifie de lui-même que pour les
    formulaires, et l'interface envoie du JSON.
11. **Autorisation.** La stratégie de repli exige un utilisateur connecté sur chaque point d'accès qui ne dit pas
    autre chose.
12. **Cache de sortie.** Utilisé seulement par le contrôle de disponibilité.
13. **Points d'accès**, déclarés fonctionnalité par fonctionnalité : santé, comptes, administration, groupes, fichiers,
    liens publics, aperçus, messagerie, WebDAV, activité. Une route `/api/` inconnue répond 404 en `problem+json`. Tout
    autre chemin inconnu ouvre le `index.html` de l'interface.

## 4. Modèle de stockage

SQLite contient les métadonnées : comptes, partages, liens, entrées de la corbeille, versions, réglages, messages et
activité ([ADR 0003](adr/0003-storage-model.md)). La base tourne en mode journal d'écriture anticipée (WAL). Les fichiers
sont des fichiers ordinaires sur le disque, dans des emplacements de stockage. Le premier emplacement, nommé `Default`,
est le dossier `files` du dossier de données. Un administrateur peut ajouter d'autres emplacements, par exemple sur un
autre disque, et déplacer le dossier personnel d'un utilisateur de l'un à l'autre
([ADR 0013](adr/0013-moving-a-home-between-locations.md)). Chaque chemin envoyé par un utilisateur passe par une seule
classe, `FileAccessPolicy`, qui transforme un utilisateur, un espace et un chemin relatif en chemin sur le disque
([ADR 0008](adr/0008-file-storage-and-access.md)).

Le dossier de données (`Tidhold:Storage:DataDirectory`, `/var/lib/tidhold` dans les réglages livrés) est organisé ainsi,
avec les réglages par défaut :

```text
/var/lib/tidhold/
├── tidhold.db                  base de données (Tidhold:Database:FileName)
├── backups/                    copies de la base faites avant une migration
├── keys/                       clés Data Protection, lisibles par le seul compte du service
├── logs/security.log           journal de sécurité lu par fail2ban
├── cache/
│   ├── thumbnails/             vignettes WebP
│   ├── documents/              documents convertis en PDF
│   └── work/<id>/              copie d'une source pendant qu'un processus isolé la traite
├── setup-code                  seulement tant qu'aucun compte n'existe
├── update-failure.json         laissé par tidholdctl après une mise à jour annulée, lu au démarrage suivant
└── files/                      l'emplacement de stockage Default
    ├── homes/<id utilisateur>/                  dossier personnel de chaque utilisateur
    ├── trash/<id utilisateur>/<id entrée>/<nom>  un fichier ou dossier supprimé
    ├── trash/<id utilisateur>/<id version>/content  une version précédente d'un fichier remplacé
    ├── trash/.restoring/       entrées en cours de restauration
    ├── deleted/<id fiche>/home, trash           fichiers d'un compte supprimé
    ├── .uploads/<id>.part      envois en cours
    ├── .moves/<id déplacement>/  dossier personnel en cours de copie vers cet emplacement
    └── .moved/<id déplacement>/  dossier personnel mis de côté après son déplacement
```

Chaque emplacement de stockage a la même organisation sous sa racine. La corbeille et les versions précédentes d'un
fichier restent dans l'emplacement du dossier personnel dont elles viennent, donc une suppression est un renommage sur le
même disque ([ADR 0019](adr/0019-trash.md), [ADR 0028](adr/0028-file-versions.md)). Un envoi est d'abord écrit dans
`.uploads` puis mis en place une fois terminé, donc un transfert interrompu ne laisse jamais un demi-fichier dans un
dossier personnel. Le dossier personnel et la corbeille d'un compte supprimé sont mis de côté sous `deleted/` jusqu'à ce
qu'un administrateur les retire ([ADR 0020](adr/0020-account-deletion.md)). Le quota d'un compte compte son dossier
personnel et sa corbeille ([ADR 0021](adr/0021-storage-quotas.md)).

Hors du dossier de données :

| Chemin | Contenu |
|--------|---------|
| `/etc/tidhold/tidhold.json` | Réglages de l'administrateur, désignés par `TIDHOLD_SETTINGS`. Ils remplacent `appsettings.json`, et les variables d'environnement les remplacent. |
| `/etc/tidhold/tidholdctl.json` | Réglages de `tidholdctl`. |
| `/etc/tidhold/release-signing.pub` | Clé publique qui doit avoir signé chaque version installée. |
| `/opt/tidhold/` | Les versions côte à côte, les lanceurs et `tidholdctl` (voir [Mise à jour et retour arrière](#7-mise-à-jour-et-retour-arrière)). |

Les réglages modifiés dans l'administration sont enregistrés dans la base et appliqués par-dessus les fichiers. Ceux qui
ouvriraient le serveur, déplaceraient ses données ou affaibliraient ses protections ne se règlent que dans le fichier de
réglages ([ADR 0024](adr/0024-settings-from-the-administration.md)).

## 5. Modèle de sécurité

La base de sécurité est décrite dans l'[ADR 0005](adr/0005-security-baseline.md). La part de l'administrateur (conteneur,
proxy, pare-feu, sauvegardes) est décrite dans [Durcir un serveur Tidhold](operations/hardening.fr.md). Les
vulnérabilités se signalent comme le décrit la [politique de sécurité](../SECURITY.fr.md).

### Comptes et connexion

Les comptes reposent sur ASP.NET Core Identity ([ADR 0006](adr/0006-accounts-and-sign-in.md)). Les mots de passe ont une
longueur minimale et aucune règle de composition. Le premier administrateur ne peut être créé qu'avec un code
d'installation à usage unique, écrit dans le dossier de données et dans le journal tant qu'aucun compte n'existe, donc
personne d'autre ne peut s'approprier une instance neuve. Les autres comptes sont créés par un administrateur, et leur
titulaire choisit son mot de passe depuis un lien d'invitation. Le cookie de session et les autres cookies sont `Secure`,
`HttpOnly` et `SameSite=Strict`, et leur nom porte le préfixe `__Host-` par défaut. Une session dure
`Tidhold:Accounts:SessionLifetime` et est comparée à son compte à intervalle régulier, donc un changement de mot de
passe, « se déconnecter partout » ou un compte désactivé met fin aux autres sessions.

Les seconds facteurs sont une application d'authentification (TOTP) avec des codes de récupération, et les clés d'accès.
Une connexion par clé d'accès compte pour deux facteurs.

### Protection contre les essais de mots de passe

- Un compte est verrouillé après `Tidhold:SignInProtection:AccountMaxFailures` échecs, et une adresse après
  `AddressMaxFailures` échecs, quels que soient les comptes qu'elle essaie. Chaque verrouillage consécutif double de
  durée, jusqu'à un maximum.
- Les vérifications de mot de passe passent une à la fois par adresse et par compte, donc une rafale d'essais en
  parallèle ne peut pas contourner les compteurs.
- Quand le compte n'existe pas ou est verrouillé, le serveur passe quand même le temps d'une vérification de mot de
  passe, donc le temps de réponse ne révèle pas quels noms d'utilisateur existent.
- Le limiteur de débit admet `Tidhold:RateLimiting:PermitLimit` requêtes par fenêtre : par compte une fois connecté, sinon
  par adresse. Les clients IPv6 sont comptés par réseau `/64` par défaut. Une requête refusée reçoit un 429 avec
  `Retry-After`.
- La liste de blocage refuse des réseaux entiers avant tout autre travail. Une adresse bloquée à plusieurs reprises y entre pour un temps ([ADR 0039](adr/0039-allowed-networks-and-automatic-bans.md)).
- Si la liste de l'espace connecté n'est pas vide, toute requête venue d'ailleurs reçoit une 403, sauf les pages des liens et les contrôles de santé.

### Journal de sécurité et fail2ban

Les connexions échouées, les seconds facteurs et clés d'accès refusés, les codes d'installation et jetons de lien
rejetés, les mauvais mots de passe de lien, les mauvais mots de passe d'application, les adresses bloquées et les refus
du limiteur de débit sont écrits dans `logs/security.log` dans un format stable. Un seul rédacteur d'arrière-plan tient
le fichier, donc une requête n'attend jamais le disque. `deploy/fail2ban` contient un filtre et une prison pour ce
journal ([fail2ban](operations/fail2ban.fr.md)). Un lien public inconnu est journalisé mais laissé hors du filtre, car
n'importe quelle page web peut faire demander un lien mort par un navigateur.

### Administration

L'administration ne répond que depuis les réseaux de `Tidhold:Administration:AllowedNetworks` (tous les réseaux tant que
la liste est vide), seulement à un compte qui a le rôle d'administrateur, lu dans la base à chaque requête, et seulement
quand la session a été ouverte avec un second facteur ou une clé d'accès. Un administrateur sans second facteur ne peut
pas l'ouvrir.

### WebDAV et mots de passe d'application

WebDAV n'accepte que HTTP Basic avec un mot de passe d'application
([ADR 0027](adr/0027-webdav-with-app-passwords.md)). Un mot de passe d'application fait 160 bits aléatoires, n'est
affiché qu'une fois, est enregistré sous forme d'empreinte SHA-256 et n'ouvre que les fichiers. Chacun peut être révoqué
séparément. Un mauvais mot de passe d'application compte contre l'adresse comme une connexion échouée.

### Liens publics et liens de dépôt

Un lien public porte un jeton de 256 bits aléatoires. Seule son empreinte SHA-256 est enregistrée, et le jeton n'est
affiché qu'une fois. Chaque lien a une date d'expiration, et peut avoir un mot de passe (haché par le hacheur de mots de
passe d'Identity) et une limite de téléchargements ([ADR 0010](adr/0010-public-links.md)). Les mauvais mots de passe sur
un lien verrouillent ce lien un moment, quelles que soient les adresses d'où ils viennent. Un lien de dépôt permet aux
visiteurs d'envoyer des fichiers dans un dossier, jusqu'à une taille totale ([ADR 0032](adr/0032-drop-links.md)). Les
pages des visiteurs ne contiennent aucun script, et un fichier téléchargé est toujours envoyé en pièce jointe d'un type
opaque, donc un fichier HTML ou SVG enregistré ne s'exécute jamais dans l'origine de l'application.

### En-têtes HTTP

Chaque réponse porte les en-têtes de `Tidhold:SecurityHeaders`. Les valeurs par défaut sont :

```text
Content-Security-Policy: default-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'; object-src 'none'
X-Content-Type-Options: nosniff
X-Frame-Options: DENY
Referrer-Policy: no-referrer
Cross-Origin-Opener-Policy: same-origin
Cross-Origin-Resource-Policy: same-origin
Cross-Origin-Embedder-Policy: require-corp
Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=(), bluetooth=()
```

HSTS est envoyé par le serveur, donc le proxy ne doit pas l'ajouter une seconde fois. L'interface ne charge aucun script
ni feuille de style externe, ce que vérifie un test d'architecture.

### Processus auxiliaires isolés

Une image ou un document piégé ne doit jamais atteindre la mémoire du serveur
([ADR 0018](adr/0018-thumbnails-in-a-separate-process.md)).

- **Vignettes.** Le serveur lance son propre programme avec `--make-thumbnail` et un dossier de travail qui contient la
  copie d'une image. Ce processus la décode avec libvips, écrit une vignette WebP et se termine. Son environnement est
  vidé, sauf quelques variables comme `PATH` et `LANG`. Quand bubblewrap peut créer un bac à sable sur la machine,
  `get-tidhold.sh` installe `/usr/local/bin/tidhold-thumbnail` et y fait pointer `Tidhold:Thumbnails:SandboxCommand`.
  Le processus tourne alors sans réseau, sans voir aucun autre processus, avec le système et le programme du serveur en
  lecture seule, et des données seulement son dossier de travail.
- **Documents Office.** `Tidhold:Previews:LibreOfficePath` pointe vers `tidhold-soffice`, qui lance LibreOffice dans
  bubblewrap de la même façon, avec son propre profil et la copie d'un document
  ([ADR 0011](adr/0011-thumbnails-and-previews.md), [aperçus](operations/previews.fr.md)).
- Après chaque exécution, l'enveloppe supprime les liens, tubes et autres fichiers spéciaux laissés dans le dossier de
  travail, donc le serveur n'y lit que des fichiers ordinaires. La taille de chaque résultat, la durée de chaque
  exécution et le nombre d'exécutions simultanées sont limités par des réglages.

L'unité systemd ajoute ses propres limites : un compte `tidhold` dédié sans privilège, un système en lecture seule sauf
le dossier de données, un jeu réduit d'appels système et aucune adresse sortante hors des réseaux locaux.

### Clés et secrets au repos

Les clés Data Protection, qui protègent les cookies de session et les jetons anti-falsification, sont gardées dans
`keys/` sous un nom d'application fixe, pour que chaque version lise ce que la précédente a protégé
([ADR 0016](adr/0016-data-protection-keys.md)). Le dossier est créé pour le seul compte du service, et le serveur refuse
de démarrer s'il ne peut pas y écrire. Sous Linux, les clés elles-mêmes ne sont pas chiffrées, d'où l'importance des
droits du dossier. Avec ces clés, le serveur chiffre les secrets de second facteur gardés par Identity et les réglages
secrets enregistrés dans la base, donc une copie de la base seule ne livre ni les uns ni les autres. Les fichiers sont
laissés au chiffrement du disque ([ADR 0022](adr/0022-secrets-at-rest.md)).

### Versions signées

Chaque version publie `SHA256SUMS.txt` et sa signature ECDSA `SHA256SUMS.txt.sig`. `tidholdctl` vérifie la signature
avec la clé installée une fois pour toutes dans `/etc/tidhold/release-signing.pub`, jamais avec une clé contenue dans la
nouvelle archive, puis vérifie l'archive avec les sommes de contrôle ([ADR 0017](adr/0017-signed-releases.md)).
`get-tidhold.sh` porte la même clé publique et vérifie le téléchargement avec elle avant de lancer quoi que ce soit.

## 6. Services d'arrière-plan

Les services hébergés démarrent dans l'ordre de leur enregistrement, avant que le serveur réponde à sa première requête.
Leurs réglages sont dans la [référence de configuration](configuration.fr.md).

| Service | Dossier | Quand | Ce qu'il fait |
|---------|---------|-------|---------------|
| `DataDirectoryStartupCheck` | `Storage` | Au démarrage | Crée le dossier de données au premier lancement et arrête le démarrage s'il n'est pas accessible en écriture. |
| `KeyFolderStartupCheck` | `Security` | Au démarrage | Arrête le démarrage si le dossier des clés n'est pas accessible en écriture. |
| `DatabaseMigrator` | `Data` | Au démarrage | Copie la base dans `backups/` quand la version modifie un schéma existant, puis la migre. Garde `Tidhold:Database:BackupsToKeep` copies. |
| `UploadLeftoverStartup` | `Files` | Au démarrage | Supprime les fichiers partiels des envois interrompus par un arrêt ou un plantage. |
| `TrashPurgeWorker` | `Files` | Au démarrage, puis toutes les `Tidhold:Trash:PurgeInterval` | Retire ce qu'un arrêt a laissé à mi-chemin dans la corbeille, puis supprime les entrées de la corbeille et les versions précédentes dont la durée de conservation est passée. |
| `HomeMoveWorker` | `Files` | Au démarrage, puis à la demande | Reprend un déplacement laissé à mi-chemin, puis exécute un par un les déplacements de dossiers personnels en attente. |
| `PreviewCacheTrimmer` | `Previews` | Au démarrage, puis toutes les `Tidhold:Thumbnails:CacheTrimInterval` | Retire les dossiers de travail restants, puis ramène les caches de vignettes et de documents à leur taille maximale, les moins récemment utilisés d'abord. |
| `SecretsAtRestUpgrade` | `Accounts` | Au démarrage | Chiffre les secrets de second facteur qu'une version antérieure a écrits en clair. |
| `SetupCodeIssuer` | `Accounts` | Au démarrage | Crée le code d'installation tant qu'aucun compte n'existe, ou retire celui qui reste d'avant le premier compte. |
| `SecurityLogWriter` | `Security` | En continu | Écrit les événements de sécurité en attente dans le journal de sécurité. |
| `UserRequestLimitsLoader` | `Network` | Au démarrage | Charge les limites de requêtes données à certains comptes. |
| `OperationsMonitor` | `Operations` | Au démarrage, puis toutes les `Tidhold:Notifications:CheckInterval` | Envoie une alerte pour une mise à jour annulée, puis lance les contrôles de santé et le comptage des erreurs et alerte par ntfy ou e-mail ([notifications](operations/notifications.fr.md)). |
| `StoredSettingsNotice` | `Settings` | Au démarrage | Écrit dans le journal que les valeurs modifiées dans l'administration sont mises de côté, quand le fichier de réglages le demande. |
| `ActivityWorker` | `Activity` | Toutes les `Tidhold:Activity:ScanInterval` et `Tidhold:Activity:DeliveryInterval` | Prévient les titulaires des liens sur le point d'expirer, supprime les entrées dont la durée de conservation est passée, et envoie les résumés. |

Un passage qui échoue sur une base occupée ou un dossier illisible est journalisé et retenté à l'intervalle suivant. Il
n'arrête jamais le serveur.

## 7. Mise à jour et retour arrière

Les versions sont installées côte à côte et la version active est désignée dans un fichier
([ADR 0004](adr/0004-updates-and-rollback.md), [ADR 0012](adr/0012-release-control-tool.md)) :

```text
/opt/tidhold/
├── releases/<version>/      server/, ctl/tidholdctl, deploy/, release.json
├── current-release          numéro de la version active
├── previous-release         numéro de la version d'avant
└── bin/                     tidhold-start (lancé par systemd) et tidholdctl
```

`tidhold-start` lit `current-release` et lance le serveur de cette version, donc changer de version revient à réécrire
un fichier et à redémarrer le service. Chaque fichier de pointage est remplacé par un renommage, donc un lecteur ne voit
jamais un demi-numéro. Un fichier verrou empêche deux opérations de `tidholdctl` de tourner en même temps.

`tidholdctl update <archive>` :

1. Copie l'archive et ses deux fichiers de signature dans un dossier privé et ne travaille que sur cette copie.
2. Vérifie la signature, puis la somme de contrôle, puis extrait la version, en refusant la version en cours, la
   précédente et une plus ancienne sauf avec `--allow-downgrade`.
3. Désigne la nouvelle version dans `current-release` et l'ancienne dans `previous-release`, puis redémarre le service.
   À son démarrage, le nouveau serveur sauvegarde la base avant de la migrer.
4. Attend `/health/ready`, puis vérifie que l'interface répond, que l'API refuse un appel sans connexion et qu'un lien
   public inconnu donne 404.

Si un contrôle échoue, l'outil revient à l'ancienne version, la redémarre et laisse `update-failure.json` dans le
dossier de données, pour que le serveur envoie une alerte à son prochain démarrage. Les migrations ajoutent au schéma
dans une version et retirent dans la suivante, donc la version précédente tourne sur la base migrée.
`tidholdctl rollback` revient à la version précédente. `rollback --restore-database` arrête en plus le service, met de
côté la base actuelle et remet la sauvegarde écrite avant la migration. `status` affiche les versions et indique si le
serveur répond, et `prune` supprime les anciennes versions au-delà de `Tidhold:Releases:ReleasesToKeep`.

`deploy/install.sh` crée le compte `tidhold` et les dossiers, installe le service et la clé des versions, puis laisse
`tidholdctl` installer la première version. `deploy/get-tidhold.sh` télécharge, vérifie et installe ou met à jour en une
commande. Les deux sont décrits dans [Installer, mettre à jour et revenir en arrière](operations/installation.fr.md).

## 8. Stratégie de test

`./verify.ps1` est le passage obligé de chaque modification. Ses étapes :

1. Restaurer les outils .NET et les paquets de l'interface.
2. Vérifier la mise en forme (`dotnet format`), les types de l'interface (`svelte-check` et `tsc`) et `npm audit`.
3. Lancer l'analyse SonarScanner.
4. Compiler l'interface, puis la solution en Release avec les avertissements traités comme des erreurs, et chercher les
   paquets vulnérables.
5. Lancer les tests de l'interface, puis tous les projets de test .NET avec la couverture, après avoir vérifié que le
   certificat de développement .NET est approuvé.
6. Envoyer les résultats à SonarQube et attendre la Quality Gate, qui doit passer.

| Suite | Ce qu'elle couvre |
|-------|-------------------|
| `tests/Tidhold.Server.Tests` | Tests unitaires et tests d'intégration du serveur à travers `WebApplicationFactory`, sur un dossier de données jetable : autorisation des routes, protections de la connexion, fichiers, partages, liens, WebDAV, aperçus avec un faux bac à sable et un faux LibreOffice, réglages, santé. |
| `tests/Tidhold.Ctl.Tests` | `tidholdctl` : ligne de commande, réglages, vérification de la signature et des sommes de contrôle, mise à jour et retour arrière face à de faux gestionnaires de service et serveurs, et l'outil d'empaquetage qui construit et signe les archives des versions. |
| `tests/Tidhold.Architecture.Tests` | Règles NetArchTest (pas de noms ni d'espaces de noms fourre-tout, pas de noms autosatisfaits) et analyses des sources : pas de masquage d'avertissement, pas de `catch` vide, pas de console ni d'horloge ambiante, pas de script externe dans l'interface, nommage des tests. `ConfigurationRulesTests` vérifie que chaque réglage figure dans `appsettings.json` et dans la référence de configuration dans les deux langues. `ProseRulesTests` vérifie qu'aucun texte ne relie deux phrases par un point-virgule. `ServiceUnitTests` vérifie ce dont les bacs à sable ont besoin dans l'unité systemd. |
| `tests/Tidhold.Tests.E2E` | Playwright avec Chromium face à un serveur lancé sur l'adresse de bouclage en HTTPS avec le certificat de développement .NET. Un authentificateur virtuel, branché par le protocole WebAuthn du navigateur, se connecte avec des clés d'accès. Les objets de page sont dans `Pages/`. |
| `web/` (vitest) | Tests unitaires de l'interface : client d'API, routeur, envois, formulaires, politique de cache du service worker. |
| `tests/Tidhold.SecurityScan.Tests` | L'outil qui prépare une instance jetable et évalue les rapports d'OWASP ZAP, de Nuclei et de testssl.sh. Les analyses elles-mêmes tournent avant une version avec `scripts/Test-Security.ps1` ([tests de sécurité](operations/security-tests.fr.md), [ADR 0014](adr/0014-security-test-suite.md)). |

Les captures d'écran de la documentation sont produites par `tests/Tidhold.Tests.E2E/DocumentationScreenshotTests.cs`.
Ces tests portent le trait `Category=Documentation` et sont laissés hors de `verify.ps1`. `scripts/Test-Install.ps1`
installe une version signée avec `get-tidhold.sh` dans un conteneur Debian jetable et vérifie qu'elle démarre.

## 9. Sujets et décisions

| Sujet | ADR |
|-------|-----|
| Processus, interface et modules | [0001](adr/0001-aspnet-core-api-with-svelte-interface.md), [0002](adr/0002-modular-monolith.md), [0007](adr/0007-interface-routing-and-api-client.md), [0015](adr/0015-visual-design.md), [0035](adr/0035-installable-app.md) |
| Stockage et fichiers | [0003](adr/0003-storage-model.md), [0008](adr/0008-file-storage-and-access.md), [0013](adr/0013-moving-a-home-between-locations.md), [0019](adr/0019-trash.md), [0021](adr/0021-storage-quotas.md), [0028](adr/0028-file-versions.md), [0030](adr/0030-search-by-name.md) |
| Partages et liens | [0009](adr/0009-shares-between-users.md), [0010](adr/0010-public-links.md), [0032](adr/0032-drop-links.md) |
| Comptes et sécurité | [0005](adr/0005-security-baseline.md), [0006](adr/0006-accounts-and-sign-in.md), [0016](adr/0016-data-protection-keys.md), [0020](adr/0020-account-deletion.md), [0022](adr/0022-secrets-at-rest.md) |
| Aperçus et médias | [0011](adr/0011-thumbnails-and-previews.md), [0018](adr/0018-thumbnails-in-a-separate-process.md), [0033](adr/0033-media-in-the-browser.md) |
| WebDAV | [0027](adr/0027-webdav-with-app-passwords.md), [0029](adr/0029-webdav-shares-and-locks.md) |
| Messagerie et activité | [0026](adr/0026-chat-module.md), [0034](adr/0034-activity-and-notifications.md) |
| Exploitation et réglages | [0023](adr/0023-diagnostics-and-notifications.md), [0024](adr/0024-settings-from-the-administration.md) |
| Langues | [0025](adr/0025-interface-languages.md), [0031](adr/0031-server-texts-in-the-accounts-language.md) |
| Versions et mises à jour | [0004](adr/0004-updates-and-rollback.md), [0012](adr/0012-release-control-tool.md), [0017](adr/0017-signed-releases.md) |
| Tests | [0014](adr/0014-security-test-suite.md) |

Le plan des travaux à venir est dans la [feuille de route](ROADMAP.md) (en anglais). L'ajout d'une langue est décrit dans
[Ajouter ou corriger une langue](translating.fr.md), et la sauvegarde des photos d'un téléphone dans
[Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md).
