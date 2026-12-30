# Architecture

[Documentation](README.fr.md) · [English version](architecture.md)

Cette page explique comment Tidhold est construit : ses composants, le trajet d'une requête, la place et la protection
des données, les tâches d'arrière-plan, l'installation des versions et les tests. Pour savoir pourquoi un choix a été
fait, consultez les [décisions d'architecture](adr/README.md) (en anglais). La
[référence de la configuration](configuration.fr.md) décrit les réglages, et le [guide utilisateur](user-guide.fr.md)
l'application elle-même.

## 1. Objectif et contraintes

Tidhold est un cloud de fichiers à installer sur son propre serveur. Les utilisateurs y rangent leurs fichiers, les
partagent entre eux ou par lien public, discutent, et ouvrent le tout dans d'autres applications grâce à WebDAV. Un
petit conteneur Linux derrière un reverse proxy doit suffire. Cet objectif impose quelques contraintes :

- **Un seul processus.** L'API, l'interface Svelte compilée, WebDAV et les pages des liens publics sont servis par un
  même serveur ASP.NET Core (.NET 10), qui se charge aussi des tâches d'arrière-plan. Pas de PHP, de Redis, de cron ni
  de serveur de base de données à côté.
- **Peu de mémoire.** Le ramasse-miettes fonctionne en mode station de travail (`DOTNET_gcServer=0`). Le serveur limite
  le nombre de traitements coûteux, comme les miniatures et les conversions de documents. Si vous n'utilisez pas la
  discussion ou WebDAV, vous pouvez les désactiver.
- **SQLite pour les métadonnées, le disque pour les fichiers.** Vos fichiers restent des fichiers ordinaires, rangés
  dans des dossiers. Vous pouvez les lire et les sauvegarder sans Tidhold.
- **La sécurité d'abord.** Même derrière un proxy, le serveur est exposé à Internet. Il refuse donc tout ce qu'il
  n'attend pas. Chaque limite est un réglage, avec une valeur par défaut sûre, vérifiée au démarrage. Voir
  [Modèle de sécurité](#5-modèle-de-sécurité).

## 2. Composants

```mermaid
flowchart LR
    browser["Navigateur ou téléphone<br/>application installable, service worker"]
    davClient["Clients WebDAV<br/>mots de passe d'application"]
    proxy["Reverse proxy<br/>Nginx Proxy Manager, TLS"]

    subgraph host["Hôte Linux ou conteneur LXC"]
        systemd["systemd<br/>tidhold.service"]
        ctl["tidholdctl<br/>update, rollback, status, prune"]
        settings["/etc/tidhold<br/>tidhold.json, tidholdctl.json,<br/>release-signing.pub"]

        subgraph server["Tidhold.Server, un seul processus Kestrel"]
            pipeline["Chaîne de traitement des requêtes<br/>Network, Blocking, Security, Accounts"]
            features["Points d'accès par fonctionnalité<br/>Accounts, Administration, Groups, Files,<br/>Links, Previews, Chat, Dav, Sync, Calendars,<br/>Activity, Push, Api"]
            shared["Services partagés<br/>Data, Storage, Settings, Operations,<br/>Health, Localization, Hosting, Interface"]
        end

        db[("SQLite<br/>tidhold.db")]
        data[("Dossier de données et<br/>emplacements de stockage")]
        thumb["Processus des miniatures<br/>même programme, libvips,<br/>dans bubblewrap"]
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

L'interface est une application Svelte 5, dans `web/`. Vite la compile dans `src/Tidhold.Server/wwwroot`, et le serveur
distribue le résultat comme de simples fichiers statiques
([ADR 0001](adr/0001-aspnet-core-api-with-svelte-interface.md)). Elle change de page d'après le fragment de l'URL, et
tous ses appels au serveur passent par un seul client d'API ([ADR 0007](adr/0007-interface-routing-and-api-client.md)).
Son service worker met en cache la coquille de l'application, et rien d'autre : ni fichiers, ni listes, ni réponses de
l'API ([ADR 0035](adr/0035-installable-app.md)). Les pages des liens publics n'en font pas partie. Le serveur les
produit lui-même, sans script.

Le serveur est un monolithe modulaire ([ADR 0002](adr/0002-modular-monolith.md)). À chaque fonctionnalité correspond un
dossier de `src/Tidhold.Server`, où l'on trouve ses points d'accès, ses services, ses classes de réglages et ses
méthodes d'enregistrement (`AddTidhold...` et `MapTidhold...`). `Program.cs` appelle ces méthodes tour à tour. La
discussion, WebDAV et les agendas peuvent être désactivés : leurs routes n'existent plus, et l'interface les masque.

| Dossier | Responsabilité |
|---------|----------------|
| `Access` | Les réseaux autorisés pour l'administration et pour l'espace connecté, enregistrés dans la base. La demande de remise à zéro, lue au démarrage. |
| `Accounts` | ASP.NET Core Identity : connexion par mot de passe, second facteur et clé d'accès, création du premier administrateur avec un code d'installation, liens d'invitation et de réinitialisation du mot de passe, sessions, contrôle anti-falsification. |
| `Activity` | Le fil d'activité de chaque compte, les avis d'expiration des liens, les résumés par e-mail ou ntfy. |
| `Administration` | La gestion des utilisateurs, la suppression des comptes, la règle d'accès à l'administration, le document OpenAPI facultatif. |
| `Api` | Les jetons d'API et leurs droits, les comptes de service, les adresses en `/api/v1/`, le format des erreurs. |
| `Blocking` | La liste des réseaux bloqués, gardée en mémoire et modifiable depuis l'administration. Les bannissements automatiques après plusieurs blocages, et la suppression des entrées expirées. |
| `Calendars` | Les agendas et carnets d'adresses de chaque compte, en CalDAV et CardDAV (`/dav-principal/`, `/dav-calendars/`, `/dav-contacts/`), et leur partage avec des comptes et des groupes ([ADR 0045](adr/0045-calendars-and-contacts.md)). |
| `Chat` | Les discussions et leurs messages, livrés en direct par des événements que le serveur envoie (server-sent events). |
| `Data` | Le modèle Entity Framework Core sur SQLite, les migrations et leur exécution au démarrage, les sauvegardes de la base, son contrôle de santé. |
| `Dav` | WebDAV pour le dossier personnel (`/dav/`) et les dossiers partagés (`/dav-shares/`), les mots de passe d'application, les verrous. |
| `Emergency` | Le verrouillage du serveur et la récupération d'un compte administrateur, demandés par `tidholdctl`. |
| `Files` | Les dossiers personnels et tout ce qu'on y fait : dossiers, envois, téléchargements, partages, corbeille, versions, recherche par nom. Les quotas, les emplacements de stockage et le déplacement d'un dossier personnel de l'un à l'autre. |
| `Groups` | Les groupes de comptes, qui servent aux partages et à la discussion. |
| `Health` | `/health/live` et `/health/ready`, avec les contrôles qu'ils lancent. |
| `Hosting` | Le fichier de réglages de l'administrateur, désigné par `TIDHOLD_SETTINGS`, et la liste des modules activés. |
| `Interface` | L'envoi de l'interface compilée et de sa page de repli. |
| `Links` | Les liens publics et les liens de dépôt, avec les pages et les téléchargements que les visiteurs trouvent sous `/s/`. |
| `Localization` | Les textes du serveur dans la langue du compte, lus dans les fichiers de langue de l'interface. |
| `Network` | Les en-têtes transmis par les proxys de confiance, la limitation de débit par compte et par adresse. |
| `Nextcloud` | La partie de l'import Nextcloud qui se fait dans le serveur : le compte, les agendas et les contacts. |
| `Operations` | La page de diagnostic, le décompte des erreurs, les alertes par ntfy, e-mail ou webhook, le rapport d'une mise à jour échouée. |
| `Passwords` | Le hachage Argon2id, le nombre de vérifications simultanées, le refus des mots de passe trop connus. |
| `Previews` | Les miniatures, les aperçus de documents, les médias lus dans le navigateur, le cache des aperçus. |
| `Push` | Les notifications envoyées aux navigateurs et aux téléphones (Web Push). |
| `Security` | Les en-têtes de sécurité, HSTS, le journal de sécurité, les clés Data Protection, les jetons aléatoires. |
| `Settings` | Les réglages modifiés depuis l'administration, enregistrés dans la base. |
| `Storage` | Le dossier de données, sa vérification au démarrage et son espace libre. |
| `Sync` | Ce dont Tidhold Sync a besoin : le journal des changements, le signal d'un changement, les envois en plusieurs parties, la date d'origine des fichiers. |

En dehors du serveur, `src/Tidhold.Ctl` contient `tidholdctl`, l'outil qui installe les versions (voir
[Mise à jour et retour arrière](#7-mise-à-jour-et-retour-arrière)). Dans `deploy/`, vous trouverez les scripts
d'installation, l'unité systemd, les lanceurs, les scripts d'isolation, ainsi que le filtre et la prison fail2ban.

## 3. Chaîne de traitement des requêtes

`Program.cs` enchaîne les étapes ci-dessous.

1. **En-têtes transmis** (`UseTidholdForwardedHeaders`). Cette étape passe en premier pour que toutes les autres voient
   la vraie adresse du client et son schéma. Tidhold ne tient compte de `X-Forwarded-For` et de `X-Forwarded-Proto` que
   s'ils viennent d'un proxy déclaré dans `Tidhold:ReverseProxy`. Sans proxy déclaré, il les ignore. Si une adresse non
   déclarée les envoie, le journal le signale une fois. Les en-têtes `X-Original-*` envoyés par un client sont retirés.
2. **Version de l'API et routage** (`UseTidholdApiVersionPaths`, `UseRouting`). Une adresse de l'API stable, comme
    `/api/v1/files/list`, est ramenée à la route interne `/api/files/list`. Le routage vient juste après, et les étapes
    suivantes savent donc quel point d'accès la requête vise.
3. **Gestionnaire d'exceptions.** Une exception non gérée devient une réponse d'erreur. Un corps de requête mal formé
   garde son code 400 au lieu de se transformer en erreur 500.
4. **Liste de blocage** (`UseTidholdBlockList`). Un réseau bloqué reçoit une erreur 403, et rien d'autre n'est exécuté.
   L'événement est inscrit au journal de sécurité. Comme cette étape vient après le gestionnaire d'exceptions, une panne
   de la base pendant la lecture de la liste donne la même réponse que n'importe quelle autre erreur.
5. **Corps des erreurs** (`UseTidholdProblemBodies`). Une erreur de l'API sans corps en reçoit un au format
    `problem+json`.
6. **Réseaux autorisés** (`UseTidholdSignedInArea`). Si l'administrateur a limité l'espace connecté à certains réseaux,
    les requêtes venues d'ailleurs s'arrêtent ici.
7. **En-têtes de sécurité** (`UseSecurityHeaders`). Toutes les réponses reçoivent les en-têtes configurés. Celles de
   l'API reçoivent aussi `Cache-Control: no-store`, sauf si elles fixent elles-mêmes leur mise en cache.
8. **HSTS**, sauf dans l'environnement de développement.
9. **Authentification.** Tidhold lit le cookie de session d'ASP.NET Core Identity.
10. **Connexion WebDAV** (`UseTidholdDavSignIn`), quand WebDAV est activé. Sous `/dav/` et sous les racines des agendas
   et des contacts, seul un mot de passe d'application est accepté. Si la requête contient aussi un cookie de session,
   il est ignoré. Une session du navigateur ne donne donc jamais accès à WebDAV, aux agendas ni aux contacts.
11. **Jetons d'API** (`UseTidholdApiTokens`). Tidhold vérifie le jeton de la requête et les droits qu'il donne.
12. **Limitation de débit.** Placée après l'authentification, elle compte les requêtes d'un utilisateur connecté pour son
   compte, et les autres pour leur adresse.
13. **Refus du HTTP simple** (`UseTidholdPlainHttpGuard`). La connexion ne fonctionne qu'en HTTPS. Tidhold l'explique au
    lieu d'afficher une page qui ne pourrait pas marcher.
14. **Fichiers de l'interface** (`UseTidholdInterfaceFiles`). L'interface compilée est publique, donc servie avant
   l'autorisation. Les fichiers de `/assets` restent longtemps en cache, car leur nom contient une empreinte de leur
   contenu. Le navigateur revérifie les autres à chaque visite, et une mise à jour lui parvient ainsi tout de suite.
15. **Contrôle anti-falsification** (`UseAntiforgeryHeaderCheck`). Toute requête d'API qui modifie des données doit
    fournir le jeton anti-falsification dans l'en-tête `X-XSRF-TOKEN`. Cette étape est nécessaire parce que l'interface
    envoie du JSON, alors qu'ASP.NET Core ne vérifie de lui-même que les formulaires.
16. **Autorisation.** Un point d'accès exige un utilisateur connecté, sauf s'il indique le contraire.
17. **Cache de sortie.** Il ne sert qu'au contrôle de disponibilité.
18. **Points d'accès**, déclarés fonctionnalité par fonctionnalité : santé, comptes, administration, groupes, fichiers,
    liens publics, aperçus, discussion, WebDAV, synchronisation, agendas et contacts, activité, notifications, API. Une route `/api/` inconnue renvoie une erreur 404 au format
    `problem+json`. Pour tout autre chemin inconnu, le serveur envoie le fichier `index.html` de l'interface.

## 4. Modèle de stockage

Les fichiers sont sur le disque, et tout ce que Tidhold sait d'eux est dans SQLite
([ADR 0003](adr/0003-storage-model.md)). La base contient les comptes, les partages, les liens, les entrées de la
corbeille, les versions, les réglages, les messages et l'activité. Elle utilise un journal d'écriture anticipée (WAL).

Les fichiers sont rangés dans des emplacements de stockage. Le premier s'appelle `Default` et correspond au dossier
`files` du dossier de données. Un administrateur peut en ajouter d'autres, par exemple sur un second disque, puis y
déplacer le dossier personnel d'un utilisateur ([ADR 0013](adr/0013-moving-a-home-between-locations.md)).

Aucun chemin envoyé par un utilisateur n'atteint le disque sans passer par la classe `FileAccessPolicy`. C'est elle, et
elle seule, qui transforme un utilisateur, un espace et un chemin relatif en chemin réel
([ADR 0008](adr/0008-file-storage-and-access.md)).

L'emplacement du dossier de données se règle avec `Tidhold:Storage:DataDirectory`. Les réglages fournis le placent dans
`/var/lib/tidhold`. Voici ce qu'il contient par défaut :

```text
/var/lib/tidhold/
├── tidhold.db                  base de données (Tidhold:Database:FileName)
├── backups/                    copies de la base faites avant une migration
├── keys/                       clés Data Protection, lisibles par le seul compte du service
├── logs/security.log           journal de sécurité lu par fail2ban
├── cache/
│   ├── thumbnails/             miniatures WebP
│   ├── documents/              documents convertis en PDF
│   └── work/<id>/              copie d'une source pendant qu'un processus isolé la traite
├── setup-code                  seulement tant qu'aucun compte n'existe
├── update-failure.json         laissé par tidholdctl après une mise à jour annulée, lu au démarrage suivant
└── files/                      l'emplacement de stockage Default
    ├── homes/<id utilisateur>/                       dossier personnel de chaque utilisateur
    ├── trash/<id utilisateur>/<id entrée>/<nom>      un fichier ou un dossier supprimé
    ├── trash/<id utilisateur>/<id version>/content   une version précédente d'un fichier remplacé
    ├── trash/.restoring/                             entrées en cours de restauration
    ├── deleted/<id fiche>/home, trash                fichiers d'un compte supprimé
    ├── .tidhold-location-<id>                        prouve que le bon disque est monté
    ├── .uploads/<id>.part                            envois en cours
    ├── .uploads/<id>.resume                          gros fichiers envoyés en plusieurs parties, jusqu'à la dernière
    ├── .moves/<id déplacement>/                      dossier personnel en cours de copie vers cet emplacement
    └── .moved/<id déplacement>/                      dossier personnel mis de côté après son déplacement
```

Tous les emplacements de stockage sont organisés de la même façon, et chaque dossier a sa raison d'être :

- **La corbeille et les versions** restent dans l'emplacement du dossier personnel d'où elles viennent. Supprimer un
  fichier revient donc à le renommer sur le même disque ([ADR 0019](adr/0019-trash.md),
  [ADR 0028](adr/0028-file-versions.md)).
- **Un envoi** est d'abord écrit dans `.uploads`, puis déplacé à sa place une fois reçu en entier. Si le transfert est
  coupé, aucun fichier à moitié écrit n'apparaît dans le dossier personnel.
- **Un compte supprimé** laisse son dossier personnel et sa corbeille sous `deleted/`, jusqu'à ce qu'un administrateur
  les retire ([ADR 0020](adr/0020-account-deletion.md)).

Le quota d'un compte porte sur son dossier personnel, sa corbeille et ses envois inachevés ([ADR 0021](adr/0021-storage-quotas.md)).

Le fichier `.tidhold-location-<id>` prouve que le bon disque est monté. Sous Linux, quand un disque est absent, le
dossier où il est monté d'habitude existe toujours, mais il est vide. Si ce fichier manque, Tidhold considère
l'emplacement comme indisponible et n'y lit ni n'y écrit rien ([ADR 0059](adr/0059-tidhold-sync-client.md)).

En dehors du dossier de données :

| Chemin | Contenu |
|--------|---------|
| `/etc/tidhold/tidhold.json` | Les réglages de l'administrateur, désignés par `TIDHOLD_SETTINGS`. Ils l'emportent sur `appsettings.json`, et les variables d'environnement l'emportent sur eux. |
| `/etc/tidhold/tidholdctl.json` | Les réglages de `tidholdctl`. |
| `/etc/tidhold/release-signing.pub` | La clé publique qui vérifie la signature de chaque version avant son installation. |
| `/opt/tidhold/` | Les versions installées côte à côte, les lanceurs et `tidholdctl` (voir [Mise à jour et retour arrière](#7-mise-à-jour-et-retour-arrière)). |

Les réglages modifiés dans l'administration sont enregistrés dans la base et l'emportent sur les fichiers. Certains ne
se changent toutefois que dans le fichier de réglages : ceux qui pourraient ouvrir l'accès au serveur, déplacer ses
données ou affaiblir ses protections ([ADR 0024](adr/0024-settings-from-the-administration.md)).

## 5. Modèle de sécurité

Cette partie décrit les protections intégrées à Tidhold, dont l'[ADR 0005](adr/0005-security-baseline.md) fixe le socle.
Le conteneur, le proxy, le pare-feu et les sauvegardes sont l'affaire de l'administrateur : voir
[Durcir un serveur Tidhold](operations/hardening.fr.md). Si vous trouvez une vulnérabilité, suivez la
[politique de sécurité](../SECURITY.fr.md).

### Comptes et connexion

Les comptes s'appuient sur ASP.NET Core Identity ([ADR 0006](adr/0006-accounts-and-sign-in.md)). Un mot de passe doit
avoir une longueur minimale, sans autre règle de composition.

Pour créer le premier administrateur, il faut un code d'installation à usage unique. Tant qu'aucun compte n'existe, le
serveur écrit ce code dans le dossier de données et dans son journal. Un inconnu qui tombe sur une instance neuve ne
peut donc pas en prendre possession. Ensuite, c'est un administrateur qui crée les comptes, et chacun choisit son mot de
passe grâce à un lien d'invitation.

Le cookie de session et les autres cookies sont `Secure`, `HttpOnly` et `SameSite=Strict`. Leur nom commence par défaut
par `__Host-`. Une session dure `Tidhold:Accounts:SessionLifetime`, et le serveur la revérifie régulièrement auprès du
compte. C'est ainsi que les autres sessions se ferment après un changement de mot de passe, un clic sur « Se déconnecter
partout » ou la désactivation du compte.

Le second facteur est au choix une application d'authentification (TOTP), avec des codes de secours, ou une clé d'accès.
Se connecter avec une clé d'accès compte pour les deux facteurs. Dès qu'un compte a un second facteur, il faut redonner
son mot de passe et l'un des facteurs en place pour en ajouter, en remplacer ou en retirer un (ADR 0077).

### Protection contre les essais de mots de passe

- Un compte se verrouille après `Tidhold:SignInProtection:AccountMaxFailures` échecs. Une adresse se verrouille après
  `AddressMaxFailures` échecs, quels que soient les comptes essayés. À chaque verrouillage consécutif, la durée double,
  jusqu'à un maximum.
- Le serveur ne vérifie qu'un mot de passe à la fois par adresse et par compte. Lancer une rafale d'essais en parallèle
  n'aide donc pas à échapper aux compteurs.
- Si le compte n'existe pas ou s'il est verrouillé, la réponse prend quand même le temps d'une vérification de mot de
  passe. On ne peut donc pas deviner quels noms d'utilisateur existent en mesurant les temps de réponse.
- La limitation de débit accepte `Tidhold:RateLimiting:PermitLimit` requêtes par période. Elle compte par compte pour un
  utilisateur connecté, et par adresse pour les autres. La synchronisation, faite avec un mot de passe d'application, a son propre compte, réglé
  par `Tidhold:RateLimiting:SyncPermitLimit` ([ADR 0062](adr/0062-request-limit-of-the-synchronisation.md)). En IPv6, elle compte par défaut par réseau `/64`. Une requête de
  trop reçoit une erreur 429 avec `Retry-After`.
- La liste de blocage refuse des réseaux entiers, avant tout autre traitement. Une adresse verrouillée plusieurs fois y
  entre pour un temps ([ADR 0039](adr/0039-allowed-networks-and-automatic-bans.md)).
- Quand l'administrateur a limité l'espace connecté à certains réseaux, toute requête venue d'ailleurs reçoit une erreur
  403. Seuls les pages des liens et les contrôles de santé restent accessibles.

### Journal de sécurité et fail2ban

Le fichier `logs/security.log` garde la trace des événements suivants, dans un format stable :

- les connexions échouées ;
- les seconds facteurs et les clés d'accès refusés ;
- les codes d'installation et les jetons de lien rejetés ;
- les mauvais mots de passe de lien et les mauvais mots de passe d'application ;
- les adresses bloquées et les refus de la limitation de débit.

Une seule tâche d'arrière-plan écrit dans ce fichier, pour qu'une requête n'attende jamais le disque.

`deploy/fail2ban` fournit un filtre et une prison pour ce journal ([fail2ban](operations/fail2ban.fr.md)). Le filtre ne
tient pas compte des liens publics inconnus, même s'ils sont inscrits au journal. N'importe quelle page web peut en
effet pousser un navigateur à demander un lien mort, et son utilisateur n'y serait pour rien.

### Administration

Pour que l'administration réponde, il faut réunir trois conditions :

- la requête vient d'un réseau de `Tidhold:Administration:AllowedNetworks`, ou de n'importe où si cette liste est vide ;
- le compte est administrateur, ce que le serveur relit dans la base à chaque requête ;
- la session a été ouverte avec un second facteur ou une clé d'accès.

Un administrateur qui n'a pas de second facteur n'y a donc pas accès.

### WebDAV et mots de passe d'application

WebDAV n'accepte que l'authentification HTTP Basic, avec un mot de passe d'application
([ADR 0027](adr/0027-webdav-with-app-passwords.md)). Ce mot de passe est fait de 160 bits aléatoires. Tidhold ne
l'affiche qu'une fois et n'en garde que l'empreinte SHA-256. Il n'ouvre que les fichiers, et se révoque sans toucher aux
autres. Un mauvais mot de passe d'application est compté pour l'adresse, comme un échec de connexion.

Les agendas et les contacts ont leurs propres mots de passe d'application, qui n'ouvrent aucun fichier
([ADR 0045](adr/0045-calendars-and-contacts.md)). À l'inverse, un mot de passe limité à un dossier n'ouvre aucun agenda.
Un agenda ou un carnet d'adresses ne s'ouvre que pour son propriétaire, ou pour ceux avec qui il est partagé,
directement ou par un groupe. Tous les autres reçoivent une erreur 404 : un compte ne peut pas savoir qu'un agenda
existe chez quelqu'un d'autre.

Le serveur lit les requêtes CalDAV et CardDAV sans DTD ni résolveur, et limite la taille de chaque requête et de chaque
objet enregistré. Il refuse un corps qui imbrique plus de 32 éléments avant même de le charger. Les événements et les
fiches comptent dans le quota de stockage du propriétaire de l'agenda. Pour préparer un rapport, le serveur lit les
objets par lots.

Un client de synchronisation se connecte de la même façon, et ne sort pas du dossier de son mot de passe d'application
([ADR 0059](adr/0059-tidhold-sync-client.md)). Le risque serait qu'il prenne une panne du serveur pour une suppression
de fichiers. Deux précautions l'évitent :

- Le serveur ne déclare un élément absent que si le disque le confirme. Ce qu'il n'arrive pas à lire ou à ouvrir est
  marqué `unavailable`.
- La réponse de `/dav-sync/tree` se termine par une ligne qui confirme que la liste est complète. Si le disque disparaît
  ou si le dossier personnel est déplacé entre-temps, cette ligne manque.

### Liens publics et liens de dépôt

L'adresse d'un lien public contient un jeton de 256 bits aléatoires. Tidhold l'affiche une seule fois et n'enregistre
que son empreinte SHA-256. Chaque lien a une date d'expiration. Son créateur peut y ajouter une limite de
téléchargements et un mot de passe, haché par le même composant d'Identity que ceux des comptes
([ADR 0010](adr/0010-public-links.md)). Après plusieurs mauvais mots de passe, le lien se verrouille un moment, même si
les essais viennent d'adresses différentes.

Avec un lien de dépôt, des visiteurs envoient des fichiers dans un dossier, jusqu'à une taille totale fixée à l'avance
([ADR 0032](adr/0032-drop-links.md)).

Les pages destinées aux visiteurs ne contiennent aucun script. Un fichier téléchargé part toujours en pièce jointe, avec
un type opaque. Un fichier HTML ou SVG enregistré dans Tidhold ne peut donc jamais s'exécuter dans l'origine de
l'application.

### En-têtes HTTP

Tidhold ajoute à chaque réponse les en-têtes de `Tidhold:SecurityHeaders`. Voici les valeurs par défaut :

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

HSTS est déjà envoyé par le serveur : ne l'ajoutez pas une seconde fois dans le proxy. L'interface ne charge aucun
script ni aucune feuille de style externe, et un test d'architecture le vérifie.

### Processus auxiliaires isolés

Une image ou un document piégé ne doit jamais atteindre la mémoire du serveur
([ADR 0018](adr/0018-thumbnails-in-a-separate-process.md)). Des processus séparés s'en occupent.

- **Miniatures.** Le serveur lance son propre programme avec `--make-thumbnail` et un dossier de travail où il a copié
  l'image. Ce second processus décode l'image avec libvips, écrit une miniature WebP, puis se termine. Il ne reçoit que
  quelques variables d'environnement, comme `PATH` et `LANG`. Si bubblewrap peut créer un bac à sable sur la machine,
  `get-tidhold.sh` installe `/usr/local/bin/tidhold-thumbnail` et l'indique dans `Tidhold:Thumbnails:SandboxCommand`. Le
  processus n'a alors plus de réseau et ne voit pas les autres processus. Le système et le programme du serveur sont en
  lecture seule, et la seule donnée visible est son dossier de travail.
- **Documents bureautiques.** `Tidhold:Previews:LibreOfficePath` désigne `tidhold-soffice`, qui lance LibreOffice dans
  bubblewrap avec les mêmes restrictions. LibreOffice y a son propre profil et une copie du document
  ([ADR 0011](adr/0011-thumbnails-and-previews.md), [aperçus](operations/previews.fr.md)).

Après chaque exécution, le script d'isolation nettoie le dossier de travail : il en retire les liens, les tubes et les
autres fichiers spéciaux. Le serveur n'y lit donc que des fichiers ordinaires. Des réglages limitent la taille de chaque
résultat, la durée de chaque exécution et le nombre d'exécutions simultanées.

L'unité systemd restreint aussi le serveur lui-même. Il a son propre compte, `tidhold`, sans privilège. Il ne peut
écrire que dans le dossier de données, n'a droit qu'à une partie des appels système et ne peut joindre aucune adresse en
dehors des réseaux locaux.

### Clés et secrets au repos

Les cookies de session et les jetons anti-falsification sont protégés par des clés Data Protection, rangées dans
`keys/`. Le nom d'application associé à ces clés ne change jamais, pour qu'une version puisse lire ce que la précédente
a protégé ([ADR 0016](adr/0016-data-protection-keys.md)). Le dossier est réservé au compte du service, et le serveur
refuse de démarrer s'il ne peut pas y écrire. Sous Linux, les clés ne sont pas chiffrées. Les droits de ce dossier sont
donc importants.

Ces clés servent aussi à chiffrer les secrets de second facteur gardés par Identity et les réglages secrets enregistrés
dans la base. Quelqu'un qui volerait la base seule ne pourrait lire ni les uns ni les autres. En revanche, Tidhold ne
chiffre pas les fichiers : c'est le rôle du chiffrement du disque ([ADR 0022](adr/0022-secrets-at-rest.md)).

### Versions signées

Chaque version est publiée avec un fichier `SHA256SUMS.txt` et sa signature ECDSA, `SHA256SUMS.txt.sig`. `tidholdctl`
vérifie d'abord la signature, puis compare l'archive aux sommes de contrôle ([ADR 0017](adr/0017-signed-releases.md)).
Il utilise toujours la clé installée une fois pour toutes dans `/etc/tidhold/release-signing.pub`, jamais une clé
fournie dans la nouvelle archive.

`get-tidhold.sh` contient la même clé publique. Il vérifie le téléchargement avec elle avant de lancer quoi que ce soit.

## 6. Services d'arrière-plan

Ces services démarrent l'un après l'autre, dans l'ordre où ils sont enregistrés, avant que le serveur réponde à sa
première requête. Leurs réglages sont décrits dans la [référence de la configuration](configuration.fr.md).

| Service | Dossier | Quand | Ce qu'il fait |
|---------|---------|-------|---------------|
| `DataDirectoryStartupCheck` | `Storage` | Au démarrage | Crée le dossier de données au premier lancement. Si le serveur ne peut pas y écrire, il bloque le démarrage. |
| `KeyFolderStartupCheck` | `Security` | Au démarrage | Bloque le démarrage si le serveur ne peut pas écrire dans le dossier des clés. |
| `DatabaseMigrator` | `Data` | Au démarrage | Migre la base. Si la version modifie un schéma existant, il commence par la copier dans `backups/`, où il garde `Tidhold:Database:BackupsToKeep` copies. |
| `StorageLocationMarkerStartup` | `Files` | Au démarrage | Marque les disques des emplacements créés par une version antérieure. Si le disque d'un emplacement n'est pas celui que Tidhold connaît, il le signale dans le journal. |
| `UploadLeftoverStartup` | `Files` | Au démarrage | Supprime les fichiers partiels laissés par des envois qu'un arrêt ou un plantage a interrompus. |
| `TrashPurgeWorker` | `Files` | Au démarrage, puis selon `Tidhold:Trash:PurgeInterval` | Termine le nettoyage de la corbeille qu'un arrêt a pu interrompre. Supprime ensuite ce qui a dépassé sa durée de conservation : entrées de la corbeille, versions précédentes, lignes du journal des changements et envois inachevés. |
| `HomeMoveWorker` | `Files` | Au démarrage, puis à la demande | Reprend un déplacement interrompu, puis déplace un par un les dossiers personnels en attente. |
| `PreviewCacheTrimmer` | `Previews` | Au démarrage, puis selon `Tidhold:Thumbnails:CacheTrimInterval` | Supprime les dossiers de travail oubliés. Ramène ensuite les caches de miniatures et de documents à leur taille maximale, en retirant d'abord ce qui n'a pas servi depuis longtemps. |
| `SecretsAtRestUpgrade` | `Accounts` | Au démarrage | Chiffre les secrets de second facteur qu'une version antérieure avait enregistrés en clair. |
| `SetupCodeIssuer` | `Accounts` | Au démarrage | Crée le code d'installation tant qu'aucun compte n'existe. Une fois le premier compte créé, supprime le code qui resterait. |
| `SecurityLogWriter` | `Security` | En continu | Inscrit au journal de sécurité les événements en attente. |
| `UserRequestLimitsLoader` | `Network` | Au démarrage | Charge les limites de requêtes propres à certains comptes. |
| `ComposedNamesStartup` | `Files` | Au démarrage, une seule fois | Réécrit sous leur forme composée les noms accentués que les versions antérieures à la 0.11 gardaient tels que les Mac les envoient. |
| `AllowedNetworksClearRequest`, `LockdownRequest`, `AdministratorRecoveryRequest`, `NextcloudImportRequest` | `Access`, `Emergency`, `Nextcloud` | Au démarrage | Appliquent ce que `tidholdctl` a demandé dans un fichier : vider les réseaux autorisés, verrouiller le serveur, récupérer un administrateur, importer un compte Nextcloud. |
| `AutoBanWorker` | `Blocking` | En continu | Compte les verrouillages dus à chaque adresse et bannit celle qui atteint la limite. |
| `BlockListPurgeWorker` | `Blocking` | À intervalles réguliers | Supprime les blocages arrivés à échéance. |
| `ChatRetentionWorker` | `Chat` | À intervalles réguliers | Supprime les messages plus anciens que la durée choisie par l'administrateur. |
| `ExpiredLinkCleanupWorker` | `Links` | À intervalles réguliers | Supprime les liens publics expirés depuis longtemps. |
| `PushWorker` | `Push` | En continu | Envoie les notifications en attente, quelques-unes à la fois. |
| `OperationsMonitor` | `Operations` | Au démarrage, puis selon `Tidhold:Notifications:CheckInterval` | Prévient si une mise à jour a été annulée. Lance ensuite les contrôles de santé, compte les erreurs et envoie les alertes par ntfy, e-mail ou webhook ([notifications](operations/notifications.fr.md)). |
| `StoredSettingsNotice` | `Settings` | Au démarrage | Quand le fichier de réglages demande d'ignorer les valeurs modifiées dans l'administration, le rappelle dans le journal. |
| `ActivityWorker` | `Activity` | Selon `Tidhold:Activity:ScanInterval` et `Tidhold:Activity:DeliveryInterval` | Prévient les propriétaires des liens qui vont expirer, supprime les entrées trop anciennes et envoie les résumés. |

Il arrive qu'un passage échoue, parce que la base est occupée ou qu'un dossier est illisible. L'erreur est alors
inscrite au journal, et le service réessaie à l'intervalle suivant. Le serveur, lui, ne s'arrête jamais pour cela.

## 7. Mise à jour et retour arrière

Les versions sont installées côte à côte, et un simple fichier indique laquelle est active
([ADR 0004](adr/0004-updates-and-rollback.md), [ADR 0012](adr/0012-release-control-tool.md)) :

```text
/opt/tidhold/
├── releases/<version>/      server/, ctl/tidholdctl, deploy/, release.json
├── current-release          numéro de la version active
├── previous-release         numéro de la version d'avant
├── restore-unfinished       présent tant qu'une restauration ne s'est pas bien terminée
└── bin/                     tidhold-start (lancé par systemd) et tidholdctl
```

`tidhold-start` lit `current-release` et lance le serveur de cette version. Pour changer de version, il suffit donc de
réécrire ce fichier et de redémarrer le service. Le nouveau contenu est mis en place par un renommage : personne ne peut
lire un numéro à moitié écrit. Un fichier verrou empêche aussi de lancer deux opérations de `tidholdctl` en même temps.

Voici ce que fait `tidholdctl update <archive>` :

1. Il copie l'archive et ses deux fichiers de signature dans un dossier privé. La suite ne porte que sur cette copie.
2. Il vérifie la signature, puis la somme de contrôle, et extrait la version. Il refuse la version en cours et la
   précédente. Il refuse aussi une version plus ancienne, sauf avec `--allow-downgrade`.
3. Il inscrit la nouvelle version dans `current-release` et l'ancienne dans `previous-release`, puis redémarre le
   service. En démarrant, le nouveau serveur sauvegarde la base avant de la migrer.
4. Il attend que `/health/ready` réponde. Il vérifie ensuite que l'interface s'affiche, que l'API refuse un appel sans
   connexion et qu'un lien public inconnu renvoie une erreur 404.

Si l'un de ces contrôles échoue, l'outil remet l'ancienne version en service et dépose `update-failure.json` dans le
dossier de données. Au démarrage suivant, le serveur trouve ce fichier et envoie une alerte. L'ancienne version sait
lire la base migrée, car une migration ne fait qu'ajouter des éléments au schéma. Ceux qui ne servent plus ne sont
retirés qu'à la version suivante.

Les autres commandes :

- `tidholdctl rollback` revient à la version précédente.
- `rollback --restore-database` arrête aussi le service, met la base actuelle de côté et remet la sauvegarde faite avant
  la migration.
- `status` affiche les versions installées et indique si le serveur répond.
- `prune` supprime les anciennes versions, et garde celles que prévoit `Tidhold:Releases:ReleasesToKeep`.

Tidhold Sync, le client de synchronisation, a son moteur dans `src/Tidhold.Sync`. Deux programmes l'utilisent :
`src/Tidhold.Sync.Cli`, sans fenêtre, et `src/Tidhold.Sync.Desktop`, une application Avalonia. Pour parler au serveur,
le client n'a que WebDAV et les routes `/dav-sync/`. Ces routes donnent le contenu d'un dossier, le journal des
changements, le signal d'un changement et l'identité du dossier qu'ouvre le mot de passe. Elles reçoivent aussi les
envois en plusieurs parties. L'[ADR 0059](adr/0059-tidhold-sync-client.md) fixe les règles du client, et
l'[ADR 0060](adr/0060-packages-and-updates-of-tidhold-sync.md) décrit ses paquets et ses mises à jour. Chaque dossier relié
a sa propre base et ses propres tours de synchronisation ([ADR 0061](adr/0061-several-folders-in-tidhold-sync.md)).

Deux scripts servent à l'installation. `deploy/install.sh` crée le compte `tidhold` et les dossiers, met en place le
service et la clé des versions, puis laisse `tidholdctl` installer la première version. `deploy/get-tidhold.sh` fait
tout en une commande : il télécharge Tidhold, le vérifie, puis l'installe ou le met à jour. `tidholdctl update`, sans
fichier, lance le script fourni avec la version en place. Une fois la nouvelle version vérifiée, celui-ci passe la main au
sien ([ADR 0064](adr/0064-update-command-with-the-script-of-the-release.md)). Voir
[Installer, mettre à jour et revenir en arrière](operations/installation.fr.md).

À partir de la version 1.0, quatre choses resteront compatibles pendant toute la durée de la version 1
([ADR 0054](adr/0054-what-1-0-keeps-compatible.md)). Un test surveille chacune d'elles et fait échouer la compilation en
cas d'écart :

- l'API sous `/api/v1`, comparée à sa copie publiée `docs/api/openapi-v1.json` ;
- les migrations de la base, listées avec leur empreinte dans `compatibility/migrations.txt` : une fois enregistrée, une
  migration ne change plus ;
- les noms des réglages, listés dans `compatibility/settings.txt`, pour que le fichier de réglages d'un serveur déjà
  installé reste valable ;
- le format des sauvegardes, dont le `manifest.json` contient un numéro de format.

## 8. Stratégie de test

Aucune modification n'est acceptée sans être passée par `./verify.ps1`. Voici ce que fait ce script :

1. Il restaure les outils .NET et les paquets de l'interface.
2. Il vérifie la mise en forme (`dotnet format`), les types de l'interface (`svelte-check` et `tsc`) et `npm audit`.
3. Il démarre l'analyse SonarScanner.
4. Il compile l'interface, puis la solution en Release, où le moindre avertissement est une erreur. Il cherche aussi les
   paquets vulnérables.
5. Il s'assure que le certificat de développement .NET est approuvé, puis lance les tests de l'interface et tous les
   projets de test .NET, en mesurant la couverture.
6. Il envoie les résultats à SonarQube et attend la Quality Gate, qui doit réussir.

GitHub lance le même script, sans SonarQube, à chaque envoi sur `main` et pour chaque pull request
([ADR 0065](adr/0065-verification-on-github.md)).

| Suite | Ce qu'elle couvre |
|-------|-------------------|
| `tests/Tidhold.Server.Tests` | Le serveur, par des tests unitaires et des tests d'intégration avec `WebApplicationFactory`, sur un dossier de données jetable : autorisation des routes, protection de la connexion, fichiers, partages, liens, WebDAV, aperçus avec un faux bac à sable et un faux LibreOffice, réglages, santé. |
| `tests/Tidhold.Ctl.Tests` | `tidholdctl` : ligne de commande, réglages, vérification de la signature et des sommes de contrôle, mise à jour et retour arrière avec de fausses commandes de service et de faux serveurs. Teste aussi l'outil qui construit et signe les archives des versions. |
| `tests/Tidhold.Architecture.Tests` | Les règles d'écriture du code. NetArchTest refuse les noms et les espaces de noms fourre-tout, ainsi que les noms qui vantent leur propre qualité. L'analyse des sources refuse les avertissements masqués, les `catch` vides, les accès directs à la console ou à l'horloge et les scripts externes dans l'interface. Elle contrôle aussi le nom des tests. `ConfigurationRulesTests` vérifie que chaque réglage figure dans `appsettings.json` et dans la référence de la configuration, dans les deux langues. `ProseRulesTests` vérifie qu'aucun texte ne relie deux phrases par un point-virgule. `ServiceUnitTests` vérifie que l'unité systemd laisse aux bacs à sable ce dont ils ont besoin. |
| `tests/Tidhold.Tests.E2E` | L'application dans un vrai navigateur, avec Playwright et Chromium. Le serveur écoute sur l'adresse de bouclage, en HTTPS, avec le certificat de développement .NET. Un authentificateur virtuel, branché par le protocole WebAuthn du navigateur, se connecte avec des clés d'accès. Les objets de page se trouvent dans `Pages/`. |
| `web/` (vitest) | L'interface, par des tests unitaires : client d'API, routeur, envois, formulaires, politique de cache du service worker. |
| `tests/Tidhold.SecurityScan.Tests` | L'outil qui prépare une instance jetable et évalue les rapports d'OWASP ZAP, de Nuclei, de Schemathesis et de testssl.sh. Les analyses elles-mêmes se lancent avant une version, avec `scripts/Test-Security.ps1` ([tests de sécurité](operations/security-tests.fr.md), [ADR 0014](adr/0014-security-test-suite.md)). |
| `tests/Tidhold.Fuzz.Tests` | Les cibles de fuzzing de `fuzz/Tidhold.Fuzz`, dont les exemples de départ et les entrées fautives sont rejoués à chaque compilation. Le fuzzing lui-même se lance à la demande avec `scripts/Test-Fuzz.ps1`, qui utilise AFL++ dans un conteneur Linux ([fuzzing](operations/security-tests.fr.md#fuzzing-des-analyseurs), [ADR 0053](adr/0053-fuzzing-the-parsers-and-the-api.md)). |

Deux autres vérifications se lancent à part. `tests/Tidhold.Tests.E2E/DocumentationScreenshotTests.cs` produit les
captures d'écran de la documentation. Ces tests portent le trait `Category=Documentation`, et `verify.ps1` les laisse de
côté. `scripts/Test-Install.ps1` installe une version signée avec `get-tidhold.sh` dans un conteneur Debian jetable,
puis vérifie qu'elle démarre.

## 9. Sujets et décisions

| Sujet | ADR |
|-------|-----|
| Processus, interface et modules | [0001](adr/0001-aspnet-core-api-with-svelte-interface.md), [0002](adr/0002-modular-monolith.md), [0007](adr/0007-interface-routing-and-api-client.md), [0015](adr/0015-visual-design.md), [0035](adr/0035-installable-app.md) |
| Stockage et fichiers | [0003](adr/0003-storage-model.md), [0008](adr/0008-file-storage-and-access.md), [0013](adr/0013-moving-a-home-between-locations.md), [0019](adr/0019-trash.md), [0021](adr/0021-storage-quotas.md), [0028](adr/0028-file-versions.md), [0030](adr/0030-search-by-name.md) |
| Partages et liens | [0009](adr/0009-shares-between-users.md), [0066](adr/0066-shares-of-a-single-file.md), [0010](adr/0010-public-links.md), [0032](adr/0032-drop-links.md) |
| Comptes et sécurité | [0005](adr/0005-security-baseline.md), [0006](adr/0006-accounts-and-sign-in.md), [0016](adr/0016-data-protection-keys.md), [0020](adr/0020-account-deletion.md), [0022](adr/0022-secrets-at-rest.md) |
| Aperçus et médias | [0011](adr/0011-thumbnails-and-previews.md), [0018](adr/0018-thumbnails-in-a-separate-process.md), [0033](adr/0033-media-in-the-browser.md), [0058](adr/0058-documents-shown-inside-tidhold-on-phones.md) |
| WebDAV | [0027](adr/0027-webdav-with-app-passwords.md), [0029](adr/0029-webdav-shares-and-locks.md) |
| Discussion et activité | [0026](adr/0026-chat-module.md), [0034](adr/0034-activity-and-notifications.md) |
| Exploitation et réglages | [0023](adr/0023-diagnostics-and-notifications.md), [0024](adr/0024-settings-from-the-administration.md) |
| Langues | [0025](adr/0025-interface-languages.md), [0031](adr/0031-server-texts-in-the-accounts-language.md) |
| Versions et mises à jour | [0004](adr/0004-updates-and-rollback.md), [0012](adr/0012-release-control-tool.md), [0017](adr/0017-signed-releases.md) |
| Tests | [0014](adr/0014-security-test-suite.md) |

La [feuille de route](ROADMAP.md) (en anglais) présente les travaux à venir. Deux guides peuvent aussi vous servir :
[Ajouter ou corriger une langue](translating.fr.md) et
[Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md).
