# Référence de la configuration

Toute valeur qu'un administrateur peut avoir à changer est un réglage. Tidhold lit ses réglages aux endroits suivants.
En cas de conflit, chaque source l'emporte sur celles qui la précèdent dans la liste.

1. `appsettings.json`, à côté de l'exécutable. Ce fichier liste tous les réglages avec leur valeur par défaut.
2. `appsettings.<Environnement>.json`, s'il existe.
3. Le fichier désigné par la variable d'environnement `TIDHOLD_SETTINGS`. Il se trouve hors des dossiers de version,
   si bien que les mises à jour le conservent. Avec le service fourni, il s'agit de `/etc/tidhold/tidhold.json`. Si la
   variable désigne un fichier absent, le serveur ne démarre pas.
4. Les variables d'environnement, où `__` remplace `:`, par exemple `Tidhold__Storage__DataDirectory=/var/lib/tidhold`.
5. Les arguments de la ligne de commande, par exemple `--Tidhold:Storage:DataDirectory=/var/lib/tidhold`.

Tidhold vérifie les réglages au démarrage. Si une valeur manque ou n'est pas valide, il refuse de démarrer et son
message nomme le réglage en cause.

Les durées s'écrivent au format `[j.]hh:mm:ss`. Par exemple, `00:01:00` correspond à une minute et `365.00:00:00` à
365 jours.

## Stockage

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Storage:DataDirectory` | aucun, obligatoire | Dossier où Tidhold range ses données. S'il n'existe pas, il est créé au démarrage. Si Tidhold ne peut pas y écrire, il ne démarre pas. |
| `Tidhold:Storage:MinimumFreeSpaceMegabytes` | `1024` | Espace libre minimal sur le disque du dossier de données. En dessous, `/health/ready` indique `Degraded`. `0` désactive l'alerte. |

## Base de données

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Database:FileName` | `tidhold.db` | Nom du fichier de la base SQLite, dans le dossier de données. Un nom seul, sans dossier. Si le fichier disparaît alors que le serveur est en marche, `/health/ready` répond `Unhealthy` et le serveur ne crée pas de base vide à sa place. |
| `Tidhold:Database:BackupDirectory` | `backups` dans le dossier de données | Dossier où la base est copiée avant qu'une mise à jour modifie son schéma. Placez-le sur un autre disque, pour que les copies survivent à la perte du disque de données. |
| `Tidhold:Database:BackupsToKeep` | `10` | Nombre de copies conservées. Après chaque nouvelle copie, les plus anciennes sont supprimées. Au moins `1`, car la copie permet de revenir en arrière. |

