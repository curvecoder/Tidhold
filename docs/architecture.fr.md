# Architecture

Ce document décrit la construction de Tidhold : ses composants, le chemin d'une requête, l'emplacement des données et
leur protection, les tâches d'arrière-plan, l'installation des versions et la stratégie de test. Les raisons de chaque
choix figurent dans les [enregistrements de décisions d'architecture](adr/README.md) (en anglais). Les réglages sont
décrits dans la [référence de configuration](configuration.fr.md), et l'utilisation de l'application dans le
[guide utilisateur](user-guide.fr.md).

## 1. Objectif et contraintes

Tidhold est un cloud de fichiers auto-hébergé pour une famille : fichiers, partages entre comptes, liens publics,
discussion et accès WebDAV. Il s'exécute dans un petit conteneur Linux, derrière un reverse proxy. Quelques contraintes
guident sa conception :

- **Un seul processus.** Un serveur ASP.NET Core (.NET 10) sert l'API, l'interface Svelte compilée, WebDAV et les pages
  des liens publics. Il n'y a ni PHP, ni Redis, ni cron, ni serveur de base de données séparé. Les tâches
  d'arrière-plan s'exécutent dans ce même processus.
- **Peu de mémoire.** Le service utilise le ramasse-miettes en mode station de travail (`DOTNET_gcServer=0`). Le nombre
  de traitements coûteux, comme les miniatures et les conversions de documents, est limité. Vous pouvez désactiver la
  discussion et WebDAV si vous ne vous en servez pas.
- **SQLite pour les métadonnées, le disque pour les fichiers.** Les fichiers restent des fichiers ordinaires rangés
  dans des dossiers. Vous pouvez les lire et les sauvegarder sans Tidhold.
- **La sécurité d'abord.** Le serveur est exposé à Internet derrière le proxy. Chaque limite est un réglage, avec une
  valeur par défaut sûre vérifiée au démarrage. Une instance refuse tout ce qu'elle n'attend pas. Voir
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
            features["Points d'accès par fonctionnalité<br/>Accounts, Administration, Groups, Files,<br/>Links, Previews, Chat, Dav, Calendars, Activity"]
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

L'interface est une application Svelte 5, dans `web/`. Vite la compile dans `src/Tidhold.Server/wwwroot`, et le
serveur la sert sous forme de fichiers statiques ([ADR 0001](adr/0001-aspnet-core-api-with-svelte-interface.md)). Son
routage repose sur le fragment de l'URL, et elle communique avec le serveur par un client d'API unique
([ADR 0007](adr/0007-interface-routing-and-api-client.md)). Son service worker ne met en cache que la coquille de
l'application, jamais de fichiers, de listes ni de réponses de l'API ([ADR 0035](adr/0035-installable-app.md)). Les
pages ouvertes par un lien public sont produites par le serveur lui-même, sans script.

Le serveur est un monolithe modulaire ([ADR 0002](adr/0002-modular-monolith.md)). Chaque dossier de
`src/Tidhold.Server` correspond à une fonctionnalité et regroupe ses points d'accès, ses services, ses classes de
réglages et ses méthodes d'enregistrement (`AddTidhold...` et `MapTidhold...`), que `Program.cs` appelle tour à tour.
La discussion, WebDAV et les agendas peuvent être désactivés. Un module désactivé n'expose aucune route, et l'interface
le masque.

| Dossier | Responsabilité |
|---------|----------------|
| `Access` | Réseaux autorisés pour l'administration et pour l'espace connecté, enregistrés dans la base, et demande de remise à zéro lue au démarrage. |
| `Accounts` | ASP.NET Core Identity, connexion par mot de passe, second facteur et clé d'accès, création du premier administrateur avec un code d'installation, liens d'invitation et de réinitialisation du mot de passe, sessions, contrôle anti-falsification. |
| `Activity` | Fil d'activité de chaque compte, avis d'expiration des liens, résumés par e-mail ou ntfy. |
| `Administration` | Gestion des utilisateurs, suppression de compte, règle d'accès à l'administration, document OpenAPI facultatif. |
| `Blocking` | Liste de blocage de réseaux, gardée en mémoire et modifiée depuis l'administration, bannissements automatiques après des blocages répétés, suppression des entrées expirées. |
| `Calendars` | Agendas et carnets d'adresses de chaque compte en CalDAV et CardDAV (`/dav-principal/`, `/dav-calendars/`, `/dav-contacts/`), et leur partage avec des comptes et des groupes ([ADR 0045](adr/0045-calendars-and-contacts.md)). |
| `Chat` | Conversations et messages, livraison en direct par événements envoyés par le serveur (server-sent events). |
| `Data` | Modèle Entity Framework Core sur SQLite, migrations, migration au démarrage, sauvegardes de la base, contrôle de santé de la base. |
| `Dav` | WebDAV sur le dossier personnel (`/dav/`) et sur les dossiers partagés (`/dav-shares/`), mots de passe d'application, verrous. |
| `Files` | Dossiers personnels, dossiers, envois, téléchargements, partages, corbeille, versions, quotas, recherche par nom, emplacements de stockage, déplacement d'un dossier personnel d'un emplacement à un autre. |
| `Groups` | Groupes de comptes, utilisés par les partages et la discussion. |
| `Health` | `/health/live` et `/health/ready`, et les contrôles sur lesquels ils reposent. |
| `Hosting` | Fichier de réglages de l'administrateur désigné par `TIDHOLD_SETTINGS`, liste des modules activés. |
| `Interface` | Distribution de l'interface compilée et de sa page de repli. |
| `Links` | Liens publics et liens de dépôt, avec les pages et les téléchargements accessibles aux visiteurs sous `/s/`. |
| `Localization` | Textes du serveur dans la langue du compte, lus dans les fichiers de langue de l'interface. |
| `Network` | En-têtes transmis par les proxys de confiance, limitation de débit par compte et par adresse. |
| `Operations` | Page de diagnostic, décompte des erreurs, alertes par ntfy ou e-mail, rapport d'une mise à jour échouée. |
| `Previews` | Miniatures, aperçus de documents, médias servis au navigateur, cache des aperçus. |
| `Security` | En-têtes de sécurité, HSTS, journal de sécurité, clés Data Protection, jetons aléatoires. |
| `Settings` | Réglages modifiés depuis l'administration et enregistrés dans la base. |
| `Storage` | Dossier de données, sa vérification au démarrage et son espace libre. |

`src/Tidhold.Ctl` contient `tidholdctl`, l'outil de gestion des versions décrit dans
[Mise à jour et retour arrière](#7-mise-à-jour-et-retour-arrière). `deploy/` contient les scripts d'installation,
l'unité systemd, les lanceurs, les scripts d'isolation, ainsi que le filtre et la prison fail2ban.

## 3. Chaîne de traitement des requêtes

`Program.cs` construit la chaîne ci-dessous. Le routage n'y figure pas : quand `UseRouting` n'est pas appelé,
ASP.NET Core le place en tête de chaîne. Chaque étape connaît donc déjà le point d'accès visé par la requête.

1. **En-têtes transmis** (`UseTidholdForwardedHeaders`). Cette étape vient en premier pour que toutes les suivantes
   voient l'adresse et le schéma du client transmis par un proxy de confiance. Les en-têtes `X-Original-*` envoyés par
   un client sont retirés. `X-Forwarded-For` et `X-Forwarded-Proto` ne sont pris en compte que s'ils viennent des
   proxys déclarés dans `Tidhold:ReverseProxy`, et jamais tant qu'aucun proxy n'est déclaré. Une adresse non déclarée
   qui les envoie est signalée une fois dans le journal.
2. **Gestionnaire d'exceptions.** Il transforme une exception non gérée en réponse d'erreur. Un corps de requête mal
   formé garde son code 400 au lieu de devenir une erreur 500.
3. **Liste de blocage** (`UseTidholdBlockList`). Un réseau bloqué reçoit une erreur 403 sans autre traitement, et
   l'événement est inscrit au journal de sécurité. Cette étape se trouve à l'intérieur du gestionnaire d'exceptions :
   si la base tombe en panne pendant la lecture de la liste, le client reçoit la même réponse que pour toute autre
   erreur.
4. **En-têtes de sécurité** (`UseSecurityHeaders`). Ajoute les en-têtes configurés à chaque réponse, et
   `Cache-Control: no-store` aux réponses de l'API qui ne précisent pas leur propre mise en cache.
5. **HSTS**, sauf dans l'environnement de développement.
6. **Authentification.** Lit le cookie de session d'ASP.NET Core Identity.
7. **Connexion WebDAV** (`UseTidholdDavSignIn`), quand WebDAV est activé. Une requête sous `/dav/`, ou sous les racines
   des agendas et des contacts, n'est authentifiée que par son mot de passe d'application. Un cookie de session envoyé
   avec elle est ignoré, si bien qu'une session du navigateur ne donne jamais accès à WebDAV, aux agendas ni aux
   contacts.
8. **Limitation de débit.** Elle vient après l'authentification, pour qu'une requête connectée soit comptée pour son
   compte et les autres pour leur adresse.
9. **Fichiers de l'interface** (`UseTidholdInterfaceFiles`). L'interface compilée est publique et servie avant
   l'autorisation. Les fichiers sous `/assets`, dont le nom contient une empreinte de leur contenu, sont mis en cache
   longtemps. Les autres sont revérifiés à chaque visite, si bien qu'une mise à jour parvient immédiatement au
   navigateur.
10. **Contrôle anti-falsification** (`UseAntiforgeryHeaderCheck`). Une requête d'API qui modifie des données doit
    porter le jeton anti-falsification dans l'en-tête `X-XSRF-TOKEN`. ASP.NET Core ne le vérifie de lui-même que pour
    les formulaires, or l'interface envoie du JSON.
11. **Autorisation.** Par défaut, chaque point d'accès exige un utilisateur connecté, sauf indication contraire.
12. **Cache de sortie.** Seul le contrôle de disponibilité l'utilise.
13. **Points d'accès**, déclarés fonctionnalité par fonctionnalité : santé, comptes, administration, groupes,
    fichiers, liens publics, aperçus, discussion, WebDAV, activité. Une route `/api/` inconnue renvoie une erreur 404
    au format `problem+json`. Tout autre chemin inconnu affiche le fichier `index.html` de l'interface.

## 4. Modèle de stockage

SQLite contient les métadonnées : comptes, partages, liens, entrées de la corbeille, versions, réglages, messages et
activité ([ADR 0003](adr/0003-storage-model.md)). La base fonctionne en mode journal d'écriture anticipée (WAL). Les
fichiers sont des fichiers ordinaires sur le disque, rangés dans des emplacements de stockage. Le premier emplacement,
nommé `Default`, est le dossier `files` du dossier de données. Un administrateur peut ajouter d'autres emplacements,
par exemple sur un autre disque, et y déplacer le dossier personnel d'un utilisateur
([ADR 0013](adr/0013-moving-a-home-between-locations.md)). Tout chemin envoyé par un utilisateur passe par une classe
unique, `FileAccessPolicy`. Elle traduit un utilisateur, un espace et un chemin relatif en chemin sur le disque
([ADR 0008](adr/0008-file-storage-and-access.md)).

Voici l'organisation du dossier de données (`Tidhold:Storage:DataDirectory`, soit `/var/lib/tidhold` dans les réglages
fournis), avec les réglages par défaut :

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

Tous les emplacements de stockage ont la même organisation sous leur racine. La corbeille et les versions précédentes
d'un fichier restent dans l'emplacement du dossier personnel d'où elles viennent. Une suppression se résume donc à un
renommage sur le même disque ([ADR 0019](adr/0019-trash.md), [ADR 0028](adr/0028-file-versions.md)). Un envoi est
d'abord écrit dans `.uploads`, puis déplacé à sa destination une fois reçu en entier. Un transfert interrompu ne laisse
donc jamais de fichier à moitié écrit dans un dossier personnel. Le dossier personnel et la corbeille d'un compte
supprimé sont mis de côté sous `deleted/` jusqu'à ce qu'un administrateur les retire
([ADR 0020](adr/0020-account-deletion.md)). Le quota d'un compte inclut son dossier personnel et sa corbeille
([ADR 0021](adr/0021-storage-quotas.md)).

Sous Linux, le dossier où un disque est monté existe toujours, mais vide, quand le disque est absent. Le fichier
`.tidhold-location-<id>` permet de faire la différence. S'il manque, l'emplacement est considéré comme indisponible :
Tidhold n'y lit et n'y écrit rien ([ADR 0059](adr/0059-tidhold-sync-client.md)).

Hors du dossier de données :

| Chemin | Contenu |
|--------|---------|
| `/etc/tidhold/tidhold.json` | Réglages de l'administrateur, désignés par `TIDHOLD_SETTINGS`. Ils l'emportent sur `appsettings.json`, et les variables d'environnement l'emportent sur eux. |
| `/etc/tidhold/tidholdctl.json` | Réglages de `tidholdctl`. |
| `/etc/tidhold/release-signing.pub` | Clé publique qui doit avoir signé chaque version installée. |
| `/opt/tidhold/` | Les versions installées côte à côte, les lanceurs et `tidholdctl` (voir [Mise à jour et retour arrière](#7-mise-à-jour-et-retour-arrière)). |

Les réglages modifiés dans l'administration sont enregistrés dans la base et appliqués par-dessus les fichiers. Ceux
qui ouvriraient l'accès au serveur, déplaceraient ses données ou affaibliraient ses protections ne se règlent que dans
le fichier de réglages ([ADR 0024](adr/0024-settings-from-the-administration.md)).

## 5. Modèle de sécurité

Le socle de sécurité est décrit dans l'[ADR 0005](adr/0005-security-baseline.md). Ce qui revient à l'administrateur
(conteneur, proxy, pare-feu, sauvegardes) est décrit dans [Durcir un serveur Tidhold](operations/hardening.fr.md). Pour
signaler une vulnérabilité, suivez la [politique de sécurité](../SECURITY.fr.md).

### Comptes et connexion

Les comptes reposent sur ASP.NET Core Identity ([ADR 0006](adr/0006-accounts-and-sign-in.md)). Les mots de passe ont
une longueur minimale, sans règle de composition. Le premier administrateur ne peut être créé qu'avec un code
d'installation à usage unique. Tant qu'aucun compte n'existe, ce code est écrit dans le dossier de données et dans le
journal : personne d'autre ne peut donc prendre possession d'une instance neuve. Les autres comptes sont créés par un
administrateur, et leur titulaire choisit son mot de passe à partir d'un lien d'invitation.

Le cookie de session et les autres cookies sont `Secure`, `HttpOnly` et `SameSite=Strict`. Par défaut, leur nom porte
le préfixe `__Host-`. Une session dure `Tidhold:Accounts:SessionLifetime`. À intervalle fixe, le serveur la revérifie
auprès de son compte. Un changement de mot de passe, l'action « Se déconnecter partout » ou la désactivation du compte
met donc fin aux autres sessions.

Le second facteur peut être une application d'authentification (TOTP), avec des codes de secours, ou une clé d'accès.
Une connexion par clé d'accès vaut pour les deux facteurs.

### Protection contre les essais de mots de passe

- Un compte est verrouillé après `Tidhold:SignInProtection:AccountMaxFailures` échecs. Une adresse l'est après
  `AddressMaxFailures` échecs, quels que soient les comptes essayés. La durée du verrouillage double à chaque
  verrouillage consécutif, jusqu'à un maximum.
- Les vérifications de mot de passe s'exécutent une à la fois pour chaque adresse et pour chaque compte. Une rafale
  d'essais en parallèle ne peut donc pas contourner les compteurs.
- Quand le compte n'existe pas ou qu'il est verrouillé, le serveur prend quand même le temps d'une vérification de mot
  de passe. Le temps de réponse ne révèle donc pas quels noms d'utilisateur existent.
- La limitation de débit admet `Tidhold:RateLimiting:PermitLimit` requêtes par période : par compte pour un utilisateur
  connecté, sinon par adresse. Par défaut, les clients IPv6 sont comptés par réseau `/64`. Une requête refusée reçoit
  une erreur 429 avec `Retry-After`.
- La liste de blocage refuse des réseaux entiers avant tout autre traitement. Une adresse verrouillée à plusieurs
  reprises y est ajoutée pour un temps ([ADR 0039](adr/0039-allowed-networks-and-automatic-bans.md)).
- Si la liste de l'espace connecté n'est pas vide, toute requête venue d'un autre réseau reçoit une erreur 403, sauf
  pour les pages des liens et les contrôles de santé.

### Journal de sécurité et fail2ban

Les événements suivants sont inscrits dans `logs/security.log`, dans un format stable :

- les connexions échouées ;
- les seconds facteurs et les clés d'accès refusés ;
- les codes d'installation et les jetons de lien rejetés ;
- les mauvais mots de passe de lien et les mauvais mots de passe d'application ;
- les adresses bloquées et les refus de la limitation de débit.

Une seule tâche d'arrière-plan écrit dans ce fichier, si bien qu'une requête n'attend jamais le disque. `deploy/fail2ban`
contient un filtre et une prison pour ce journal ([fail2ban](operations/fail2ban.fr.md)). Un lien public inconnu est
inscrit au journal mais n'est pas pris en compte par le filtre : n'importe quelle page web peut amener un navigateur à
demander un lien mort.

### Administration

L'administration ne répond qu'aux conditions suivantes :

- la requête vient d'un réseau de `Tidhold:Administration:AllowedNetworks`, ou de n'importe quel réseau tant que la liste
  est vide ;
- le compte a le rôle d'administrateur, relu dans la base à chaque requête ;
- la session a été ouverte avec un second facteur ou une clé d'accès.

Un administrateur sans second facteur ne peut donc pas y accéder.

### WebDAV et mots de passe d'application

WebDAV n'accepte que l'authentification HTTP Basic avec un mot de passe d'application
([ADR 0027](adr/0027-webdav-with-app-passwords.md)). Un mot de passe d'application est formé de 160 bits aléatoires. Il
n'est affiché qu'une fois, il est enregistré sous forme d'empreinte SHA-256 et ne donne accès qu'aux fichiers. Chacun
peut être révoqué séparément. Un mauvais mot de passe d'application compte contre l'adresse, comme une connexion
échouée.

Un mot de passe d'application créé pour les agendas et contacts n'ouvre qu'eux, jamais un fichier
([ADR 0045](adr/0045-calendars-and-contacts.md)). Un mot de passe limité à un dossier n'ouvre aucun agenda. Les
requêtes CalDAV et CardDAV sont lues avec les DTD interdites et sans résolveur, dans des limites de taille par requête
et par objet enregistré. Un corps qui imbrique plus de 32 éléments est refusé avant d'être chargé. Les événements et les
fiches comptent dans le quota de stockage du propriétaire de l'agenda, et les rapports lisent les objets par lots.

Chaque agenda ou carnet d'adresses n'est ouvert que par son propriétaire ou par un partage accordé à l'appelant ou à l'un
de ses groupes. Tout le reste répond 404 : un compte ne peut donc pas savoir qu'un agenda d'un autre compte existe.

Un client de synchronisation se connecte de la même façon et reste dans le dossier de son mot de passe d'application
([ADR 0059](adr/0059-tidhold-sync-client.md)). Le serveur ne déclare un élément absent que si le disque le confirme. Ce
qu'il ne peut pas lire ou ouvrir est marqué `unavailable`. La réponse de `/dav-sync/tree` se termine par une ligne qui
indique que la liste est complète. Cette ligne manque si le disque a disparu ou si le dossier personnel a été déplacé
entre-temps. Une liste coupée ne peut donc pas passer pour des fichiers supprimés.

### Liens publics et liens de dépôt

Un lien public porte un jeton de 256 bits aléatoires. Seule son empreinte SHA-256 est enregistrée, et le jeton n'est
affiché qu'une fois. Chaque lien a une date d'expiration. Il peut aussi avoir un mot de passe, haché avec le
hacheur de mots de passe d'Identity, et une limite de téléchargements ([ADR 0010](adr/0010-public-links.md)). Après
plusieurs mauvais mots de passe, le lien est verrouillé un moment, quelles que soient les adresses d'où viennent les
essais.

Un lien de dépôt permet à des visiteurs d'envoyer des fichiers dans un dossier, jusqu'à une taille totale
([ADR 0032](adr/0032-drop-links.md)). Les pages destinées aux visiteurs ne contiennent aucun script. Un fichier
téléchargé est toujours envoyé en pièce jointe, avec un type opaque : un fichier HTML ou SVG enregistré dans Tidhold ne
s'exécute donc jamais dans l'origine de l'application.

### En-têtes HTTP

Chaque réponse porte les en-têtes de `Tidhold:SecurityHeaders`. Voici les valeurs par défaut :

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

C'est le serveur qui envoie HSTS : le proxy ne doit pas l'ajouter une seconde fois. L'interface ne charge aucun script
ni aucune feuille de style externe, ce que vérifie un test d'architecture.

### Processus auxiliaires isolés

Une image ou un document piégé ne doit jamais atteindre la mémoire du serveur
([ADR 0018](adr/0018-thumbnails-in-a-separate-process.md)).

- **Miniatures.** Le serveur lance son propre programme avec `--make-thumbnail` et un dossier de travail qui contient
  la copie d'une image. Ce processus décode l'image avec libvips, écrit une miniature WebP et se termine. Son
  environnement est vidé, à part quelques variables comme `PATH` et `LANG`. Quand bubblewrap peut créer un bac à sable
  sur la machine, `get-tidhold.sh` installe `/usr/local/bin/tidhold-thumbnail` et fait pointer
  `Tidhold:Thumbnails:SandboxCommand` vers ce programme. Le processus s'exécute alors sans réseau, sans voir les autres
  processus, avec le système et le programme du serveur en lecture seule. Parmi les données, il ne voit que son dossier
  de travail.
- **Documents bureautiques.** `Tidhold:Previews:LibreOfficePath` pointe vers `tidhold-soffice`, qui lance LibreOffice
  dans bubblewrap de la même façon, avec son propre profil et la copie d'un document
  ([ADR 0011](adr/0011-thumbnails-and-previews.md), [aperçus](operations/previews.fr.md)).
- Après chaque exécution, le script d'isolation supprime les liens, les tubes et les autres fichiers spéciaux laissés
  dans le dossier de travail. Le serveur n'y lit donc que des fichiers ordinaires. Des réglages limitent la taille de
  chaque résultat, la durée de chaque exécution et le nombre d'exécutions simultanées.

L'unité systemd ajoute ses propres limites : un compte `tidhold` dédié et sans privilège, un système en lecture seule à
l'exception du dossier de données, une liste restreinte d'appels système, et aucune connexion sortante hors des réseaux
locaux.

### Clés et secrets au repos

Les clés Data Protection protègent les cookies de session et les jetons anti-falsification. Elles sont conservées dans
`keys/` sous un nom d'application fixe, pour que chaque version puisse lire ce que la précédente a protégé
([ADR 0016](adr/0016-data-protection-keys.md)). Le dossier est réservé au compte du service, et le serveur refuse de
démarrer s'il ne peut pas y écrire. Sous Linux, les clés elles-mêmes ne sont pas chiffrées, d'où l'importance des droits
du dossier.

Avec ces clés, le serveur chiffre les secrets de second facteur conservés par Identity et les réglages secrets
enregistrés dans la base. Une copie de la base seule ne livre donc ni les uns ni les autres. Le chiffrement des
fichiers est laissé à celui du disque ([ADR 0022](adr/0022-secrets-at-rest.md)).

### Versions signées

Chaque version publie un fichier `SHA256SUMS.txt` et sa signature ECDSA, `SHA256SUMS.txt.sig`. `tidholdctl` vérifie la
signature avec la clé installée une fois pour toutes dans `/etc/tidhold/release-signing.pub`, jamais avec une clé
fournie dans la nouvelle archive. Il vérifie ensuite l'archive avec les sommes de contrôle
([ADR 0017](adr/0017-signed-releases.md)). `get-tidhold.sh` contient la même clé publique et s'en sert pour vérifier le
téléchargement avant de lancer quoi que ce soit.

## 6. Services d'arrière-plan

Les services hébergés démarrent dans l'ordre de leur enregistrement, avant que le serveur réponde à sa première
requête. Leurs réglages sont décrits dans la [référence de configuration](configuration.fr.md).

| Service | Dossier | Quand | Ce qu'il fait |
|---------|---------|-------|---------------|
| `DataDirectoryStartupCheck` | `Storage` | Au démarrage | Crée le dossier de données au premier lancement et empêche le démarrage si le serveur ne peut pas y écrire. |
| `KeyFolderStartupCheck` | `Security` | Au démarrage | Empêche le démarrage si le serveur ne peut pas écrire dans le dossier des clés. |
| `DatabaseMigrator` | `Data` | Au démarrage | Copie la base dans `backups/` quand la version modifie un schéma existant, puis migre la base. Conserve `Tidhold:Database:BackupsToKeep` copies. |
| `StorageLocationMarkerStartup` | `Files` | Au démarrage | Marque les disques des emplacements créés par une version antérieure, et signale dans le journal un emplacement dont le disque n'est pas celui que Tidhold connaît. |
| `UploadLeftoverStartup` | `Files` | Au démarrage | Supprime les fichiers partiels des envois interrompus par un arrêt ou un plantage. |
| `TrashPurgeWorker` | `Files` | Au démarrage, puis à chaque intervalle `Tidhold:Trash:PurgeInterval` | Nettoie ce qu'un arrêt a laissé à mi-chemin dans la corbeille, puis supprime les entrées de la corbeille, les versions précédentes, les lignes du journal des changements et les envois inachevés dont la durée de conservation est écoulée. |
| `HomeMoveWorker` | `Files` | Au démarrage, puis à la demande | Reprend un déplacement interrompu, puis exécute un par un les déplacements de dossiers personnels en attente. |
| `PreviewCacheTrimmer` | `Previews` | Au démarrage, puis à chaque intervalle `Tidhold:Thumbnails:CacheTrimInterval` | Supprime les dossiers de travail restants, puis ramène les caches de miniatures et de documents à leur taille maximale, en commençant par les éléments utilisés le moins récemment. |
| `SecretsAtRestUpgrade` | `Accounts` | Au démarrage | Chiffre les secrets de second facteur qu'une version antérieure a enregistrés en clair. |
| `SetupCodeIssuer` | `Accounts` | Au démarrage | Crée le code d'installation tant qu'aucun compte n'existe, ou supprime celui qui reste d'avant la création du premier compte. |
| `SecurityLogWriter` | `Security` | En continu | Écrit les événements de sécurité en attente dans le journal de sécurité. |
| `UserRequestLimitsLoader` | `Network` | Au démarrage | Charge les limites de requêtes propres à certains comptes. |
| `OperationsMonitor` | `Operations` | Au démarrage, puis à chaque intervalle `Tidhold:Notifications:CheckInterval` | Envoie une alerte en cas de mise à jour annulée, puis lance les contrôles de santé et le décompte des erreurs, et alerte par ntfy ou e-mail ([notifications](operations/notifications.fr.md)). |
| `StoredSettingsNotice` | `Settings` | Au démarrage | Indique dans le journal que les valeurs modifiées dans l'administration sont ignorées, quand le fichier de réglages le demande. |
| `ActivityWorker` | `Activity` | À chaque intervalle `Tidhold:Activity:ScanInterval` et `Tidhold:Activity:DeliveryInterval` | Prévient les propriétaires des liens qui vont expirer, supprime les entrées dont la durée de conservation est écoulée et envoie les résumés. |

Quand un cycle échoue parce que la base est occupée ou qu'un dossier est illisible, l'erreur est inscrite au journal
et le cycle est retenté à l'intervalle suivant. Il n'arrête jamais le serveur.

## 7. Mise à jour et retour arrière

Les versions sont installées côte à côte, et un fichier désigne la version active
([ADR 0004](adr/0004-updates-and-rollback.md), [ADR 0012](adr/0012-release-control-tool.md)) :

```text
/opt/tidhold/
├── releases/<version>/      server/, ctl/tidholdctl, deploy/, release.json
├── current-release          numéro de la version active
├── previous-release         numéro de la version d'avant
└── bin/                     tidhold-start (lancé par systemd) et tidholdctl
```

`tidhold-start` lit `current-release` et lance le serveur de cette version. Changer de version revient donc à réécrire
un fichier et à redémarrer le service. Chaque fichier qui désigne une version est remplacé par un renommage, si bien
qu'un lecteur ne voit jamais un numéro à moitié écrit. Un fichier verrou empêche deux opérations de `tidholdctl` de
s'exécuter en même temps.

`tidholdctl update <archive>` procède ainsi :

1. Il copie l'archive et ses deux fichiers de signature dans un dossier privé, et ne travaille que sur cette copie.
2. Il vérifie la signature, puis la somme de contrôle, puis extrait la version. Il refuse la version en cours et la
   précédente, ainsi qu'une version plus ancienne, sauf avec `--allow-downgrade`.
3. Il inscrit la nouvelle version dans `current-release` et l'ancienne dans `previous-release`, puis redémarre le
   service. Au démarrage, le nouveau serveur sauvegarde la base avant de la migrer.
4. Il attend la réponse de `/health/ready`, puis vérifie que l'interface répond, que l'API refuse un appel sans
   connexion et qu'un lien public inconnu renvoie une erreur 404.

Si un contrôle échoue, l'outil revient à l'ancienne version, la redémarre et dépose `update-failure.json` dans le
dossier de données. Le serveur envoie alors une alerte à son prochain démarrage. Les migrations ajoutent des éléments au
schéma dans une version et ne retirent les anciens qu'à la version suivante : la version précédente fonctionne donc sur
la base migrée.

- `tidholdctl rollback` revient à la version précédente.
- `rollback --restore-database` arrête en plus le service, met de côté la base actuelle et remet en place la sauvegarde
  faite avant la migration.
- `status` affiche les versions et indique si le serveur répond.
- `prune` supprime les anciennes versions au-delà de `Tidhold:Releases:ReleasesToKeep`.

`src/Tidhold.Sync` contient le moteur de Tidhold Sync, le client de synchronisation. `src/Tidhold.Sync.Cli` le fait tourner
sans fenêtre et `src/Tidhold.Sync.Desktop` dans une application Avalonia. Le client ne parle au serveur que par WebDAV et par
les routes `/dav-sync/` : le contenu d'un dossier, le journal des changements, les envois en plusieurs parties, le signal
d'un changement et l'identité du dossier qu'ouvre le mot de passe. Ses règles sont dans l'[ADR 0059](adr/0059-tidhold-sync-client.md),
ses paquets et ses mises à jour dans l'[ADR 0060](adr/0060-packages-and-updates-of-tidhold-sync.md).

`deploy/install.sh` crée le compte `tidhold` et les dossiers, installe le service et la clé des versions, puis laisse
`tidholdctl` installer la première version. `deploy/get-tidhold.sh` télécharge, vérifie, puis installe ou met à jour
Tidhold en une seule commande. Les deux scripts sont décrits dans
[Installer, mettre à jour et revenir en arrière](operations/installation.fr.md).

À partir de la version 1.0, une mise à jour garde quatre choses compatibles tout au long de la version 1
([ADR 0054](adr/0054-what-1-0-keeps-compatible.md)). Pour chacune, un test fait échouer la compilation :

- l'API sous `/api/v1`, comparée à sa copie publiée `docs/api/openapi-v1.json` ;
- les migrations de la base, listées avec leur empreinte dans `compatibility/migrations.txt` : une migration enregistrée
  ne change plus ;
- les noms des réglages, listés dans `compatibility/settings.txt`, pour que le fichier de réglages d'un serveur installé
  continue de fonctionner ;
- le format des sauvegardes, dont le `manifest.json` porte un numéro de format.

## 8. Stratégie de test

Toute modification doit passer par `./verify.ps1`. Ses étapes :

1. Restaurer les outils .NET et les paquets de l'interface.
2. Vérifier la mise en forme (`dotnet format`), les types de l'interface (`svelte-check` et `tsc`) et `npm audit`.
3. Lancer l'analyse SonarScanner.
4. Compiler l'interface, puis la solution en Release avec les avertissements traités comme des erreurs, et rechercher
   les paquets vulnérables.
5. Vérifier que le certificat de développement .NET est approuvé, puis lancer les tests de l'interface et tous les
   projets de test .NET avec mesure de la couverture.
6. Envoyer les résultats à SonarQube et attendre la Quality Gate, qui doit réussir.

| Suite | Ce qu'elle couvre |
|-------|-------------------|
| `tests/Tidhold.Server.Tests` | Tests unitaires et tests d'intégration du serveur avec `WebApplicationFactory`, sur un dossier de données jetable : autorisation des routes, protection de la connexion, fichiers, partages, liens, WebDAV, aperçus avec un faux bac à sable et un faux LibreOffice, réglages, santé. |
| `tests/Tidhold.Ctl.Tests` | `tidholdctl` : ligne de commande, réglages, vérification de la signature et des sommes de contrôle, mise à jour et retour arrière avec de faux gestionnaires de service et de faux serveurs, ainsi que l'outil d'empaquetage qui construit et signe les archives des versions. |
| `tests/Tidhold.Architecture.Tests` | Règles NetArchTest (pas de noms ni d'espaces de noms fourre-tout, pas de noms qui vantent leur propre qualité) et analyses des sources : pas de masquage d'avertissement, pas de `catch` vide, pas d'accès direct à la console ni à l'horloge, pas de script externe dans l'interface, nommage des tests. `ConfigurationRulesTests` vérifie que chaque réglage figure dans `appsettings.json` et dans la référence de configuration, dans les deux langues. `ProseRulesTests` vérifie qu'aucun texte ne relie deux phrases par un point-virgule. `ServiceUnitTests` vérifie que l'unité systemd contient ce dont les bacs à sable ont besoin. |
| `tests/Tidhold.Tests.E2E` | Playwright avec Chromium, face à un serveur lancé sur l'adresse de bouclage en HTTPS avec le certificat de développement .NET. Un authentificateur virtuel, branché par le protocole WebAuthn du navigateur, se connecte avec des clés d'accès. Les objets de page se trouvent dans `Pages/`. |
| `web/` (vitest) | Tests unitaires de l'interface : client d'API, routeur, envois, formulaires, politique de cache du service worker. |
| `tests/Tidhold.SecurityScan.Tests` | L'outil qui prépare une instance jetable et évalue les rapports d'OWASP ZAP, de Nuclei, de Schemathesis et de testssl.sh. Les analyses elles-mêmes sont lancées avant une version avec `scripts/Test-Security.ps1` ([tests de sécurité](operations/security-tests.fr.md), [ADR 0014](adr/0014-security-test-suite.md)). |
| `tests/Tidhold.Fuzz.Tests` | Rejoue à chaque compilation les exemples de départ et les entrées fautives des cibles de fuzzing de `fuzz/Tidhold.Fuzz`. Le fuzzing lui-même est lancé à la demande avec `scripts/Test-Fuzz.ps1`, AFL++ dans un conteneur Linux ([fuzzing](operations/security-tests.fr.md#fuzzing-des-analyseurs), [ADR 0053](adr/0053-fuzzing-the-parsers-and-the-api.md)). |

Les captures d'écran de la documentation sont produites par `tests/Tidhold.Tests.E2E/DocumentationScreenshotTests.cs`.
Ces tests portent le trait `Category=Documentation` et ne font pas partie de `verify.ps1`. `scripts/Test-Install.ps1`
installe une version signée avec `get-tidhold.sh` dans un conteneur Debian jetable et vérifie qu'elle démarre.

## 9. Sujets et décisions

| Sujet | ADR |
|-------|-----|
| Processus, interface et modules | [0001](adr/0001-aspnet-core-api-with-svelte-interface.md), [0002](adr/0002-modular-monolith.md), [0007](adr/0007-interface-routing-and-api-client.md), [0015](adr/0015-visual-design.md), [0035](adr/0035-installable-app.md) |
| Stockage et fichiers | [0003](adr/0003-storage-model.md), [0008](adr/0008-file-storage-and-access.md), [0013](adr/0013-moving-a-home-between-locations.md), [0019](adr/0019-trash.md), [0021](adr/0021-storage-quotas.md), [0028](adr/0028-file-versions.md), [0030](adr/0030-search-by-name.md) |
| Partages et liens | [0009](adr/0009-shares-between-users.md), [0010](adr/0010-public-links.md), [0032](adr/0032-drop-links.md) |
| Comptes et sécurité | [0005](adr/0005-security-baseline.md), [0006](adr/0006-accounts-and-sign-in.md), [0016](adr/0016-data-protection-keys.md), [0020](adr/0020-account-deletion.md), [0022](adr/0022-secrets-at-rest.md) |
| Aperçus et médias | [0011](adr/0011-thumbnails-and-previews.md), [0018](adr/0018-thumbnails-in-a-separate-process.md), [0033](adr/0033-media-in-the-browser.md), [0058](adr/0058-documents-shown-inside-tidhold-on-phones.md) |
| WebDAV | [0027](adr/0027-webdav-with-app-passwords.md), [0029](adr/0029-webdav-shares-and-locks.md) |
| Discussion et activité | [0026](adr/0026-chat-module.md), [0034](adr/0034-activity-and-notifications.md) |
| Exploitation et réglages | [0023](adr/0023-diagnostics-and-notifications.md), [0024](adr/0024-settings-from-the-administration.md) |
| Langues | [0025](adr/0025-interface-languages.md), [0031](adr/0031-server-texts-in-the-accounts-language.md) |
| Versions et mises à jour | [0004](adr/0004-updates-and-rollback.md), [0012](adr/0012-release-control-tool.md), [0017](adr/0017-signed-releases.md) |
| Tests | [0014](adr/0014-security-test-suite.md) |

Les travaux à venir sont décrits dans la [feuille de route](ROADMAP.md) (en anglais). Pour ajouter une
langue, consultez [Ajouter ou corriger une langue](translating.fr.md). Pour sauvegarder les photos d'un téléphone,
consultez [Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md).