## Comptes

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Accounts:PasswordMinimumLength` | `12` | Longueur minimale d'un mot de passe. Tidhold n'impose ni chiffres ni symboles : la longueur protège mieux. Au moins `8`. |
| `Tidhold:Accounts:PasswordMaximumLength` | `1024` | Longueur maximale d'un mot de passe. Elle limite le temps de calcul qu'une requête malveillante peut imposer au serveur. Au moins égale à `PasswordMinimumLength`. |
| `Tidhold:Accounts:UserNameMaximumLength` | `64` | Longueur maximale d'un nom d'utilisateur, de `1` à `256`. |
| `Tidhold:Accounts:DisplayNameMaximumLength` | `100` | Longueur maximale d'un nom affiché. |
| `Tidhold:Accounts:RequestBodyLimit` | `16384` | Taille maximale, en octets, du corps des requêtes de connexion, d'installation et de compte. Au-delà, le serveur répond `413`. Au moins `1024`. |
| `Tidhold:Accounts:SessionLifetime` | `14.00:00:00` | Une session prend fin après ce délai sans aucune requête. Chaque requête la prolonge. |
| `Tidhold:Accounts:SessionValidationInterval` | `00:01:00` | Intervalle entre deux vérifications d'une session auprès de son compte. Ainsi, un changement de mot de passe ou l'action « Se déconnecter partout » ferme les autres sessions dans ce délai. `00:00:00` vérifie à chaque requête. Au plus cinq minutes, pour qu'une session d'administrateur volée ne puisse pas allonger ce délai afin de survivre à « Se déconnecter partout ». Quelle que soit cette valeur, une session ouverte avant le verrouillage du serveur ou avant la récupération de son compte est vérifiée dès sa requête suivante (ADR 0040). |
| `Tidhold:Accounts:CookieNamePrefix` | `__Host-tidhold` | Début du nom des cookies. Deux instances sur le même nom d'hôte, avec des ports différents, doivent avoir des préfixes différents. Lettres, chiffres, `-` et `_` uniquement. Gardez `__Host-` pour que les navigateurs imposent des cookies sécurisés. |
| `Tidhold:Accounts:AuthenticatorIssuer` | `Tidhold` | Nom affiché à côté du compte dans l'application d'authentification. |
| `Tidhold:Accounts:RecoveryCodeCount` | `10` | Nombre de codes de secours à usage unique remis quand l'utilisateur active l'application d'authentification ou renouvelle ses codes. |
| `Tidhold:Accounts:SecondFactorTimeout` | `00:05:00` | Délai accordé pour saisir le code après le mot de passe. Passé ce délai, il faut ressaisir le mot de passe. |
| `Tidhold:Accounts:InvitationLifetime` | `7.00:00:00` | Durée de validité du lien d'invitation, avec lequel un nouvel utilisateur choisit son premier mot de passe. |
| `Tidhold:Accounts:ResetLinkLifetime` | `1.00:00:00` | Durée de validité d'un lien de réinitialisation du mot de passe. Un nouveau lien annule le précédent. |
| `Tidhold:Accounts:SetupCodeFile` | `setup-code` dans le dossier de données | Tant qu'aucun compte n'existe, le serveur écrit dans ce fichier, et dans son journal, le code à saisir pour créer le premier administrateur. Le fichier est supprimé dès que cet administrateur existe. |

## Administration

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Administration:AllowedNetworks` | vide | Réseaux au format CIDR, par exemple `192.168.1.0/24`, depuis lesquels l'administration répond. Si cette liste est renseignée, elle l'emporte sur celle de l'onglet **Réseaux autorisés**, qui passe alors en lecture seule. Si elle est vide, c'est l'onglet qui décide, et un onglet vide laisse passer tous les réseaux. L'adresse vérifiée est celle du client, après les proxys de confiance (voir [Reverse proxy](#reverse-proxy)). Quel que soit ce réglage, l'administration exige aussi un administrateur connecté avec ses deux facteurs d'authentification. |
| `Tidhold:ApiDocument:Enabled` | `false` | Publie le document OpenAPI du serveur à l'adresse `/api/admin/openapi.json`, avec les mêmes contrôles que l'administration. Prévu pour les instances de test, où la [suite de tests de sécurité](operations/security-tests.fr.md) l'active. Laissez-le désactivé en production. |

Avec la liste vide par défaut, l'administration est accessible depuis Internet. Seuls les deux facteurs de
l'administrateur la protègent. Derrière un reverse proxy, ce réglage ne fonctionne qu'une fois le proxy déclaré dans les
réglages [Reverse proxy](#reverse-proxy). Sinon, toutes les requêtes semblent venir de l'adresse du proxy, en général
dans un réseau privé, et la restriction laisse passer tout le monde.

## Liste de blocage

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:BlockList:MaximumEntries` | `10000` | Nombre maximal de réseaux dans la liste de blocage. Les administrateurs les ajoutent depuis l'écran d'administration. La liste est gardée en mémoire et vérifiée avant tout autre traitement d'une requête. Les entrées expirées sont supprimées à chaque ajout. |
| `Tidhold:BlockList:MaximumDuration` | `365.00:00:00` | Durée maximale qu'un administrateur peut donner à un blocage. Un blocage sans durée reste en place jusqu'à ce qu'on le retire. |
| `Tidhold:BlockList:PurgeInterval` | `01:00:00` | Intervalle entre deux suppressions des entrées expirées, bannissements automatiques compris. Au moins une minute. |

## Bannissements automatiques

Quand la [protection de la connexion](#protection-de-la-connexion) bloque une adresse à plusieurs reprises, Tidhold
l'ajoute à la liste de blocage pour une durée limitée, sous forme d'entrée automatique. Cette entrée apparaît dans
**Administration > Réseaux bloqués**, marquée comme automatique, avec le nombre de blocages qui ont mené au
bannissement. Un administrateur la retire comme n'importe quelle autre entrée. Chaque bannissement écrit un événement
`address-banned` dans le journal de sécurité et prévient tous les administrateurs dans leur fil d'activité.

Tidhold ne bannit jamais l'adresse de bouclage, un proxy déclaré (voir [Reverse proxy](#reverse-proxy)), ni une adresse
comprise dans l'une des listes de réseaux autorisés. L'adresse comptée est celle du client, après les proxys de
confiance. Ces réglages s'appliquent immédiatement.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:AutoBan:Enabled` | `true` | Bannit automatiquement une adresse bloquée à plusieurs reprises. |
| `Tidhold:AutoBan:LockoutsBeforeBan` | `3` | Nombre de blocages d'une adresse, dans la période `Window`, qui entraînent son bannissement. Comme pour la protection de la connexion, une adresse IPv6 est comptée avec son réseau. Au moins 1. |
| `Tidhold:AutoBan:Window` | `1.00:00:00` | Période sur laquelle les blocages sont comptés. Le décompte est gardé en mémoire et repart de zéro au redémarrage. |
| `Tidhold:AutoBan:Duration` | `30.00:00:00` | Durée d'un bannissement automatique. Le bannissement est enregistré dans la base et survit au redémarrage. |
| `Tidhold:AutoBan:TrackedAddresses` | `10000` | Nombre d'adresses dont les blocages sont gardés en mémoire. Au-delà, Tidhold oublie l'adresse dont le dernier blocage est le plus ancien. |
| `Tidhold:AutoBan:MaximumEntries` | `2000` | Nombre maximal de bannissements automatiques dans la liste de blocage. Cette valeur doit rester inférieure à `Tidhold:BlockList:MaximumEntries`, pour que les administrateurs aient toujours de la place. Un client qui dispose de nombreuses adresses, par exemple tout un /48 IPv6, ne peut donc pas remplir la liste. Une fois la limite atteinte, le journal de sécurité reçoit un seul événement `automatic-ban-limit-reached`. Ensuite, Tidhold n'ajoute plus de bannissement tant que certains n'ont pas pris fin ou n'ont pas été levés. |
| `Tidhold:AutoBan:QueueCapacity` | `1000` | Nombre de blocages en attente de décompte. Quand la file est pleine, un blocage n'est pas compté, mais l'adresse reste bloquée comme avant. Lu au démarrage. |

## Réseaux autorisés

L'onglet **Administration > Réseaux autorisés** contient deux listes, enregistrées dans la base :

- **Administration** : si cette liste n'est pas vide, l'administration ne répond qu'à ces réseaux. Quand
  `Tidhold:Administration:AllowedNetworks` est renseigné, ce réglage l'emporte sur elle.
- **Espace connecté** : si cette liste n'est pas vide, la connexion, l'interface, l'API et WebDAV ne répondent qu'à ces
  réseaux. Restent ouverts à tous :
  - Les pages des liens publics et des liens de dépôt, sous `/s/`, ainsi que les fichiers que ces pages chargent.
  - Les contrôles de santé.
  - Pour la machine du serveur, `/` et `/api/account/security`, que `tidholdctl` vérifie après une mise à jour. Cette
    exception ne vaut que pour une requête sans en-tête de transfert. Un proxy installé sur la même machine sans être
    déclaré n'en profite donc pas.

Si une entrée d'une liste devient illisible, par exemple après une modification faite à la main dans la base, la liste
reste fermée à tous les autres réseaux. Le journal du serveur nomme l'entrée en cause, et
`tidholdctl allowed-networks clear` vide la liste.

Pour modifier une liste, l'administrateur doit ressaisir son mot de passe et son second facteur, comme pour un réglage
sensible. Le changement est inscrit au journal de sécurité sous l'événement `allowed-networks-changed` et apparaît dans
le fil d'activité des autres administrateurs. Tidhold refuse une liste qui ne contient pas l'adresse de l'administrateur.
Un administrateur qui a perdu l'accès en changeant d'adresse lance `tidholdctl allowed-networks clear` sur le serveur
(voir [Outil de gestion des versions](#outil-de-gestion-des-versions)).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:AllowedNetworks:MaximumEntries` | `100` | Nombre maximal de réseaux dans une liste. Au moins 1. |
| `Tidhold:AllowedNetworks:ClearRequestFile` | `clear-allowed-networks` | Fichier écrit par `tidholdctl allowed-networks clear`. Au démarrage, le serveur vide les listes que ce fichier nomme, l'inscrit au journal de sécurité, puis supprime le fichier. Un chemin relatif part du dossier de données. |

## Urgence

`tidholdctl lockdown` et `tidholdctl recover-admin` déposent une demande dans le dossier de données, puis redémarrent le
serveur. Au démarrage, le serveur applique la demande et la supprime. S'il ne peut pas l'appliquer, par exemple parce
que le compte à récupérer n'existe pas, il la renomme avec l'extension `.refused` et explique pourquoi dans son journal.
Sous Linux, il refuse aussi une demande qui est un lien, qui n'appartient pas à root, ou que son groupe ou d'autres
comptes peuvent modifier. La demande de `tidholdctl allowed-networks clear` suit la même règle. Pour le détail,
voir [Si le serveur a été compromis](operations/emergency.fr.md).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Emergency:LockdownRequestFile` | `lockdown` | Nom du fichier que `tidholdctl lockdown` dépose dans le dossier de données. Il contient `start` ou `lift`. Un nom de fichier seul, sans dossier. |
| `Tidhold:Emergency:AdministratorRecoveryRequestFile` | `recover-administrator` | Nom du fichier que `tidholdctl recover-admin` dépose dans le dossier de données. Il nomme le compte et contient l'empreinte du lien et sa date d'expiration. Un nom de fichier seul, sans dossier. |
| `Tidhold:Emergency:MaximumRecoveryLinkLifetime` | `1.00:00:00` (un jour) | Durée maximale pendant laquelle un lien de récupération doit encore être valable au moment où le serveur lit la demande. Un lien valable plus longtemps est refusé. Supérieure à zéro. |

## Migration depuis Nextcloud

`tidholdctl import-nextcloud` dépose une demande dans le dossier de données et redémarre le serveur. Celui-ci crée le
compte et son lien d'invitation, importe les agendas et carnets d'adresses joints à la demande, écrit son compte rendu
à côté de la demande, avec l'extension `.result`, puis supprime la demande. Il la contrôle comme celles de
`tidholdctl recover-admin`. Voir [Passer de Nextcloud à Tidhold](guides/nextcloud-migration.fr.md).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Migration:NextcloudImportRequestFile` | `import-nextcloud` | Nom du fichier que `tidholdctl import-nextcloud` dépose dans le dossier de données. Un nom de fichier seul, sans dossier. |
| `Tidhold:Migration:MaximumRequestBytes` | `67108864` (64 Mio) | Taille maximale, en octets, d'une demande lue par le serveur, agendas et carnets d'adresses compris. Une demande plus grosse est refusée. Supérieure à zéro. |

## Fichiers

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Files:PortableNames` | `true` | Refuse les noms de fichiers et de dossiers que Windows ou un partage SMB refuseraient : `< > : " \| ? *`, un point ou un espace en fin de nom, les noms de périphériques comme `CON`. Les données peuvent ainsi être copiées sur n'importe quel disque. Sous Windows, les deux-points restent refusés même avec `false`. |
| `Tidhold:Files:MaximumPathLength` | `1024` | Longueur maximale d'un chemin dans un dossier personnel, en caractères, entre 1 et 32767. Chaque nom est en outre limité à 255 octets. |
| `Tidhold:Files:MaximumUploadBytes` | `10737418240` | Taille maximale d'un fichier envoyé, en octets (10 Gio par défaut). Nginx Proxy Manager doit aussi accepter des corps de requête de cette taille (`client_max_body_size`). |
| `Tidhold:Files:TransferBufferBytes` | `81920` | Taille du tampon qui transfère un envoi du réseau vers le disque, entre 4096 et 4194304 octets. Chaque envoi en cours en utilise un. |
| `Tidhold:Files:FlushToDiskBytes` | `8388608` | Pendant la réception d'un envoi, le serveur attend que le disque ait écrit chaque tranche de cette taille (8 Mio) avant de lire la suite. Sans cette attente, un réseau plus rapide que le disque remplit la mémoire de données en attente d'écriture, et le système finit par arrêter un serveur qui a peu de mémoire. Entre 65536 et 1073741824. |
| `Tidhold:Files:FreeSpaceCheckBytes` | `67108864` | Pendant la réception d'un envoi, le serveur relit l'espace libre du disque après chaque tranche de cette taille (64 Mio). Si l'envoi devait laisser moins de `Tidhold:Storage:MinimumFreeSpaceMegabytes`, il s'arrête avec une erreur 507. |
| `Tidhold:Files:MaximumConcurrentUploadsPerUser` | `4` | Nombre d'envois simultanés par utilisateur. Au-delà, le serveur répond 429. |
| `Tidhold:Files:MaximumListingEntries` | `10000` | Nombre maximal d'éléments renvoyés pour un dossier, les dossiers d'abord, puis par nom. La liste indique quand il y en a davantage. |
| `Tidhold:Files:DefaultLocationFolder` | `files` | Dossier du premier emplacement de stockage, créé à la première utilisation. Un chemin relatif part de `Tidhold:Storage:DataDirectory`. Le dossier doit se trouver dans le dossier de données. Ce réglage ne sert que tant qu'aucun emplacement n'existe. |
| `Tidhold:Files:DefaultLocationName` | `Default` | Nom affiché du premier emplacement de stockage. |
| `Tidhold:Files:LocationNameMaximumLength` | `64` | Longueur maximale du nom d'un emplacement de stockage, entre 1 et 64. |
| `Tidhold:Files:HomeArchiveName` | `Files` | Nom de l'archive, sans `.zip`, quand un utilisateur télécharge tout son dossier personnel. Pour tout autre dossier, l'archive porte le nom du dossier. |
| `Tidhold:Files:ArchiveCompressionLevel` | `Fastest` | Niveau de compression des archives de dossiers : `Fastest`, `Optimal`, `SmallestSize` ou `NoCompression`. Les photos et les vidéos sont déjà compressées. Avec `Fastest`, l'archive a presque la même taille et coûte peu de calcul. |

## Éditeur de texte

Le bouton **Modifier** d'un fichier l'ouvre dans l'éditeur de texte du navigateur, pour les extensions listées
ci-dessous (ADR 0044). L'éditeur affiche le fichier en texte brut, et un fichier Markdown peut être prévisualisé.
L'aperçu n'exécute jamais de HTML ni de script.

À l'enregistrement, l'éditeur envoie l'étiquette de la version ouverte. Si quelqu'un a modifié le fichier entre-temps,
l'enregistrement est refusé et l'éditeur vous propose de recharger le fichier ou de garder le texte saisi.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:TextEditor:Extensions` | `.txt`, `.text`, `.md`, `.markdown`, `.csv`, `.tsv`, `.log`, `.ini`, `.conf`, `.cfg`, `.json`, `.yaml`, `.yml`, `.toml`, `.xml` | Extensions des fichiers que l'éditeur ouvre, chacune commençant par un point. Seuls `.md` et `.markdown` ont un aperçu. Un nouveau fichier texte nommé sans extension reçoit la première de la liste. |
| `Tidhold:TextEditor:MaximumBytes` | `1048576` | Taille maximale d'un fichier ouvert dans l'éditeur, en octets (1 Mio), entre 1 et 67108864. Le fichier entier reste dans le navigateur pendant la modification. |

## Corbeille

Un fichier ou un dossier supprimé va dans la corbeille de son propriétaire, dans un dossier `trash` de l'emplacement de
stockage qui le contenait (ADR 0019). Ce qu'un utilisateur supprime dans un partage va dans la corbeille du propriétaire
du partage. Un agenda ou un carnet d'adresses supprimé reste dans la base de données, marqué comme supprimé. Il apparaît
dans la même corbeille, avec la même durée de conservation et la même purge (ADR 0048).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Trash:RetentionDays` | `30` | Nombre de jours pendant lesquels un élément reste dans la corbeille avant d'être supprimé définitivement, entre 1 et 3650. Jusque-là, il occupe de la place sur le disque. |
| `Tidhold:Trash:PurgeInterval` | `01:00:00` | Intervalle entre deux suppressions des éléments expirés. Au moins une minute. |
| `Tidhold:Trash:MaximumListedItems` | `1000` | Nombre maximal d'éléments affichés dans la corbeille, du plus récent au plus ancien, entre 1 et 100000. Vider la corbeille les supprime tous, par lots de cette taille. |
| `Tidhold:Trash:PurgeBatchSize` | `500` | Nombre d'éléments expirés que la purge lit dans la base à la fois, entre 1 et 100000. |

## Recherche

Le champ de recherche, en haut de l'écran, trouve les fichiers et les dossiers dont le nom contient le texte saisi, sans
tenir compte des majuscules. Il cherche dans l'espace de l'utilisateur et dans les dossiers partagés avec lui
(ADR 0030). Les liens symboliques ne sont pas suivis. La recherche parcourt le disque à chaque demande. Les limites
ci-dessous évitent qu'une seule recherche n'occupe le disque trop longtemps.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Search:MinimumQueryLength` | `2` | Nombre minimal de caractères à saisir, entre 1 et 255. |
| `Tidhold:Search:MaximumQueryLength` | `255` | Nombre maximal de caractères à saisir, entre le minimum et 255. |
| `Tidhold:Search:MaximumResults` | `200` | Nombre maximal de résultats renvoyés, entre 1 et 10000. La réponse indique quand il y en avait davantage. |
| `Tidhold:Search:MaximumScannedEntries` | `200000` | Nombre maximal de fichiers et de dossiers parcourus pour une recherche, entre 1 et 10000000. La réponse indique quand la recherche s'est arrêtée avant la fin. |

## Versions

Quand un fichier est remplacé, Tidhold garde son contenu précédent comme version, dans le dossier de la corbeille de son
emplacement de stockage (ADR 0028). C'est le cas pour un envoi avec **Remplacer**, pour une écriture par WebDAV et pour
la restauration d'une version. Le panneau du fichier liste ses versions et permet de les télécharger, de les restaurer
ou de les supprimer. Une restauration garde aussi le contenu actuel comme version.

Les versions suivent le fichier quand il est déplacé ou renommé, et sont supprimées avec lui. Elles comptent dans
l'espace du propriétaire du fichier et sont supprimées par la même purge que la corbeille. Si une version ne tient pas
dans le quota du propriétaire, elle n'est pas gardée : le fichier est remplacé sans version.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Versions:Enabled` | `true` | Garde le contenu précédent d'un fichier quand il est remplacé. Si vous le désactivez, les versions déjà gardées restent jusqu'à leur expiration. |
| `Tidhold:Versions:RetentionDays` | `30` | Nombre de jours pendant lesquels une version est conservée, entre 1 et 3650. |
| `Tidhold:Versions:MaximumPerFile` | `10` | Nombre maximal de versions conservées par fichier, entre 1 et 1000. Quand une nouvelle version arrive, la plus ancienne est supprimée. |

## Quotas

Un administrateur peut limiter l'espace de chaque compte (ADR 0021). L'espace utilisé par un compte comprend son dossier
personnel, sa corbeille et les versions de ses fichiers. Les fichiers envoyés dans un partage comptent pour le
propriétaire du partage. Un envoi qui dépasserait la limite est refusé avec `507`. Dans l'administration, vous pouvez
donner à un compte sa propre limite, qui remplace celle par défaut : un nombre d'octets, ou 0 pour ne fixer aucune
limite.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Quotas:DefaultBytes` | `0` | Limite, en octets, des comptes qui n'ont pas leur propre limite. 0 signifie aucune limite. Ne peut pas être négative. |
| `Tidhold:Quotas:UsageCacheDuration` | `00:05:00` | Durée pendant laquelle Tidhold réutilise l'espace mesuré d'un compte avant de parcourir à nouveau son dossier personnel. Les envois augmentent la valeur gardée en mémoire, et la suppression définitive d'éléments de la corbeille l'efface, si bien que la vérification suivante mesure à nouveau. Les fichiers ajoutés sur le disque sans passer par Tidhold sont comptés une fois ce délai écoulé. 0 mesure à chaque envoi. |

## Déplacement des dossiers personnels

Un administrateur peut déplacer le dossier personnel d'un utilisateur vers un autre emplacement de stockage
(ADR 0013). Pendant le déplacement, le dossier est en lecture seule. Une fois le dossier copié, il doit rester au moins
`Tidhold:Storage:MinimumFreeSpaceMegabytes` d'espace libre sur la cible.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:HomeMoves:CopyBufferBytes` | `1048576` | Taille du tampon qui sert à copier chaque fichier, puis à le relire pour le contrôle SHA-256, entre 4096 et 4194304 octets. Un seul déplacement a lieu à la fois, et donc un seul tampon est utilisé. |
| `Tidhold:HomeMoves:MaximumPasses` | `3` | Nombre de copies du dossier avant que le déplacement abandonne. Après la première copie, Tidhold recopie les fichiers modifiés entre-temps par une écriture commencée avant le déplacement, jusqu'à ce que plus rien ne change. Au moins 1. |
| `Tidhold:HomeMoves:ProgressSaveInterval` | `00:00:02` | Délai minimal entre deux enregistrements du nombre d'octets copiés, que l'écran d'administration affiche. Supérieur à zéro. |
| `Tidhold:HomeMoves:MaximumListedMoves` | `50` | Nombre maximal de déplacements affichés dans l'administration, du plus récent au plus ancien, entre 1 et 1000. |

## Partages

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Shares:DirectoryQueryMinimumLength` | `2` | Nombre minimal de caractères à saisir pour chercher les personnes et les groupes avec qui partager. Une requête ne peut ainsi pas lister tous les comptes. |
| `Tidhold:Shares:DirectoryQueryMaximumLength` | `64` | Longueur maximale du texte recherché. Au moins égale à `DirectoryQueryMinimumLength`. |
| `Tidhold:Shares:DirectorySearchLimit` | `30` | Nombre de recherches dans l'annuaire permises à un utilisateur sur la période `DirectorySearchWindow`. Au-delà, le serveur répond 429. Au moins 1. |
| `Tidhold:Shares:DirectorySearchWindow` | `00:01:00` | Période sur laquelle `DirectorySearchLimit` est compté. Supérieure à zéro. |
| `Tidhold:Shares:DirectoryMaximumResults` | `20` | Nombre maximal de comptes, et de groupes, renvoyés par une recherche, entre 1 et 1000. Les comptes désactivés et la personne qui cherche n'apparaissent jamais. |

## Liens publics

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:PublicLinks:DefaultLifetime` | `7.00:00:00` | Durée de validité proposée par l'interface pour un nouveau lien. Au moins un jour et au plus `MaximumLifetime`. |
| `Tidhold:PublicLinks:MaximumLifetime` | `90.00:00:00` | Durée de validité maximale d'un lien public. Son créateur choisit une date d'expiration dans cette limite. Supérieure à zéro. |
| `Tidhold:PublicLinks:PasswordMinimumLength` | `8` | Longueur minimale du mot de passe d'un lien. Au moins 1. |
| `Tidhold:PublicLinks:PasswordMaximumLength` | `128` | Longueur maximale du mot de passe d'un lien. Au moins égale à `PasswordMinimumLength`. |
| `Tidhold:PublicLinks:MaximumDownloadLimit` | `100000` | Nombre maximal de téléchargements qu'on peut fixer pour un lien. Au moins 1. |
| `Tidhold:PublicLinks:MaximumLinksPerUser` | `500` | Nombre de liens qu'un utilisateur peut avoir en même temps, sans compter les liens expirés. Au moins 1. |
| `Tidhold:PublicLinks:UnlockLifetime` | `01:00:00` | Durée pendant laquelle le lien reste ouvert dans le navigateur du visiteur après la saisie du bon mot de passe. Supérieure à zéro. |
| `Tidhold:PublicLinks:RobotsTag` | `noindex, nofollow` | Valeur de l'en-tête `X-Robots-Tag` des pages de lien, pour que les moteurs de recherche ne les référencent pas. |
| `Tidhold:PublicLinks:UnlockMaxFailures` | `10` | Nombre de mauvais mots de passe sur un même lien, toutes adresses confondues, après lequel le lien refuse les mots de passe pendant `UnlockLockoutDuration`. Au moins 1. |
| `Tidhold:PublicLinks:UnlockLockoutDuration` | `00:15:00` | Durée pendant laquelle un lien refuse les mots de passe après `UnlockMaxFailures` échecs. Les échecs plus anciens sont oubliés. Supérieure à zéro. |
| `Tidhold:PublicLinks:MaximumListedLinks` | `1000` | Nombre maximal de liens affichés sur la page **Liens publics**, liens expirés compris. Ce sont ceux qui expirent le plus tard qui restent, si bien que les liens encore valides passent toujours en premier. Au moins 1. |
| `Tidhold:PublicLinks:TrackedLinks` | `10000` | Nombre de liens dont les échecs de mot de passe sont comptés en même temps en mémoire. Au-delà, un nouveau lien n'est compté qu'une fois que d'autres n'ont plus d'échec récent. Au moins 1. |
| `Tidhold:PublicLinks:MaximumDropMegabytes` | `10240` | Quantité totale maximale, en mégaoctets, qu'un lien de dépôt peut recevoir. C'est aussi la quantité d'un lien de dépôt créé sans en préciser une. Au moins 1. |
| `Tidhold:PublicLinks:MaximumDropFiles` | `100` | Nombre de fichiers qu'un visiteur peut envoyer en une fois par un lien de dépôt. Au moins 1. |
| `Tidhold:PublicLinks:MaximumDropFilesPerLink` | `1000` | Nombre total de fichiers qu'un lien de dépôt peut recevoir, quelle que soit leur taille. Au moins égal à `MaximumDropFiles`. |
| `Tidhold:PublicLinks:MaximumConcurrentDropsPerLink` | `2` | Nombre d'envois simultanés qu'un lien de dépôt accepte. Ces envois ne prennent jamais sur ceux du propriétaire du lien. Au moins 1. |
| `Tidhold:PublicLinks:UnlockFormMaximumBytes` | `4096` | Taille maximale, en octets, du formulaire de mot de passe envoyé par un visiteur. Au moins 64. |
| `Tidhold:PublicLinks:ExpiredLinkRetention` | `30.00:00:00` | Durée pendant laquelle un lien expiré reste affiché sur la page **Liens publics**, où son propriétaire peut le prolonger, avant que le serveur ne le supprime. Entre zéro et 3650 jours. Avec zéro, un lien disparaît au premier passage qui suit son expiration. Seul le lien est supprimé : les fichiers du dossier restent, y compris ceux déposés par un lien de dépôt. |
| `Tidhold:PublicLinks:ExpiredLinkCleanupInterval` | `01:00:00` | Intervalle entre deux suppressions des liens expirés depuis plus de `ExpiredLinkRetention`. Au moins une minute. Lu au démarrage. |
| `Tidhold:PublicLinks:ExpiredLinkCleanupBatchSize` | `500` | Nombre maximal de liens expirés supprimés par requête SQL, entre 1 et 100000. Un long arriéré ne bloque ainsi jamais la base longtemps. |

## Miniatures

Tidhold crée les miniatures des images avec libvips (ADR 0011).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Thumbnails:Size` | `256` | Largeur et hauteur maximales d'une miniature, en pixels. Les images plus petites ne sont pas agrandies. De 16 à 2048. |
| `Tidhold:Thumbnails:Quality` | `75` | Qualité WebP des miniatures, de 1 à 100. |
| `Tidhold:Thumbnails:Extensions` | `.jpg`, `.jpeg`, `.png`, `.webp`, `.gif`, `.tif`, `.tiff`, `.avif` | Extensions de fichier pour lesquelles l'interface demande une miniature. Les autres fichiers gardent leur icône. Chaque extension commence par un point. |
| `Tidhold:Thumbnails:Loaders` | `VipsForeignLoadJpegSource`, `VipsForeignLoadPngSource`, `VipsForeignLoadWebpSource`, `VipsForeignLoadNsgifSource`, `VipsForeignLoadTiffSource`, `VipsForeignLoadHeifSource` | Chargeurs libvips autorisés à lire une image. libvips choisit le chargeur d'après le contenu du fichier, pas d'après son nom. Un fichier dont le chargeur ne figure pas dans la liste n'a pas de miniature. |
| `Tidhold:Thumbnails:SourceMaximumBytes` | `104857600` (100 Mio) | Taille maximale, en octets, d'un fichier lu pour créer une miniature. |
| `Tidhold:Thumbnails:MaximumPixels` | `40000000` | Taille maximale, en pixels (largeur fois hauteur), d'une image lue pour créer une miniature. Elle est vérifiée avant le décodage. Les JPEG progressifs, les PNG entrelacés et certains TIFF sont décodés en entier, à raison d'environ 3 octets par pixel. Ce réglage limite donc la mémoire utilisée pour une miniature (environ 120 Mo par défaut). |
| `Tidhold:Thumbnails:MaximumConcurrent` | `1` | Nombre de miniatures créées en même temps. Chacune utilise quelques Mo de mémoire. Au moins 1. |
| `Tidhold:Thumbnails:MaximumWaiting` | `64` | Nombre de requêtes qui peuvent attendre une miniature. Au-delà, le serveur répond 503 et le fichier garde son icône. Au moins 0. |
| `Tidhold:Thumbnails:BusyRetryAfter` | `00:00:05` | Délai indiqué au client (`Retry-After`) quand toutes les places sont occupées. |
| `Tidhold:Thumbnails:LibvipsThreads` | `1` | Nombre de threads que libvips utilise pour une image. Plus de threads vont plus vite, mais consomment plus de mémoire. |
| `Tidhold:Thumbnails:SandboxCommand` | vide | Chemin complet d'un programme qui lance le processus des miniatures dans un bac à sable, comme `/usr/local/bin/tidhold-thumbnail`. Ce programme s'appuie sur bubblewrap, et `get-tidhold.sh` le règle quand le serveur peut créer des bacs à sable. Il reçoit le programme du serveur et ses arguments, avec le dossier de travail en dernier. Si le réglage est vide, le processus des miniatures est lancé directement, mais toujours séparé du serveur. Si le chemin ne désigne aucun fichier, le serveur ne démarre pas. |
| `Tidhold:Thumbnails:Timeout` | `00:00:30` | Temps maximal du processus des miniatures pour une image. Au-delà, le processus est arrêté et le fichier garde son icône. |
| `Tidhold:Thumbnails:OutputMaximumBytes` | `1048576` (1 Mio) | Taille maximale, en octets, d'une miniature produite par le processus des miniatures. Le serveur considère tout ce que ce processus produit comme non fiable : un fichier plus grand, qui n'est pas un fichier ordinaire ou qui n'est pas une image WebP est refusé, et le fichier d'origine garde son icône. |
| `Tidhold:Thumbnails:CacheMaximumBytes` | `1073741824` (1 Gio) | Taille, en octets, à laquelle le cache des miniatures est ramené, en supprimant d'abord les plus anciennes. |
| `Tidhold:Thumbnails:CacheTrimInterval` | `01:00:00` | Intervalle entre deux réductions du cache des miniatures et de celui des documents. |

## Aperçus

Tidhold affiche un aperçu PDF des documents, dans la visionneuse PDF du navigateur (ADR 0011) ou, sur un téléphone et dans l'application
installée, dans la sienne (ADR 0058). Les documents
bureautiques passent par LibreOffice. Pour en savoir plus, consultez le [guide des aperçus](operations/previews.fr.md).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Previews:PdfExtensions` | `.pdf` | Extensions des fichiers affichés tels quels, une fois vérifié qu'ils commencent bien comme un PDF. Chaque extension commence par un point. |
| `Tidhold:Previews:ConvertedExtensions` | `.doc`, `.docx`, `.odt`, `.rtf`, `.xls`, `.xlsx`, `.ods`, `.ppt`, `.pptx`, `.odp` | Extensions des documents que LibreOffice convertit en PDF, quand `LibreOfficePath` est renseigné. Chaque extension commence par un point. |
| `Tidhold:Previews:LibreOfficePath` | vide | Chemin complet du programme LibreOffice (`soffice`), ou d'un script qui le lance dans un environnement isolé. Laissé vide, il désactive les conversions. S'il est renseigné, il doit désigner un fichier existant, sinon le serveur ne démarre pas. |
| `Tidhold:Previews:ConversionTimeout` | `00:01:00` | Durée maximale d'une conversion. Au-delà, LibreOffice est arrêté et le document n'a pas d'aperçu. |
| `Tidhold:Previews:MaximumConcurrentConversions` | `1` | Nombre de conversions menées en même temps. Chaque instance de LibreOffice utilise 100 à 200 Mo de mémoire. Au moins 1. |
| `Tidhold:Previews:MaximumWaiting` | `8` | Nombre de requêtes qui peuvent attendre une conversion. Au-delà, le serveur répond 503. Au moins 0. |
| `Tidhold:Previews:BusyRetryAfter` | `00:00:10` | Délai indiqué au client (`Retry-After`) quand toutes les places de conversion sont occupées. |
| `Tidhold:Previews:SourceMaximumBytes` | `52428800` (50 Mio) | Taille maximale, en octets, d'un document à convertir. |
| `Tidhold:Previews:OutputMaximumBytes` | `104857600` (100 Mio) | Taille maximale, en octets, du PDF produit par une conversion. Un petit tableur compressé peut donner un PDF énorme. Au-delà, le PDF est abandonné et le document n'a pas d'aperçu. |
| `Tidhold:Previews:CacheDirectory` | vide | Chemin complet du dossier qui sert de cache aux miniatures et aux documents convertis. Laissé vide, c'est le dossier `cache` du dossier de données. Vous pouvez le supprimer à tout moment. Comme il contient des aperçus des fichiers de tous les utilisateurs, il ne peut se trouver dans aucun emplacement de stockage. |
| `Tidhold:Previews:CacheMaximumBytes` | `1073741824` (1 Gio) | Taille, en octets, à laquelle le cache des documents convertis est ramené, en supprimant d'abord les plus anciens. |

## Groupes

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Groups:NameMaximumLength` | `64` | Longueur maximale du nom d'un groupe, entre 1 et 256. Les noms sont comparés sans tenir compte des majuscules. |

## Passkeys

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Passkeys:ServerDomain` | vide | Domaine auquel les clés d'accès sont liées, par exemple `cloud.example.org`. Laissé vide, il utilise le nom d'hôte de chaque requête. Si vous le changez plus tard, les clés d'accès existantes ne fonctionnent plus. |
| `Tidhold:Passkeys:AuthenticatorTimeout` | `00:05:00` | Temps laissé par le navigateur pour répondre sur le téléphone ou la clé de sécurité. Certains navigateurs l'ignorent. |
| `Tidhold:Passkeys:NameMaximumLength` | `64` | Longueur maximale du nom d'une clé d'accès, par exemple « Téléphone ». |
| `Tidhold:Passkeys:MaximumPerUser` | `20` | Nombre maximal de clés d'accès par compte. |

## Mots de passe

Les mots de passe des comptes et des liens sont hachés avec Argon2id (ADR 0043). Chaque empreinte garde le coût avec
lequel elle a été calculée. Un changement de coût s'applique donc aux nouveaux mots de passe, et à chaque mot de passe
existant lors de sa prochaine vérification réussie.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Passwords:HashMemoryMegabytes` | `19` | Mémoire utilisée par un calcul d'empreinte, entre 1 et 1024 mégaoctets. Plus elle est grande, plus chaque essai sur une empreinte volée coûte cher à l'attaquant. |
| `Tidhold:Passwords:HashIterations` | `2` | Nombre de passes d'Argon2id sur cette mémoire, entre 1 et 16. Chaque passe allonge chaque connexion. |
| `Tidhold:Passwords:MaximumConcurrentHashes` | `2` | Nombre de calculs d'empreinte menés en même temps. Au moins 1. Chacun occupe `HashMemoryMegabytes` le temps du calcul. Avec les valeurs par défaut, une rafale de connexions reste sous 40 Mo. Lu au démarrage. |
| `Tidhold:Passwords:MaximumHashWait` | `00:00:05` | Temps maximal qu'une connexion ou un changement de mot de passe attend qu'un calcul se libère. Le délai court dès l'arrivée de la demande, y compris pendant l'attente derrière d'autres vérifications du même compte ou de la même adresse. Passé ce délai, le serveur répond `503` avec `Retry-After`, sans rien compter contre le compte ni contre l'adresse. |
| `Tidhold:Passwords:LegacyHashCheckInterval` | `00:05:00` | Intervalle entre deux décomptes des comptes dont l'empreinte date d'avant Argon2id. Zéro ou plus. Tant qu'il en reste un, la réponse à un nom d'utilisateur inconnu prend aussi le temps d'une telle vérification. Les temps de réponse ne révèlent ainsi pas quels comptes existent. |
| `Tidhold:Passwords:BusyWarningInterval` | `00:01:00` | Délai minimal entre deux avertissements du journal indiquant que le serveur a répondu `503` faute de calcul d'empreinte disponible. Supérieur à zéro. Les demandes refusées entre-temps sont comptées dans l'avertissement suivant, si bien qu'une rafale de connexions ne remplit pas le journal. |
| `Tidhold:Passwords:RefuseLeakedPasswords` | `true` | Refuse un nouveau mot de passe de compte ou de lien qui figure dans la liste d'environ 100 000 mots de passe divulgués fournie avec Tidhold, sans tenir compte des majuscules. Aucun service extérieur n'est interrogé. |

## Protection de la connexion

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:SignInProtection:AccountMaxFailures` | `5` | Nombre d'échecs de connexion consécutifs qui verrouillent un compte. |
| `Tidhold:SignInProtection:AccountLockoutDuration` | `00:05:00` | Durée du premier verrouillage d'un compte. Chaque nouveau verrouillage double cette durée, jusqu'à une connexion réussie. Un administrateur peut déverrouiller un compte. |
| `Tidhold:SignInProtection:AddressMaxFailures` | `20` | Nombre d'échecs de connexion depuis une même adresse, quels que soient les comptes essayés, qui verrouillent cette adresse. Les clients IPv6 sont comptés par réseau de `Tidhold:RateLimiting:Ipv6PrefixLength`. |
| `Tidhold:SignInProtection:AddressLockoutDuration` | `00:05:00` | Durée du premier verrouillage d'une adresse. Chaque nouveau verrouillage double cette durée. Une adresse verrouillée reçoit `429` avec `Retry-After`. |
| `Tidhold:SignInProtection:MaximumLockoutDuration` | `1.00:00:00` | Durée maximale d'un verrouillage. Une adresse sans échec pendant cette durée repart de la durée du premier verrouillage. |
| `Tidhold:SignInProtection:TrackedAddresses` | `10000` | Nombre d'adresses clientes gardées en mémoire. Quand toutes sont verrouillées, les nouvelles adresses ne sont plus comptées, mais leurs échecs parviennent toujours au journal de sécurité et à fail2ban. |

## Reverse proxy

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ReverseProxy:KnownProxies` | vide | Adresses IP des proxys autorisés à envoyer `X-Forwarded-For` et `X-Forwarded-Proto`, comme Nginx Proxy Manager. |
| `Tidhold:ReverseProxy:KnownNetworks` | vide | Même rôle, sous forme de plages CIDR (`172.18.0.0/16`). |
| `Tidhold:ReverseProxy:ForwardLimit` | `1` | Nombre de proxys placés devant Tidhold, en partant du plus proche. Avec un CDN devant Nginx Proxy Manager, indiquez `2` et déclarez les deux. |

Tant que ces deux listes sont vides, Tidhold ignore les en-têtes transmis et compte chaque requête pour l'adresse de sa
connexion TCP. Si une adresse non déclarée envoie `X-Forwarded-For`, Tidhold écrit un seul avertissement qui la nomme.
Derrière un proxy, cette adresse doit être déclarée, sinon tous les clients partagent une seule et même limite.

## Limitation de débit

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:RateLimiting:PermitLimit` | `300` | Nombre de requêtes par période. Les requêtes d'un utilisateur connecté sont comptées par compte, les autres par adresse cliente. Un administrateur peut donner à un compte sa propre limite (**Administration > Utilisateurs > Limite de requêtes**). Un changement fait dans l'administration s'applique immédiatement. |
| `Tidhold:RateLimiting:Window` | `00:01:00` | Durée de la période. Un client refusé reçoit `429`, avec un `Retry-After` égal à cette durée en secondes. |
| `Tidhold:RateLimiting:ExemptPaths` | vide | Préfixes de chemins jamais limités, chacun commençant par `/`. Par défaut, les contrôles de santé sont limités comme tous les chemins, puisque le proxy les rend accessibles depuis Internet. Une entrée vide ou `/` seul empêche le démarrage. |
| `Tidhold:RateLimiting:Ipv6PrefixLength` | `64` | Longueur de préfixe des réseaux par lesquels les clients IPv6 sont comptés. Une connexion domestique reçoit en effet tout un /64 et peut changer d'adresse à l'intérieur. |

## Clés de session

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:DataProtection:KeysDirectory` | `keys` sous le dossier de données | Dossier des clés qui protègent les cookies de connexion, les jetons anti-falsification, les liens de compte et les liens publics déverrouillés. Ces clés survivent aux redémarrages, aux mises à jour et aux retours en arrière. Si vous les perdez, tout le monde est déconnecté et les liens déjà envoyés ne fonctionnent plus. Seul le compte de service peut les lire. Incluez-les dans les sauvegardes du dossier de données. Le chemin doit être absolu. Si Tidhold ne peut pas écrire dans ce dossier, il ne démarre pas. |

## Journal de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Security:LogFile` | `logs/security.log` sous le dossier de données | Fichier lu par fail2ban ou CrowdSec. Voir [fail2ban](operations/fail2ban.fr.md). |
| `Tidhold:Security:MaximumPathLength` | `256` | Longueur maximale du chemin de requête inscrit sur une ligne, comptée après encodage. Un client ne peut ainsi pas remplir le disque avec des URL très longues. |
| `Tidhold:Security:EventInterval` | `00:01:00` | Les requêtes refusées par la limitation de débit ou venant d'une adresse verrouillée ne sont inscrites qu'une fois par client et par intervalle. Les échecs de connexion et de code d'installation sont toujours inscrits, car fail2ban les compte un par un. `00:00:00` inscrit chaque événement. |
| `Tidhold:Security:TrackedClients` | `10000` | Nombre de clients mémorisés pendant l'intervalle. Quand tous sont récents, les événements des nouveaux clients sont tout de même inscrits. |
| `Tidhold:Security:QueueCapacity` | `1000` | Nombre de lignes en attente d'écriture. Au-delà, les nouvelles lignes sont abandonnées et le journal de l'application indique combien. |

## Contrôles de santé

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Health:CacheDuration` | `00:00:05` | Durée pendant laquelle une réponse de disponibilité saine est réutilisée. Des interrogations répétées ne refont ainsi pas le travail sur le disque. `00:00:00` désactive le cache. |
| `Tidhold:Health:StorageProbeTimeout` | `00:00:10` | Temps d'attente maximal de la réponse d'un emplacement de stockage lors du contrôle `storage-locations`. Un emplacement qui ne répond pas à temps est signalé en `Degraded`. Un disque réseau bloqué ne bloque donc pas les contrôles. Doit être positif. |

## Discussion

La discussion permet aux comptes d'échanger entre eux et avec leurs groupes (ADR 0026). Les nouveaux messages arrivent
sur les pages ouvertes par un flux d'événements envoyés par le serveur, sur `/api/chat/events`. Le serveur demande
déjà à Nginx Proxy Manager de ne pas mettre ce flux en mémoire tampon : aucune option n'est nécessaire côté proxy. Quand
la discussion est désactivée, le serveur n'expose aucune de ses routes et l'interface la masque.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Chat:Enabled` | `true` | Active la discussion. Un changement s'applique après un redémarrage. |
| `Tidhold:Chat:MessageMaximumLength` | `4000` | Nombre maximal de caractères d'un message, sans compter les espaces de début et de fin, entre 1 et 20000. |
| `Tidhold:Chat:TitleMaximumLength` | `100` | Nombre maximal de caractères du nom d'une discussion, entre 1 et 200. |
| `Tidhold:Chat:MaximumMembers` | `50` | Nombre maximal de comptes dans une discussion, créateur compris. Au moins 2. |
| `Tidhold:Chat:PageSize` | `50` | Nombre de messages renvoyés par requête. Les plus anciens se chargent quand le lecteur remonte. Au moins 1. |
| `Tidhold:Chat:StreamLifetime` | `00:15:00` | Durée au bout de laquelle le serveur ferme un flux d'événements. La page en ouvre aussitôt un nouveau, qui vérifie de nouveau la session. Une session révoquée depuis un autre appareil cesse donc de recevoir les messages dans ce délai. |
| `Tidhold:Chat:KeepAliveInterval` | `00:00:25` | Intervalle entre deux événements vides sur un flux inactif. Gardez-le sous le délai de lecture du proxy placé devant Tidhold, qui est de 60 secondes pour nginx. |
| `Tidhold:Chat:MaximumListedConversations` | `200` | Nombre de discussions affichées, en commençant par celles dont les messages sont les plus récents. Au moins 1. |
| `Tidhold:Chat:RequestBodyLimit` | `32768` | Taille maximale, en octets, du corps d'une requête de discussion. Elle doit valoir au moins six fois `MessageMaximumLength` plus 1024, car le JSON peut utiliser six octets par caractère. Sinon, le serveur refuse de démarrer. Lu au démarrage. |
| `Tidhold:Chat:MaximumStreamsPerUser` | `4` | Nombre de flux qu'un compte peut garder ouverts en même temps, un par onglet ou par appareil. Un flux de plus est refusé avec `429`, et la page réessaie plus tard. En HTTP/1.1, un navigateur ouvre au plus six connexions vers un même site, et de nombreux onglets ouverts peuvent toutes les occuper. Gardez donc HTTP/2 activé sur le proxy. |
| `Tidhold:Chat:StreamBufferSize` | `100` | Nombre de messages mis de côté pour un flux qui lit lentement. Au-delà, les plus anciens sont abandonnés et la page recharge la discussion. |
| `Tidhold:Chat:RetentionDays` | `0` | Nombre de jours pendant lesquels un message est conservé avant que le serveur le supprime, entre 0 et 3650. 0 conserve tous les messages. Personne d'autre ne peut supprimer un message, pas même son auteur. Une discussion reste en place quand son dernier message est supprimé (ADR 0036). |
| `Tidhold:Chat:RetentionBatchSize` | `1000` | Nombre maximal de messages supprimés par requête SQL, entre 1 et 100000. Un long arriéré ne bloque ainsi jamais la base longtemps. |
| `Tidhold:Chat:RetentionInterval` | `01:00:00` | Intervalle entre deux suppressions des messages expirés. Au moins une minute. Lu au démarrage. |
| `Tidhold:Chat:Directory` | `Everyone` | Personnes à qui l'on peut écrire ou que l'on peut inviter (ADR 0038). Avec `Everyone`, tous les comptes actifs sont proposés. Avec `SharedGroups`, seuls ceux qui ont au moins un groupe en commun avec la personne. Un compte désactivé ou supprimé n'apparaît jamais, et la présence n'est montrée qu'aux personnes de cette liste. C'est un réglage sensible, car `Everyone` fait connaître le nom de chaque compte à tous les autres. |
| `Tidhold:Chat:MaximumListedPeople` | `500` | Nombre maximal de personnes proposées pour une nouvelle discussion, par ordre alphabétique. Au moins 1. |
| `Tidhold:Chat:PresenceOnlineWindow` | `00:02:00` | Une personne apparaît en ligne si l'une de ses pages s'est signalée dans ce délai. Doit être positif. |
| `Tidhold:Chat:PresenceAwayWindow` | `00:15:00` | Au-delà du délai précédent, une personne apparaît absente si l'une de ses pages s'est signalée dans ce délai, et hors ligne sinon. Doit être supérieur à `PresenceOnlineWindow`. |
| `Tidhold:Chat:PresenceHeartbeatInterval` | `00:01:00` | Intervalle entre deux signaux de présence envoyés par une page visible. Doit être positif et inférieur à `PresenceOnlineWindow`, pour qu'une page ouverte n'apparaisse jamais absente. |

## API

L'API permet à un script ou à un programme comme Home Assistant d'utiliser Tidhold, sous `/api/v1/`. Le programme
s'identifie avec un jeton d'API personnel, envoyé dans l'en-tête `Authorization: Bearer` (ADR 0041, guide dans
[api.fr.md](api.fr.md)).

- Chacun crée ses jetons sur la page **Votre compte**, avec les seuls droits nécessaires et une date d'expiration.
- Un jeton ne donne jamais accès à l'administration ni à la sécurité d'un compte.
- Les jetons d'un compte de service sont créés par un administrateur, depuis le panneau de détails de l'utilisateur.
- Un jeton faux, expiré ou révoqué compte contre l'adresse comme une connexion échouée (voir
  la section Protection de la connexion). Il est inscrit au journal sous `api-token-rejected`, que
  lit le filtre fail2ban fourni.
- Le verrouillage du serveur révoque tous les jetons.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ApiTokens:MaximumPerAccount` | `20` | Nombre maximal de jetons par compte. Au moins 1. |
| `Tidhold:ApiTokens:MaximumLifetimeDays` | `365` | Durée de validité maximale d'un jeton, en jours, entre 1 et 3650. Tout jeton finit par expirer. |
| `Tidhold:ApiTokens:NameMaximumLength` | `100` | Nombre maximal de caractères du nom d'un jeton, entre 1 et 200. |
| `Tidhold:ApiTokens:MaximumNetworks` | `20` | Nombre maximal de réseaux auxquels on peut restreindre un jeton, entre 1 et 64. |
| `Tidhold:ApiTokens:LastUsedUpdateInterval` | `00:05:00` | Intervalle d'enregistrement de la dernière utilisation d'un jeton. Un script qui envoie de nombreuses requêtes n'écrit ainsi pas dans la base à chaque fois. Ne peut pas être négatif. |

## WebDAV

WebDAV permet à un ordinateur ou à une application de téléphone d'ouvrir les fichiers du dossier personnel comme un
lecteur réseau, à l'adresse `https://<votre domaine>/dav/` (ADR 0027).

- Le client se connecte avec un mot de passe d'application créé sur la page **Votre compte**, jamais avec le mot de
  passe du compte. Un mot de passe d'application pour les fichiers ne donne accès qu'à `/dav/`,
  `/dav-shares/` et `/dav-sync/` (voir la section Synchronisation). Un mot de passe d'application pour les agendas et contacts n'ouvre ni l'un ni l'autre (voir la
  section Agendas et contacts).
- Un mot de passe d'application limité à un dossier n'ouvre que ce dossier, présenté comme le haut de `/dav/`. Il
  n'ouvre aucun partage et ne montre pas l'espace occupé par le compte (ADR 0044). Si le dossier est supprimé ou
  remplacé, le mot de passe n'ouvre plus rien, même si un dossier réapparaît au même emplacement.
- Un mauvais mot de passe d'application compte contre l'adresse comme une connexion échouée (voir
  la section Protection de la connexion). Il est inscrit au journal sous `app-password-failed`, que
  lit le filtre fail2ban fourni.
- Les éléments supprimés vont dans la corbeille.
- Un élément verrouillé ne peut pas être modifié par un autre client tant que le verrou n'est pas levé ou expiré
  (ADR 0029).
- Chaque fichier porte une étiquette (ETag) qui change avec son contenu. Un client qui envoie `If-Match` avec
  l'étiquette lue reçoit `412` si le fichier a changé depuis, et `If-None-Match: *` refuse de remplacer un fichier
  existant. L'étiquette d'un dossier ne change pas quand les fichiers qu'il contient changent : un dossier répond donc
  `412` à tout `If-Match` autre que `*`.
- Quand WebDAV est désactivé, le serveur n'expose aucune de ses routes et la page **Votre compte** masque les mots de
  passe d'application.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Dav:Enabled` | `true` | Active WebDAV. Un changement s'applique après un redémarrage. |
| `Tidhold:Dav:MaximumAppPasswords` | `20` | Nombre maximal de mots de passe d'application par compte. Au moins 1. |
| `Tidhold:Dav:NameMaximumLength` | `100` | Nombre maximal de caractères du nom d'un mot de passe d'application, entre 1 et 200. |
| `Tidhold:Dav:LastUsedUpdateInterval` | `00:05:00` | Intervalle d'enregistrement de la dernière utilisation d'un mot de passe d'application. Un client qui envoie de nombreuses requêtes n'écrit ainsi pas dans la base à chaque fois. Ne peut pas être négatif. |
| `Tidhold:Dav:MaximumListingEntries` | `10000` | Nombre maximal d'éléments renvoyés pour un dossier. WebDAV ne prévoit pas de pagination : un dossier plus grand ne montre que ses premiers éléments. Au moins 1. |
| `Tidhold:Dav:LockTimeout` | `01:00:00` | Durée de vie d'un verrou. Tant qu'il dure, ni les autres clients ni l'interface web ne peuvent modifier l'élément verrouillé. Les clients renouvellent leur verrou avant son expiration, et un verrou abandonné expire au bout de ce délai. Au moins une seconde. |
| `Tidhold:Dav:MaximumLocksPerAccount` | `1000` | Nombre de verrous qu'un compte peut détenir en même temps. Au-delà, un nouveau verrou est refusé avec 503. Au moins 1. |
| `Tidhold:Dav:Realm` | `Tidhold` | Nom que le client affiche quand il demande le nom d'utilisateur et le mot de passe d'application. Caractères ASCII imprimables, sans guillemets ni barres obliques inverses. |

## Synchronisation

Un client de synchronisation garde un dossier de l'ordinateur identique aux fichiers du compte (ADR 0059). Il se
connecte avec un mot de passe d'application pour les fichiers et écrit par WebDAV. Les adresses `/dav-sync/` lui servent
à :

- lister les fichiers ;
- savoir ce qui a changé depuis sa dernière visite ;
- être prévenu aussitôt d'un changement ;
- envoyer un gros fichier en plusieurs parties, qui reprennent après une coupure.

Le serveur note dans un journal chaque changement fait dans Tidhold. Un fichier modifié directement sur le disque du
serveur n'y figure pas. Les clients le trouvent quand ils relisent la liste complète. Ce module a besoin de WebDAV.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Sync:Enabled` | `true` | Active les adresses `/dav-sync/`. Le journal est tenu même quand elles sont désactivées, pour que les clients ne manquent rien. Le changement s'applique après un redémarrage. |
| `Tidhold:Sync:JournalRetentionDays` | `90` | Nombre de jours pendant lesquels le journal est conservé, entre 1 et 3650. Un ordinateur resté éteint plus longtemps relit la liste complète à sa prochaine visite, sans qu'aucun fichier soit perdu ou supprimé. |
| `Tidhold:Sync:MaximumChangesPerAnswer` | `1000` | Nombre maximal de changements par réponse, entre 1 et 100000. Le client redemande la suite. |
| `Tidhold:Sync:KeepAliveInterval` | `00:00:30` | Intervalle entre deux événements vides, qui gardent ouvert un flux sans activité à travers les proxys. Une seconde au minimum. |
| `Tidhold:Sync:MaximumConcurrentListings` | `2` | Nombre de listes complètes qu'un compte peut demander en même temps, entre 1 et 100. Chacune lit tous les dossiers. Au-delà, la réponse est 429. |
| `Tidhold:Sync:MaximumJournalLines` | `100000` | Nombre maximal de changements conservés par compte, entre 100 et 10000000. Les plus anciens partent en premier, et un ordinateur qui les a manqués relit la liste complète. |
| `Tidhold:Sync:MaximumPartBytes` | `33554432` | Taille maximale, en octets, d'une partie quand un gros fichier est envoyé en plusieurs fois, entre 65536 et 1073741824. Une coupure fait perdre une partie au plus. |
| `Tidhold:Sync:MaximumPendingUploads` | `20` | Nombre de fichiers qu'un compte peut avoir en cours d'envoi, entre 1 et 10000. Leur taille complète est réservée dans le quota dès le début. |
| `Tidhold:Sync:MaximumStreamsPerAccount` | `20` | Nombre d'ordinateurs d'un même compte qui peuvent attendre les changements en même temps, entre 1 et 1000. Au-delà, la réponse est 429. |
| `Tidhold:Sync:PendingUploadLifetime` | `3.00:00:00` | Délai après la dernière partie reçue au bout duquel un envoi inachevé est supprimé. Une heure au minimum. |
| `Tidhold:Sync:StreamLifetime` | `01:00:00` | Durée au bout de laquelle le serveur ferme un flux de changements. Le client en rouvre un aussitôt. Ne peut pas être inférieure à `KeepAliveInterval`. |

## Agendas et contacts

Chaque compte dispose de ses agendas (événements et tâches) et de ses carnets d'adresses. Le serveur les met à
disposition des téléphones, tablettes et ordinateurs en CalDAV et CardDAV (ADR 0045).

- Le module exige que WebDAV soit activé, car les applications se connectent avec un mot de passe d'application.
  Seul un mot de passe créé pour les agendas et contacts les ouvre, et ce mot de passe n'ouvre aucun fichier.
- À la première utilisation, le serveur crée un agenda et un carnet d'adresses, nommés dans la langue du compte.
  Les autres se créent, se renomment, se suppriment et se partagent depuis la page **Votre compte**, avec des comptes
  ou des groupes, en lecture seule ou en lecture et écriture.
- Les applications partent de `https://<votre domaine>/dav-principal/`. Elles le trouvent aussi à partir de l'adresse
  du serveur, par `/.well-known/caldav` et `/.well-known/carddav`.
- Les événements, tâches et fiches sont conservés dans la base de données, tels que les applications les ont envoyés.
  Ils comptent dans le quota de stockage du propriétaire de l'agenda ou du carnet d'adresses, quel que soit l'auteur de
  l'écriture. Une écriture qui dépasserait le quota est refusée avec 507.
- Un événement répété est renvoyé pour toute période postérieure à son début. L'application calcule elle-même quelles
  occurrences tombent dans la période.
- Une requête dont le corps imbrique plus de 32 éléments est refusée avec 400, avant d'être lue.
- Une synchronisation renvoie au plus `MaximumSyncResults` changements, suivis d'un 507 pour l'agenda ou le carnet d'adresses, et d'un jeton.
  L'application demande la suite avec ce jeton.
- Les valeurs par défaut conviennent à une famille. 10 000 événements de 256 Kio au plus par agenda, c'est bien plus que
  des années d'agenda, et une fiche avec photo reste bien en dessous de cette taille. Un compte ne peut pas pour autant
  remplir le disque avec ses agendas.
- Désactivé, le module n'expose aucune route et la page **Votre compte** ne le montre plus.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Calendars:Enabled` | `true` | Active les agendas et les contacts. Ils exigent aussi `Tidhold:Dav:Enabled`. Un changement prend effet après un redémarrage. |
| `Tidhold:Calendars:MaximumCollectionsPerAccount` | `50` | Nombre d'agendas et de carnets d'adresses qu'un compte peut posséder, y compris les deux créés à la première utilisation. Au moins 2. |
| `Tidhold:Calendars:MaximumObjectsPerCollection` | `10000` | Nombre d'événements, de tâches ou de fiches qu'un agenda ou un carnet d'adresses peut contenir. Au-delà, un nouvel élément est refusé avec 507. Au moins 1. |
| `Tidhold:Calendars:MaximumObjectBytes` | `262144` | Taille maximale, en octets, d'un événement, d'une tâche ou d'une fiche qu'une application enregistre. Au-delà, il est refusé avec 413. Au moins 1024. Sensible. |
| `Tidhold:Calendars:MaximumRequestBytes` | `1048576` | Taille maximale, en octets, d'une requête XML (PROPFIND, PROPPATCH, REPORT) envoyée par une application. Au-delà, elle est refusée avec 413. Au moins 1024. Sensible. |
| `Tidhold:Calendars:MaximumMultigetHrefs` | `1000` | Nombre maximal d'événements ou de fiches demandés dans un seul rapport multiget. Au-delà, le rapport est refusé avec 403. Au moins 1. Sensible. |
| `Tidhold:Calendars:MaximumSyncResults` | `500` | Nombre maximal de changements dans une réponse de synchronisation, ou moins si l'application en demande moins. L'application demande la suite avec le jeton de la réponse. Au moins 1. Sensible. |
| `Tidhold:Calendars:ObjectsPerRead` | `50` | Nombre d'événements, de tâches ou de fiches lus d'un coup dans la base pendant l'écriture d'une réponse. Un rapport ne garde jamais plus d'objets que cela en mémoire. Entre 1 et 500. |
| `Tidhold:Calendars:ChangeRetentionDays` | `90` | Nombre de jours pendant lesquels le serveur garde la trace d'un événement ou d'une fiche supprimé, pour les applications qui synchronisent les changements. Une application qui revient plus tard doit relire tout l'agenda. 0 ou plus. |
| `Tidhold:Calendars:NameMaximumLength` | `100` | Nombre maximal de caractères du nom d'un agenda ou d'un carnet d'adresses. Entre 1 et 200. |
| `Tidhold:Calendars:MaximumImportBytes` | `10485760` | Taille maximale, en octets, d'un fichier `.ics` ou `.vcf` qu'un utilisateur importe depuis l'écran **Agendas et contacts**. Le fichier reste en mémoire pendant son découpage. Au-delà, il est refusé avec 413. Au moins 1024. Sensible. |
| `Tidhold:Calendars:MaximumImportObjects` | `10000` | Nombre maximal d'événements, de tâches ou de fiches dans un fichier importé. Au-delà, le fichier est refusé avec 413 avant tout enregistrement. Au moins 1. Sensible. |

## Activité

Chaque compte dispose d'un fil d'activité (ADR 0034). Il signale :

- les dossiers partagés avec le compte ;
- les fichiers ajoutés par quelqu'un d'autre dans ses dossiers partagés ;
- les fichiers reçus par ses liens de dépôt ;
- ses liens sur le point d'expirer.

Les utilisateurs qui indiquent une adresse e-mail ou un sujet ntfy sur la page de leur compte reçoivent aussi un résumé
des nouvelles entrées. Les résumés par e-mail passent par le serveur de messagerie défini dans `Notifications:Email`. Une
adresse e-mail ne reçoit de résumés qu'une fois saisi le code qui lui a été envoyé. Les résumés ntfy partent vers
`NtfyServer`, seule adresse à laquelle le serveur les envoie.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Activity:GroupingWindow` | `01:00:00` | Pendant ce délai, les fichiers ajoutés par la même personne dans le même dossier, ou reçus par le même lien, augmentent le compteur d'une seule entrée non lue au lieu d'ajouter de nouvelles entrées. Ne peut pas être négatif. `00:00:00` ajoute une entrée à chaque fois. |
| `Tidhold:Activity:ExpiryNotice` | `1.00:00:00` | Délai avant expiration à partir duquel un lien est signalé à son propriétaire, une seule fois par lien. Ne peut pas être négatif. |
| `Tidhold:Activity:RetentionDays` | `90` | Nombre de jours de conservation d'une entrée. Le balayage supprime les plus anciennes. Au moins 1. |
| `Tidhold:Activity:MaximumListed` | `100` | Nombre maximal d'entrées affichées sur l'écran d'activité, les plus récentes d'abord. Au moins 1. |
| `Tidhold:Activity:DigestMaximumEntries` | `20` | Nombre maximal d'entrées détaillées dans un résumé. Les autres sont comptées sur une dernière ligne. Au moins 1. |
| `Tidhold:Activity:BatchSize` | `500` | Nombre de liens ou d'entrées traités par requête SQL du balayage. Au moins 1. |
| `Tidhold:Activity:ScanInterval` | `01:00:00` | Intervalle entre deux balayages des liens sur le point d'expirer et des entrées trop anciennes. Doit être positif. Lu au démarrage. |
| `Tidhold:Activity:DeliveryInterval` | `00:05:00` | Intervalle entre deux tournées d'envoi des résumés. Doit être positif. Lu au démarrage. |
| `Tidhold:Activity:NtfyServer` | vide | Adresse du serveur ntfy qui reçoit les résumés des utilisateurs, par exemple `https://ntfy.sh`. L'utilisateur indique seulement un nom de sujet, en lettres, chiffres, `-` et `_`, et le résumé part vers cette adresse suivie du sujet. Laissé vide, il désactive ntfy pour les utilisateurs. Une adresse http ou https, sans paramètres de requête. Ne peut pas être modifié dans l'administration. |
| `Tidhold:Activity:NtfyTopicMinimumLength` | `20` | Nombre minimal de caractères du sujet ntfy d'un utilisateur. Sur un serveur ntfy public, quiconque connaît un sujet peut le lire : un sujet long garde donc les résumés privés. Entre 1 et 64. |
| `Tidhold:Activity:EmailConfirmationLifetime` | `1.00:00:00` | Durée de validité du code de confirmation envoyé à une nouvelle adresse. Doit être positive. |
| `Tidhold:Activity:EmailConfirmationMaximumAttempts` | `5` | Nombre de codes erronés après lequel un code de confirmation n'est plus accepté. Au moins 1. |
| `Tidhold:Activity:ConfirmationEmailsPerDay` | `3` | Nombre d'e-mails de confirmation qu'un compte peut faire envoyer par jour (UTC). Au-delà, l'enregistrement d'une nouvelle adresse est refusé jusqu'au lendemain. Au moins 1. |
| `Tidhold:Activity:DigestsPerDay` | `24` | Nombre de résumés qu'un canal envoie à un compte par jour (UTC). Au-delà, les entrées attendent le lendemain. Au moins 1. |
| `Tidhold:Activity:MaximumDeliveryAttempts` | `10` | Nombre d'échecs d'envoi consécutifs après lequel un canal abandonne les entrées qu'il n'a pas pu livrer. Le journal le signale une fois. Au moins 1. |
| `Tidhold:Activity:UsersPerRound` | `200` | Nombre de comptes servis par tournée d'envoi, en commençant par ceux qui attendent depuis le plus longtemps. Au moins 1. |
| `Tidhold:Activity:DeliveryParallelism` | `4` | Nombre de comptes dont les résumés partent en même temps. Un canal lent pour un compte ne retarde ainsi pas les autres. Au moins 1. |
| `Tidhold:Activity:RecordTimeout` | `00:00:05` | Temps accordé à l'enregistrement d'une entrée une fois terminé l'envoi ou le dépôt qu'elle signale. Au-delà, l'entrée est abandonnée et inscrite au journal, mais l'envoi n'est jamais annulé. Doit être positif. |

## Notifications sur les appareils

Un compte peut recevoir une notification sur son téléphone ou son navigateur pour un nouveau message, un dossier partagé
avec lui, des fichiers ajoutés à un dossier partagé et des fichiers reçus par un lien de dépôt (ADR 0055). Chacun les
active appareil par appareil depuis l'écran de son compte, et peut couper chaque type. Le serveur chiffre chaque
notification pour l'appareil et la signe avec sa propre clé : le service de notification du navigateur la transporte
sans pouvoir la lire. Tant que `Subject` est vide, ces notifications restent désactivées. Une fois activées, le serveur
doit pouvoir joindre les services de notification sur Internet : voir [Notifications et alertes](operations/notifications.fr.md).

| Réglage | Défaut | Description |
| --- | --- | --- |
| `Tidhold:Push:Subject` | vide | Contact que les services de notification peuvent utiliser au sujet de ce serveur : `mailto:` suivi d'une adresse, ou une adresse `https`. Laissé vide, il désactive les notifications sur les appareils. Ne peut pas être modifié dans l'administration. |
| `Tidhold:Push:AllowedServiceHosts` | `fcm.googleapis.com`, `*.push.services.mozilla.com`, `web.push.apple.com`, `*.notify.windows.com` | Hôtes des services de notification vers lesquels le serveur envoie : Google (Chrome, Edge sur Android), Mozilla (Firefox), Apple (Safari) et Microsoft (Edge sur Windows). `*.example.com` désigne les hôtes situés sous `example.com`. Un appareil dont l'adresse de notification est sur un autre hôte est refusé : un utilisateur ne peut donc pas faire envoyer le serveur ailleurs. Ne peut pas être modifié dans l'administration. |
| `Tidhold:Push:Proxy` | vide | Adresse d'un proxy HTTP par lequel passent les notifications, par exemple `http://192.168.1.2:3128`, pour un serveur qui n'a pas le droit de joindre Internet lui-même. Une adresse http sans chemin. Laissé vide, le serveur se connecte directement. Lu au démarrage. Ne peut pas être modifié dans l'administration. |
| `Tidhold:Push:MaximumEndpointLength` | `2048` | Longueur maximale, en caractères, de l'adresse de notification fournie par un navigateur. Entre 64 et 4096. |
| `Tidhold:Push:MaximumDevicesPerUser` | `10` | Nombre d'appareils sur lesquels un compte reçoit des notifications. En activer un de plus fait oublier le plus ancien. Au moins 1. |
| `Tidhold:Push:DeviceNameMaximumLength` | `100` | Longueur maximale, en caractères, du nom d'appareil conservé. Entre 1 et 256. |
| `Tidhold:Push:MaximumFailures` | `5` | Nombre d'échecs d'envoi consécutifs au-delà duquel un appareil est oublié. Un appareil que le service de notification ne connaît plus est oublié tout de suite. Au moins 1. |
| `Tidhold:Push:TimeToLive` | `1.00:00:00` | Durée pendant laquelle un service de notification garde une notification pour un appareil éteint. Passé ce délai, elle est abandonnée. Ne peut pas être négatif. |
| `Tidhold:Push:SendTimeout` | `00:00:10` | Durée maximale d'une requête vers un service de notification. Doit être positif. |
| `Tidhold:Push:SignatureLifetime` | `12:00:00` | Durée de validité de la signature du serveur pour le service de notification. Supérieure à zéro et d'un jour au plus, le maximum que permet la RFC 8292. |
| `Tidhold:Push:MessagePreviewLength` | `120` | Nombre de caractères d'un message affichés dans sa notification. À 0, seul l'auteur est indiqué, pour ceux qui ne veulent pas voir le texte des messages sur un écran verrouillé. Entre 0 et 1000, pour que la notification reste dans la taille qu'acceptent les services de notification. |
| `Tidhold:Push:TestInterval` | `00:01:00` | Délai minimal entre deux notifications de test d'un même compte. Chaque test part vers tous ses appareils, et les services de notification freinent un serveur qui envoie trop. `00:00:00` laisse passer chaque test. Ne peut pas être négatif. |
| `Tidhold:Push:QueueSize` | `1000` | Nombre de notifications en attente d'envoi. Au-delà, les nouvelles sont abandonnées et inscrites au journal, jamais le message ou le partage qu'elles signalent. Lu au démarrage. Au moins 1. |
| `Tidhold:Push:Parallelism` | `4` | Nombre de notifications envoyées en même temps. Lu au démarrage. Au moins 1. |

## Notifications

Les alertes parviennent à l'administrateur par ntfy, par e-mail, par un webhook, ou par plusieurs de ces canaux. Si
aucun canal n'est configuré, elles sont seulement inscrites au journal.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Notifications:CheckInterval` | `00:05:00` | Intervalle entre deux passages des contrôles de santé et du décompte des erreurs. Doit être positif. |
| `Tidhold:Notifications:RepeatInterval` | `06:00:00` | Délai avant de renvoyer la même alerte tant que le problème persiste. Si le problème avait cessé, l'alerte est renvoyée immédiatement quand il réapparaît. |
| `Tidhold:Notifications:ErrorThreshold` | `20` | Nombre d'erreurs inscrites au journal pendant `ErrorWindow` qui déclenche une alerte. 0 désactive cette alerte. |
| `Tidhold:Notifications:ErrorWindow` | `00:10:00` | Période sur laquelle les erreurs sont comptées. Doit être positive. |
| `Tidhold:Notifications:Language` | `en` | Langue des alertes, sous forme d'étiquette comme `en` ou `fr`. Les alertes sont en anglais quand cette langue n'a pas de fichier de traduction (ADR 0031). |
| `Tidhold:Notifications:SendTimeout` | `00:00:15` | Durée maximale d'envoi d'une alerte par un canal. Doit être positive. |
| `Tidhold:Notifications:BackupMaximumAge` | `2.00:00:00` | Durée sans sauvegarde vérifiée au bout de laquelle le contrôle de santé `backup` passe à Degraded et déclenche une alerte. 0 coupe cette alerte. Une sauvegarde en échec, ou dont la vérification a échoué, est signalée tout de suite, quelle que soit cette valeur (ADR 0050). |
| `Tidhold:Notifications:Ntfy:Url` | vide | Adresse du sujet ntfy, par exemple `https://ntfy.sh/mon-sujet`. Laissé vide, il désactive ntfy. Doit être en https quand `AccessToken` est renseigné. |
| `Tidhold:Notifications:Ntfy:AccessToken` | vide | Jeton d'accès d'un sujet protégé. N'apparaît jamais dans le diagnostic. |
| `Tidhold:Notifications:Email:Host` | vide | Nom du serveur de messagerie. Laissé vide, il désactive l'e-mail. |
| `Tidhold:Notifications:Email:Port` | `587` | Port du serveur de messagerie : 587 pour STARTTLS, 465 pour TLS dès la connexion. |
| `Tidhold:Notifications:Email:Security` | `StartTls` | `StartTls`, `SslOnConnect` ou `None`. `None` est refusé quand un mot de passe est renseigné. |
| `Tidhold:Notifications:Email:UserName` | vide | Compte sur le serveur de messagerie. Laissé vide, il envoie sans authentification. |
| `Tidhold:Notifications:Email:Password` | vide | Mot de passe de ce compte. N'apparaît jamais dans le diagnostic. |
| `Tidhold:Notifications:Email:From` | vide | Adresse d'expédition des alertes et des résumés d'activité des utilisateurs. Obligatoire quand `Host` est renseigné. |
| `Tidhold:Notifications:Email:To` | `[]` | Adresses qui reçoivent les alertes. Il en faut au moins une quand `Host` est renseigné. |
| `Tidhold:Notifications:Webhook:Url` | vide | Adresse qui reçoit les alertes au format JSON, par exemple un webhook de Home Assistant. Laissé vide, il désactive le webhook. Il doit s'agir d'une adresse http ou https complète, sans nom d'utilisateur, mot de passe ni fragment. |
| `Tidhold:Notifications:Webhook:SigningSecret` | vide | Clé de la signature HMAC-SHA256 envoyée dans l'en-tête `X-Tidhold-Signature`. Si elle est vide, aucune signature n'est envoyée. |
| `Tidhold:Notifications:Webhook:ServerName` | vide | Nom de ce serveur dans le champ `server` de chaque alerte. Un même récepteur peut ainsi distinguer plusieurs serveurs. Si le réglage est vide, c'est le nom de la machine qui est utilisé. |
| `Tidhold:Notifications:Webhook:Attempts` | `3` | Nombre d'essais pour une alerte, le premier compris, de 1 à 10. Tidhold ne réessaie que si le récepteur ne répond pas, ou s'il répond 408, 429 ou 5xx. |
| `Tidhold:Notifications:Webhook:RetryDelay` | `00:00:01` | Attente entre deux essais. Ne peut pas être négative. |
| `Tidhold:Notifications:Webhook:AttemptTimeout` | `00:00:04` | Durée maximale d'un essai. Doit être positive. L'ensemble des essais d'une alerte reste limité par `SendTimeout`. |

## Réglages changés dans l'administration

La plupart des réglages peuvent aussi se changer dans **Administration > Réglages**. Une valeur changée à cet endroit est
enregistrée dans la base de données et l'emporte sur les fichiers de réglages et les variables d'environnement. Chaque
réglage a l'un des trois niveaux suivants (ADR 0037).

- **Fichier de réglages uniquement.** Le réglage est affiché en lecture seule, avec la raison pour laquelle il ne se
  modifie que dans le fichier. Une session d'administrateur volée ne peut ainsi pas s'en servir pour prendre le contrôle
  du serveur. Ce niveau concerne :
  - l'emplacement des données : `Storage`, `Database`, `DataProtection`, `Files:DefaultLocationFolder`, et tout réglage
    dont le nom se termine par `Directory` ou `File` ;
  - l'accès au serveur : adresses d'écoute, `ReverseProxy`, `Administration`, `SecurityHeaders`, `Hsts`, `Interface`,
    `ApiDocument`, `Accounts:CookieNamePrefix`, `Passkeys:ServerDomain`, `RateLimiting:ExemptPaths`,
    `RateLimiting:Ipv6PrefixLength` et `PublicLinks:RobotsTag` ;
  - les programmes que le serveur lance et les fichiers qu'ils lisent : `MediaTypes`, `Thumbnails:Loaders`,
    `Thumbnails:Extensions`, `Previews:ConvertedExtensions`, `Previews:PdfExtensions`, et tout réglage dont le nom se
    termine par `Path` ou `Command` ;
  - la destination des alertes et des résumés : `Notifications:Ntfy`, `Notifications:Email`, `Notifications:Webhook`,
    `Activity:NtfyServer`, ainsi que tous les mots de passe, jetons et secrets, dont l'écran indique seulement s'ils
    sont définis ;
  - le fonctionnement de cet écran : les réglages de cette section.
- **Sensible.** Assouplir le réglage affaiblit une protection. Ce niveau concerne la longueur des mots de passe, la durée
  des sessions, la protection de la connexion, les limites de requêtes, le blocage des mots de passe de liens publics,
  les tailles maximales et les délais des miniatures et des aperçus, les limites de la liste de blocage et du journal de
  sécurité, les bannissements automatiques, la taille des listes de réseaux autorisés, la recherche de personnes, les
  personnes proposées dans la discussion (`Chat:Directory`), la taille des requêtes et les seuils d'alerte.

  Sont aussi sensibles les réglages qui fixent la durée de conservation de la corbeille, des versions, des messages et
  de l'activité (`Trash:RetentionDays`, `Versions:RetentionDays`, `Versions:MaximumPerFile`, `Versions:Enabled`,
  `Chat:RetentionDays`, `Activity:RetentionDays`). Les réduire efface les données de tous les utilisateurs au nettoyage
  suivant.

  L'écran des réglages signale ces réglages par un cadenas. Pour en changer un ou lui rendre sa valeur d'origine,
  l'administrateur ressaisit son mot de passe, avec le code de son application d'authentification, ou avec une clé
  d'accès si son compte n'utilise pas d'application d'authentification. Cette confirmation reste valable pendant
  `ReauthenticationLifetime`, pour la session qui l'a donnée. Un mauvais mot de passe ou un mauvais code compte comme
  un échec de connexion pour la protection de la connexion et pour fail2ban. Chaque changement apparaît dans le fil
  d'activité de tous les autres administrateurs.
- **Ordinaire.** Tous les autres réglages, qui se changent sans nouvelle confirmation.

Tout changement fait depuis cet écran, comme tout retour à la valeur d'origine, est inscrit au journal de sécurité sous
l'événement `setting-changed`, quel que soit le niveau du réglage. L'entrée indique l'administrateur, le réglage,
l'ancienne et la nouvelle valeur. Les mots de passe et les jetons n'y figurent jamais.

Les limites de requêtes, les quotas, la corbeille, la synchronisation, les liens publics, les notifications, l'activité et les
bannissements automatiques s'appliquent immédiatement. Les autres réglages, ainsi que `Trash:PurgeInterval`,
`Notifications:CheckInterval`, `Activity:ScanInterval` et `Activity:DeliveryInterval`, s'appliquent après un
redémarrage.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Settings:IgnoreStored` | `false` | `true` ignore toutes les valeurs changées dans l'administration. Utile quand le serveur ne démarre plus après un changement. Les valeurs restent dans la base et s'appliquent de nouveau quand ce réglage repasse à `false`. |
| `Tidhold:Settings:RestartExitCode` | `75` | Code de sortie du bouton **Redémarrer le serveur** de l'administration. systemd relance le service pour tout code différent de 0 (`Restart=on-failure`). Entre 1 et 255. De nombreux redémarrages successifs peuvent atteindre la limite de démarrages de systemd (`StartLimitBurst`). Il faut alors lancer `systemctl restart tidhold`. |
| `Tidhold:Settings:ReauthenticationLifetime` | `00:05:00` | Durée pendant laquelle un administrateur qui a ressaisi son mot de passe et son second facteur peut changer les réglages sensibles, dans la même session. Supérieure à zéro. |

## Kestrel

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Kestrel:EndpointDefaults:SslProtocols` | `["Tls12", "Tls13"]` | Versions de TLS acceptées par Kestrel quand il sert lui-même le HTTPS. Derrière Nginx Proxy Manager, Kestrel écoute en HTTP simple sur l'adresse de bouclage, et ce sont les réglages TLS du proxy qui comptent. TLS 1.0 et 1.1 ne sont plus sûrs. Si vous videz ce réglage, le système choisit lui-même, et certains systèmes proposent encore ces versions. |

## Interface

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Interface:AssetCacheDuration` | `365.00:00:00` | Durée pendant laquelle un navigateur garde un fichier du dossier `assets` de l'interface sans le redemander. Le nom de ces fichiers change à chaque version : une longue durée ne sert donc jamais une ancienne interface. La page elle-même, `robots.txt` et l'icône sont envoyés avec `Cache-Control: no-cache`, pour qu'une mise à jour parvienne immédiatement aux navigateurs. |

L'interface sert aussi un fichier `robots.txt` qui demande aux moteurs de recherche de ne rien référencer.

## En-têtes de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:MediaTypes` | voir `appsettings.json` | Extensions que le navigateur affiche ou lit directement (galerie, visionneuse, liens publics), avec le type de contenu envoyé. Une valeur remplace celle par défaut, et une valeur vide retire l'extension. Seuls les types image, vidéo et audio sont acceptés, jamais SVG. Sinon, le serveur refuse de démarrer. |
| `Tidhold:SecurityHeaders` | voir `appsettings.json` | En-têtes ajoutés à chaque réponse, une entrée par nom d'en-tête. Une valeur remplace celle par défaut, une valeur vide retire l'en-tête, et un nouveau nom ajoute un en-tête. |

Les valeurs par défaut empêchent aussi d'autres sites de charger les fichiers de Tidhold (`Cross-Origin-Resource-Policy`).
Elles désactivent les fonctions du navigateur dont Tidhold ne se sert pas, comme la caméra ou la localisation
(`Permissions-Policy`), mais laissent les clés d'accès autorisées. Toute réponse sous `/api` porte en plus
`Cache-Control: no-store`, indépendamment de ce réglage, car elle contient des données privées. La
`Content-Security-Policy` par défaut n'autorise rien qui vienne d'une autre origine. Si vous l'assouplissez, un script
injecté dans une page pourra contacter d'autres sites.

## HSTS

Cet en-tête est envoyé sur les réponses HTTPS, sauf dans l'environnement `Development`.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Hsts:MaxAge` | `365.00:00:00` | Durée pendant laquelle les navigateurs refusent le HTTP simple pour le domaine. |
| `Tidhold:Hsts:IncludeSubDomains` | `false` | Étend la règle à tous les sous-domaines. Ne l'activez que si tous servent du HTTPS. |
| `Tidhold:Hsts:Preload` | `false` | Permet d'inscrire le domaine dans la liste de préchargement des navigateurs. Cette inscription est difficile à annuler. |

## Outil de gestion des versions

`tidholdctl` installe, vérifie et annule les versions (ADR 0012). Il lit ses réglages dans cet ordre :

1. `tidholdctl.json`, à côté de l'outil ;
2. le fichier désigné par la variable d'environnement `TIDHOLDCTL_SETTINGS`, soit `/etc/tidhold/tidholdctl.json` avec
   les scripts fournis ;
3. les variables d'environnement.

Si une valeur manque ou n'est pas valide, l'outil s'arrête avec le code de sortie 2 et un message qui nomme le réglage.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Releases:InstallDirectory` | `/opt/tidhold` | Dossier qui contient `releases/`, `current-release`, `previous-release` et `bin/`. Le script `bin/tidholdctl` lui donne l'emplacement de sa propre installation. |
| `Tidhold:Releases:ServerAddress` | `http://127.0.0.1:5000` | Adresse à laquelle l'outil contacte le serveur pour les contrôles de santé et les tests de fumée, quand `ServerSettingsFile` ne fournit pas de `Urls`. |
| `Tidhold:Releases:ServerSettingsFile` | `/etc/tidhold/tidhold.json` | Fichier de réglages du serveur. L'outil contrôle le serveur à la première adresse de son `Urls`. Une adresse qui écoute sur toutes les interfaces (`0.0.0.0`, `*`, `+`, `[::]`) est contactée par l'adresse de bouclage. Si `Urls` n'est pas une adresse http ou https, l'outil s'arrête. |
| `Tidhold:Releases:RestartCommand` | `["/usr/bin/systemctl", "restart", "tidhold"]` | Programme, avec son chemin complet, et arguments qui redémarrent le service après un changement de version. Ils sont exécutés sans shell. |
| `Tidhold:Releases:StopCommand` | `["/usr/bin/systemctl", "stop", "tidhold"]` | Programme, avec son chemin complet, et arguments qui arrêtent le service avant une restauration de la base. |
| `Tidhold:Releases:StartCommand` | `["/usr/bin/systemctl", "start", "tidhold"]` | Programme, avec son chemin complet, et arguments qui démarrent le service après une restauration de la base. |
| `Tidhold:Releases:CommandTimeout` | `00:01:00` | Temps d'attente maximal d'une commande du service. Au-delà, la commande est arrêtée et l'opération échoue. |
| `Tidhold:Releases:ReadyTimeout` | `00:01:00` | Temps d'attente maximal d'une réponse 200 de `/health/ready` après un redémarrage. La migration de la base a lieu pendant cette attente. |
| `Tidhold:Releases:ReadyPollInterval` | `00:00:01` | Pause entre deux appels à `/health/ready`. |
| `Tidhold:Releases:RequestTimeout` | `00:00:10` | Temps d'attente maximal d'une réponse HTTP pendant les contrôles. |
| `Tidhold:Releases:ReleasesToKeep` | `3` | Nombre d'anciennes versions que `prune` conserve, en plus de la version courante et de la précédente. |
| `Tidhold:Releases:MaximumArchiveSize` | `1073741824` (1 Gio) | Taille maximale, en octets, d'une archive que `update` accepte de copier. Une archive de version pèse environ 100 Mo. Cette limite empêche un fichier du dossier de téléchargement de remplir le disque. |
| `Tidhold:Releases:DatabaseFile` | `/var/lib/tidhold/tidhold.db` | Base que `rollback --restore-database` remplace. Elle doit correspondre au dossier de données et au nom de fichier de la base du serveur. |
| `Tidhold:Releases:BackupDirectory` | `/var/lib/tidhold/backups` | Dossier où le serveur écrit ses sauvegardes avant une migration. `rollback --restore-database` les y lit. |
| `Tidhold:Releases:SigningKeyFile` | `/etc/tidhold/release-signing.pub` | Clé publique qui doit avoir signé `SHA256SUMS.txt`. `update` refuse toute autre version. Le script d'installation écrit cette clé à partir de la première archive et ne la remplace jamais. |
| `Tidhold:Releases:AllowedNetworksClearFile` | `/var/lib/tidhold/clear-allowed-networks` | Demande écrite par `allowed-networks clear` avant le redémarrage du serveur. Elle doit correspondre au dossier de données du serveur et à `Tidhold:AllowedNetworks:ClearRequestFile`. |
| `Tidhold:Releases:LockdownRequestFile` | `/var/lib/tidhold/lockdown` | Demande écrite par `lockdown` avant le redémarrage du serveur. Elle doit correspondre au dossier de données du serveur et à `Tidhold:Emergency:LockdownRequestFile`. |
| `Tidhold:Releases:AdministratorRecoveryRequestFile` | `/var/lib/tidhold/recover-administrator` | Demande écrite par `recover-admin` avant le redémarrage du serveur. Elle doit correspondre au dossier de données du serveur et à `Tidhold:Emergency:AdministratorRecoveryRequestFile`. |
| `Tidhold:Releases:RecoveryLinkLifetime` | `00:30:00` | Durée de validité du lien de `recover-admin`, à partir du lancement de la commande. Supérieure à zéro, et d'un jour au plus, qui est la valeur par défaut de `Tidhold:Emergency:MaximumRecoveryLinkLifetime`. |
| `Tidhold:Releases:PublicAddress` | vide | Adresse à laquelle on ouvre Tidhold, par exemple `https://cloud.example.org`. `recover-admin` l'affiche devant son lien. Si le réglage est vide, la commande affiche le lien seul et vous ajoutez l'adresse vous-même. |

## Sauvegardes

`tidholdctl backup` copie la base de données, les fichiers de chaque emplacement de stockage, les clés de session et les
réglages dans un dossier de sauvegarde, vérifie la copie, puis supprime les plus anciennes (ADR 0050,
[Sauvegardes](operations/backups.fr.md)). Ces réglages se trouvent dans les mêmes fichiers que ceux de l'outil de
gestion des versions. Seules les commandes `backup`, `backup --list`, `backup --enable`, `backup --disable` et
`restore` les vérifient.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Backups:Destination` | vide | Dossier des copies, de préférence sur un autre disque, par exemple `/mnt/backup/tidhold`. Il doit appartenir au compte `tidhold`. Laissé vide, il désactive les sauvegardes. Chemin complet, sans espace, guillemet, barre oblique inverse ni signe `%`, car `backup --enable` l'écrit dans un fichier systemd. Il ne doit chevaucher ni le dossier de données, ni les clés, ni les réglages, ni un emplacement de stockage. |
| `Tidhold:Backups:CopiesToKeep` | `7` | Nombre de copies vérifiées conservées dans la destination. Les plus anciennes sont supprimées après chaque nouvelle copie vérifiée. Une copie dont la vérification échoue n'en supprime aucune. Au moins 1. |
| `Tidhold:Backups:CheckSampleSize` | `20` | Nombre de fichiers copiés, tirés au hasard, dont l'empreinte SHA-256 est comparée à celle de la source après chaque copie. Avec 0, seule la base de données est vérifiée. |
| `Tidhold:Backups:Schedule` | `*-*-* 03:30:00` | Moment où le minuteur lance la sauvegarde, au format des événements calendaires de systemd (`daily`, `Mon..Fri 02:00`). `backup --enable` l'écrit dans le minuteur. Relancez cette commande après chaque modification. |
| `Tidhold:Backups:KeysDirectory` | `/var/lib/tidhold/keys` | Clés de session (Data Protection). Doit correspondre à `Tidhold:DataProtection:KeysDirectory`. Sans elles, les sessions et les seconds facteurs enregistrés avant une restauration deviennent illisibles. |
| `Tidhold:Backups:SettingsPaths` | `["/etc/tidhold", "/etc/systemd/system/tidhold.service.d"]` | Fichiers et dossiers de réglages copiés sous `settings/` dans chaque copie. Une restauration n'y touche pas : ils servent à remonter un nouveau serveur. Un chemin absent est ignoré. |
| `Tidhold:Backups:ServiceAccountCommand` | `["/usr/sbin/runuser", "-u", "tidhold", "--"]` | Programme et arguments par lesquels `backup` et `restore`, lancés par root, poursuivent leur travail sous le compte `tidhold`. Les copies et les fichiers restaurés appartiennent ainsi à ce compte, et un lien placé dans les données ne peut jamais faire écrire root ailleurs. |
| `Tidhold:Backups:SystemdDirectory` | `/etc/systemd/system` | Dossier où `backup --enable` écrit les fichiers complémentaires de `tidhold-backup.timer` (planification) et de `tidhold-backup.service` (destination). |
| `Tidhold:Backups:SystemctlPath` | `/usr/bin/systemctl` | Chemin complet de `systemctl`, lancé par `backup --enable` et `backup --disable`. |

## Import depuis Nextcloud

`tidholdctl import-nextcloud` lit un compte Nextcloud avec l'un de ses mots de passe d'application, demande au serveur de
créer le compte Tidhold et d'importer ses agendas et carnets d'adresses, puis copie ses fichiers sous le compte du service.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Migration:NextcloudImportRequestFile` | `/var/lib/tidhold/import-nextcloud` | Demande écrite par `import-nextcloud` avant le redémarrage du serveur. Elle doit correspondre au dossier de données du serveur et à `Tidhold:Migration:NextcloudImportRequestFile`. Le compte rendu du serveur est lu à côté, avec l'extension `.result`. |
| `Tidhold:Migration:MaximumRequestBytes` | `67108864` (64 Mio) | Taille maximale, en octets, de la demande, agendas et carnets d'adresses compris. La même que sur le serveur. Un agenda ou un carnet qui la dépasserait est laissé de côté, et son nom est affiché. |
| `Tidhold:Migration:InvitationLinkLifetime` | `7.00:00:00` | Durée de validité du lien d'invitation d'un nouveau compte. Supérieure à zéro, et pas plus longue que `Tidhold:Accounts:InvitationLifetime` sur le serveur, qui refuse un lien plus long. |
| `Tidhold:Migration:RequestTimeout` | `00:02:00` | Attente maximale avant que Nextcloud commence à répondre à un appel. Un téléchargement continue ensuite tant que des données arrivent. |
| `Tidhold:Migration:MaximumListingBytes` | `16777216` (16 Mio) | Taille maximale, en octets, d'une réponse de Nextcloud à une liste : le compte, ses agendas et carnets d'adresses, ou un dossier. Une réponse plus grosse arrête l'import. Supérieure à zéro. |
| `Tidhold:Migration:MaximumFolderDepth` | `64` | Profondeur maximale des dossiers copiés sous le dossier personnel. Les dossiers plus profonds sont signalés comme ignorés. Supérieure à zéro. |
