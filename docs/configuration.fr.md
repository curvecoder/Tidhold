# Référence de la configuration

Toute valeur qu'un administrateur peut avoir à changer est un réglage. Tidhold les lit, par priorité croissante, dans :

1. `appsettings.json` à côté de l'exécutable, qui liste chaque réglage avec sa valeur par défaut ;
2. `appsettings.<Environnement>.json`, s'il existe ;
3. le fichier nommé par la variable d'environnement `TIDHOLD_SETTINGS`, hors des versions pour que les mises à jour le conservent (`/etc/tidhold/tidhold.json` avec le service fourni). Le serveur ne démarre pas si la variable nomme un fichier absent ;
4. les variables d'environnement, avec `__` à la place de `:` (par exemple `Tidhold__Storage__DataDirectory=/var/lib/tidhold`) ;
5. les arguments de la ligne de commande (`--Tidhold:Storage:DataDirectory=/var/lib/tidhold`).

Tidhold vérifie les réglages au démarrage. Une valeur absente ou invalide arrête le démarrage avec un message qui nomme le réglage.

Les durées s'écrivent au format `[j.]hh:mm:ss` : `00:01:00` vaut une minute, `365.00:00:00` vaut 365 jours.

## Stockage

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Storage:DataDirectory` | aucun, obligatoire | Dossier où Tidhold garde ses données. Créé au démarrage s'il manque. Le démarrage s'arrête s'il n'est pas accessible en écriture. |
| `Tidhold:Storage:MinimumFreeSpaceMegabytes` | `1024` | Sous cet espace libre sur le disque du dossier de données, `/health/ready` indique `Degraded`. `0` désactive l'alerte. |

## Base de données

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Database:FileName` | `tidhold.db` | Fichier de la base SQLite dans le dossier de données. Un nom seul, sans dossier. Si le fichier disparaît pendant que le serveur tourne, `/health/ready` répond `Unhealthy` et aucune base vide n'est créée à sa place. |
| `Tidhold:Database:BackupDirectory` | `backups` dans le dossier de données | Dossier où la base est copiée avant qu'une mise à jour change son schéma. Le placer sur un autre disque permet de survivre à la perte du disque de données. |
| `Tidhold:Database:BackupsToKeep` | `10` | Nombre de copies gardées. Les plus anciennes sont supprimées après chaque nouvelle copie. Au moins `1`, puisque la copie est ce qui permet le retour arrière. |

## Comptes

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Accounts:PasswordMinimumLength` | `12` | Longueur minimale d'un mot de passe. Aucune règle sur les chiffres ou symboles : la longueur protège mieux. Au moins `8`. |
| `Tidhold:Accounts:PasswordMaximumLength` | `1024` | Longueur maximale d'un mot de passe, qui borne le temps passé à hacher une requête hostile. Ne peut pas être inférieure à `PasswordMinimumLength`. |
| `Tidhold:Accounts:UserNameMaximumLength` | `64` | Longueur maximale d'un nom d'utilisateur, de `1` à `256`. |
| `Tidhold:Accounts:DisplayNameMaximumLength` | `100` | Longueur maximale d'un nom affiché. |
| `Tidhold:Accounts:RequestBodyLimit` | `16384` | Taille maximale, en octets, du corps des requêtes de connexion, d'installation et de compte. Une requête plus grosse reçoit `413`. Au moins `1024`. |
| `Tidhold:Accounts:SessionLifetime` | `14.00:00:00` | Une session se termine après ce délai sans aucune requête. Chaque requête la prolonge. |
| `Tidhold:Accounts:SessionValidationInterval` | `00:01:00` | Fréquence à laquelle une session est vérifiée auprès de son compte, pour qu'un changement de mot de passe ou « déconnecter partout » ferme les autres sessions dans ce délai. `00:00:00` vérifie chaque requête. Cinq minutes au plus, pour qu'une session d'administrateur volée ne puisse pas l'allonger et survivre à « déconnecter partout ». Une session antérieure à un verrouillage ou à la récupération de son compte est vérifiée dès sa requête suivante, quelle que soit cette valeur (ADR 0040). |
| `Tidhold:Accounts:CookieNamePrefix` | `__Host-tidhold` | Début du nom des cookies. Deux instances sur le même nom d'hôte (ports différents) doivent avoir des préfixes différents. Lettres, chiffres, `-` et `_` seulement. Garder `__Host-` pour que les navigateurs imposent des cookies sécurisés. |
| `Tidhold:Accounts:AuthenticatorIssuer` | `Tidhold` | Nom que l'application d'authentification affiche à côté du compte. |
| `Tidhold:Accounts:RecoveryCodeCount` | `10` | Codes de secours à usage unique donnés à l'activation de l'application d'authentification ou au renouvellement des codes. |
| `Tidhold:Accounts:SecondFactorTimeout` | `00:05:00` | Délai entre le mot de passe et le code d'une connexion. Passé ce délai, le mot de passe est redemandé. |
| `Tidhold:Accounts:InvitationLifetime` | `7.00:00:00` | Durée de validité du lien qui permet à un nouvel utilisateur de choisir son premier mot de passe. |
| `Tidhold:Accounts:ResetLinkLifetime` | `1.00:00:00` | Durée de validité d'un lien de réinitialisation du mot de passe. Émettre un nouveau lien annule le précédent. |
| `Tidhold:Accounts:SetupCodeFile` | `setup-code` dans le dossier de données | Tant qu'aucun compte n'existe, le serveur écrit ici le code exigé pour créer le premier administrateur, ainsi que dans son journal. Le fichier est supprimé dès que l'administrateur existe. |

## Administration

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Administration:AllowedNetworks` | vide | Réseaux au format CIDR, par exemple `192.168.1.0/24`, depuis lesquels l'administration répond. Renseignée, cette liste l'emporte sur celle de l'onglet **Réseaux autorisés**, qui s'affiche alors en lecture seule. Vide, c'est l'onglet qui décide, et un onglet vide laisse passer tous les réseaux. L'adresse vérifiée est celle du client après les proxys de confiance (voir [Reverse proxy](#reverse-proxy)). L'administration exige en plus un administrateur connecté avec deux facteurs, quel que soit ce réglage. |
| `Tidhold:ApiDocument:Enabled` | `false` | Publie le document OpenAPI du serveur à l'adresse `/api/admin/openapi.json`, derrière les mêmes contrôles que l'administration. Destiné aux instances de test, où la [suite de tests de sécurité](operations/security-tests.fr.md) l'active. À laisser désactivé en production. |

Avec la liste vide par défaut, l'administration est accessible depuis Internet et protégée uniquement par les deux facteurs de l'administrateur. Derrière un reverse proxy, ce réglage ne fonctionne qu'une fois le proxy déclaré dans les réglages [Reverse proxy](#reverse-proxy) : sinon toutes les requêtes semblent venir de l'adresse du proxy, en général dans un réseau privé, et la restriction laisse passer tout le monde.

## Liste de blocage

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:BlockList:MaximumEntries` | `10000` | Nombre de réseaux que la liste de blocage peut contenir. Les administrateurs les ajoutent depuis l'écran d'administration. La liste est gardée en mémoire et vérifiée avant tout autre traitement d'une requête. Les entrées expirées sont supprimées à l'ajout d'une nouvelle. |
| `Tidhold:BlockList:MaximumDuration` | `365.00:00:00` | Durée maximale qu'un administrateur peut donner à un blocage. Un blocage sans durée dure jusqu'à son retrait. |
| `Tidhold:BlockList:PurgeInterval` | `01:00:00` | Intervalle entre deux suppressions des entrées expirées, bannissements automatiques compris. Une minute au moins. |

## Bannissements automatiques

Une adresse bloquée à plusieurs reprises par la [protection de la connexion](#protection-de-la-connexion) entre d'elle-même
dans la liste de blocage, pour un temps. Elle apparaît dans **Administration > Réseaux bloqués**, marquée comme
automatique, avec le nombre de blocages qui l'y ont menée. Un administrateur la retire comme n'importe quelle autre
entrée. Chaque bannissement écrit un événement `address-banned` dans le journal de sécurité et prévient tous les
administrateurs dans leur fil d'activité.

Tidhold ne bannit jamais l'adresse de bouclage, un proxy déclaré (voir [Reverse proxy](#reverse-proxy)), ni une adresse
comprise dans l'une des listes de réseaux autorisés. L'adresse comptée est celle du client après les proxys de
confiance. Ces réglages s'appliquent aussitôt.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:AutoBan:Enabled` | `true` | Bannit de lui-même une adresse bloquée à plusieurs reprises. |
| `Tidhold:AutoBan:LockoutsBeforeBan` | `3` | Nombre de blocages d'une adresse, dans la fenêtre `Window`, qui la font bannir. Une adresse IPv6 est comptée avec son réseau, comme le fait la protection des connexions. Au moins 1. |
| `Tidhold:AutoBan:Window` | `1.00:00:00` | Durée pendant laquelle les blocages doivent survenir. Le décompte est gardé en mémoire et repart de zéro au redémarrage. |
| `Tidhold:AutoBan:Duration` | `30.00:00:00` | Durée d'un bannissement automatique. Le bannissement est enregistré dans la base et survit au redémarrage. |
| `Tidhold:AutoBan:TrackedAddresses` | `10000` | Nombre d'adresses dont les blocages sont gardés en mémoire. Au-delà, l'adresse bloquée il y a le plus longtemps est oubliée. |
| `Tidhold:AutoBan:MaximumEntries` | `2000` | Nombre maximal de bannissements automatiques dans la liste de blocage. Il doit rester inférieur à `Tidhold:BlockList:MaximumEntries`, pour que les administrateurs gardent toujours de la place : un client qui dispose de nombreuses adresses, par exemple tout un /48 IPv6, ne peut pas remplir la liste. Une fois la limite atteinte, le journal de sécurité reçoit un seul événement `automatic-ban-limit-reached`, et plus aucun bannissement n'est ajouté tant que d'autres n'ont pas pris fin ou n'ont pas été levés. |
| `Tidhold:AutoBan:QueueCapacity` | `1000` | Nombre de blocages en attente de décompte. Quand la file est pleine, un blocage n'est pas compté, et l'adresse reste bloquée comme avant. Lu au démarrage. |

## Réseaux autorisés

L'onglet **Administration > Réseaux autorisés** contient deux listes, enregistrées dans la base :

- **Administration** : si elle n'est pas vide, l'administration ne répond qu'à ces réseaux.
  `Tidhold:Administration:AllowedNetworks` l'emporte sur elle quand il est renseigné.
- **Espace connecté** : si elle n'est pas vide, la connexion, l'interface, l'API et WebDAV ne répondent qu'à ces
  réseaux. Les pages des liens publics et des liens de dépôt, sous `/s/`, les contrôles de santé et les fichiers que ces
  pages chargent restent ouverts à tous. La machine du serveur peut aussi ouvrir `/` et `/api/account/security`, que
  `tidholdctl` vérifie après une mise à jour, mais seulement si la requête ne porte aucun en-tête de transfert. Un proxy
  installé sur la même machine sans être déclaré n'en profite donc pas.

Une liste dont une entrée ne peut plus être lue, après une modification faite à la main dans la base, reste fermée à
tous les autres réseaux, et le journal du serveur nomme l'entrée en cause. `tidholdctl allowed-networks clear` la vide.

Pour modifier une liste, l'administrateur saisit de nouveau son mot de passe et son second facteur, comme pour un
réglage sensible. Le changement est écrit dans le journal de sécurité sous l'événement `allowed-networks-changed` et
apparaît dans le fil d'activité des autres administrateurs. Une liste qui ne contiendrait pas l'adresse de
l'administrateur est refusée. Un administrateur qui n'a plus accès depuis une nouvelle adresse lance
`tidholdctl allowed-networks clear` sur le serveur (voir [Outil de gestion des versions](#outil-de-gestion-des-versions)).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:AllowedNetworks:MaximumEntries` | `100` | Nombre maximal de réseaux dans une liste. Au moins 1. |
| `Tidhold:AllowedNetworks:ClearRequestFile` | `clear-allowed-networks` | Fichier écrit par `tidholdctl allowed-networks clear`. À son démarrage, le serveur vide les listes que le fichier nomme, l'inscrit dans le journal de sécurité, puis supprime le fichier. Un chemin relatif part du dossier de données. |

## Urgence

`tidholdctl lockdown` et `tidholdctl recover-admin` déposent une demande dans le dossier de données, puis redémarrent le
serveur. Celui-ci l'applique au démarrage et la supprime. S'il ne peut pas l'appliquer, par exemple parce que le compte
à récupérer n'existe pas, il la renomme avec l'extension `.refused` et explique pourquoi dans son journal. Sous Linux, il
refuse aussi une demande qui est un lien, qui n'appartient pas à root, ou que son groupe ou d'autres comptes peuvent
modifier. La demande de `tidholdctl allowed-networks clear` est soumise à la même règle. Voir
[Si le serveur a été compromis](operations/emergency.fr.md).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Emergency:LockdownRequestFile` | `lockdown` | Nom du fichier que `tidholdctl lockdown` dépose dans le dossier de données. Il contient `start` ou `lift`. Un nom de fichier seul, sans dossier. |
| `Tidhold:Emergency:AdministratorRecoveryRequestFile` | `recover-administrator` | Nom du fichier que `tidholdctl recover-admin` dépose dans le dossier de données. Il nomme le compte et contient l'empreinte du lien et sa date de fin. Un nom de fichier seul, sans dossier. |
| `Tidhold:Emergency:MaximumRecoveryLinkLifetime` | `1.00:00:00` (un jour) | Durée maximale pendant laquelle un lien de récupération peut encore servir quand le serveur lit sa demande. Un lien plus long est refusé. Plus longue que zéro. |

## Fichiers

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Files:PortableNames` | `true` | Refuse les noms de fichiers et de dossiers que Windows ou un partage SMB refuseraient (`< > : " \| ? *`, un point ou une espace final, les noms de périphériques comme `CON`), pour que les données puissent passer sur n'importe quel disque. Sous Windows, les deux-points restent refusés même à `false`. |
| `Tidhold:Files:MaximumPathLength` | `1024` | Longueur maximale d'un chemin dans un dossier personnel, en caractères, entre 1 et 32767. Chaque nom est en outre limité à 255 octets. |
| `Tidhold:Files:MaximumUploadBytes` | `10737418240` | Taille maximale d'un fichier envoyé, en octets (10 Gio par défaut). Nginx Proxy Manager doit aussi accepter des corps de cette taille (`client_max_body_size`). |
| `Tidhold:Files:TransferBufferBytes` | `81920` | Tampon qui fait passer un envoi du réseau au disque, entre 4096 et 4194304 octets. Chaque envoi en cours en occupe un. |
| `Tidhold:Files:FlushToDiskBytes` | `8388608` | Pendant la réception d'un envoi, le serveur attend que le disque ait écrit chaque tranche de ce nombre d'octets (8 Mio) avant de lire la suite. Sans cette attente, un réseau plus rapide que le disque remplit la mémoire de données en attente d'écriture, et le système arrête un serveur qui a peu de mémoire. Entre 65536 et 1073741824. |
| `Tidhold:Files:FreeSpaceCheckBytes` | `67108864` | Pendant la réception d'un envoi, l'espace libre de son disque est relu après chaque tranche de ce nombre d'octets (64 Mio). Un envoi qui laisserait moins que `Tidhold:Storage:MinimumFreeSpaceMegabytes` s'arrête avec une erreur 507. |
| `Tidhold:Files:MaximumConcurrentUploadsPerUser` | `4` | Nombre d'envois qu'un utilisateur peut faire en même temps. Au-delà, la réponse est 429. |
| `Tidhold:Files:MaximumListingEntries` | `10000` | Nombre maximal d'éléments renvoyés pour un dossier, dossiers d'abord puis par nom. La liste signale quand il y en a davantage. |
| `Tidhold:Files:DefaultLocationFolder` | `files` | Dossier du premier emplacement de stockage, créé à la première utilisation. Un chemin relatif part de `Tidhold:Storage:DataDirectory`. Doit désigner un dossier situé dans le dossier de données. Utilisé seulement tant qu'aucun emplacement n'existe. |
| `Tidhold:Files:DefaultLocationName` | `Default` | Nom affiché du premier emplacement de stockage. |
| `Tidhold:Files:LocationNameMaximumLength` | `64` | Longueur maximale du nom d'un emplacement de stockage, entre 1 et 64. |
| `Tidhold:Files:HomeArchiveName` | `Files` | Nom de l'archive quand un utilisateur télécharge tout son dossier personnel, sans `.zip`. L'archive de tout autre dossier prend le nom du dossier. |
| `Tidhold:Files:ArchiveCompressionLevel` | `Fastest` | Compression des archives de dossiers : `Fastest`, `Optimal`, `SmallestSize` ou `NoCompression`. Les photos et vidéos sont déjà compressées : `Fastest` donne presque la même taille pour peu de temps de calcul. |

## Corbeille

Un fichier ou un dossier supprimé va dans la corbeille de son propriétaire, dans un dossier `trash` de l'emplacement de stockage qui le contenait (ADR 0019). Ce qu'un utilisateur d'un partage supprime va dans la corbeille du propriétaire du partage.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Trash:RetentionDays` | `30` | Nombre de jours pendant lesquels un élément supprimé reste dans la corbeille avant d'être supprimé définitivement, entre 1 et 3650. La corbeille occupe de la place sur le disque jusque-là. |
| `Tidhold:Trash:PurgeInterval` | `01:00:00` | Délai entre deux passages qui suppriment les éléments expirés. Au moins une minute. |
| `Tidhold:Trash:MaximumListedItems` | `1000` | Nombre maximal d'éléments listés par la corbeille, du plus récent au plus ancien, entre 1 et 100000. Vider la corbeille les supprime tous, par lots de cette taille. |
| `Tidhold:Trash:PurgeBatchSize` | `500` | Nombre d'éléments expirés qu'un passage de la purge lit dans la base à la fois, entre 1 et 100000. |

## Recherche

Le champ de recherche de la barre du haut trouve les fichiers et dossiers dont le nom contient le texte, sans tenir compte de la casse, dans l'espace de l'utilisateur et dans les dossiers partagés avec lui (ADR 0030). Les liens ne sont pas suivis. La recherche lit le disque à chaque demande. Les limites empêchent une recherche de l'occuper trop longtemps.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Search:MinimumQueryLength` | `2` | Nombre minimal de caractères recherchés, entre 1 et 255. |
| `Tidhold:Search:MaximumQueryLength` | `255` | Nombre maximal de caractères recherchés, entre le minimum et 255. |
| `Tidhold:Search:MaximumResults` | `200` | Nombre maximal de résultats renvoyés, entre 1 et 10000. La réponse signale quand il y en avait davantage. |
| `Tidhold:Search:MaximumScannedEntries` | `200000` | Nombre maximal de fichiers et dossiers lus pour une recherche, entre 1 et 10000000. La réponse signale quand la recherche s'est arrêtée avant la fin. |

## Versions

Quand un fichier est remplacé, par un envoi avec **Replace**, par WebDAV ou par la restauration d'une version, son contenu précédent est gardé comme version dans le dossier de la corbeille de son emplacement de stockage (ADR 0028). Le panneau du fichier liste les versions, les télécharge, les restaure ou les supprime. Une restauration garde aussi le contenu actuel comme version. Les versions suivent un fichier déplacé ou renommé, sont supprimées avec lui, comptent dans l'espace du propriétaire du fichier et sont supprimées par la même purge que la corbeille. Une version qui ne tiendrait pas dans le quota du propriétaire n'est pas gardée : le fichier est remplacé sans version.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Versions:Enabled` | `true` | Indique si le remplacement d'un fichier garde son contenu précédent. Les versions déjà gardées restent jusqu'à leur expiration. |
| `Tidhold:Versions:RetentionDays` | `30` | Nombre de jours pendant lesquels une version est gardée, entre 1 et 3650. |
| `Tidhold:Versions:MaximumPerFile` | `10` | Nombre maximal de versions gardées pour un fichier, entre 1 et 1000. La plus ancienne part quand une nouvelle est gardée. |

## Quotas

Un administrateur peut limiter l'espace de chaque compte (ADR 0021). L'espace utilisé par un compte comprend son dossier personnel, sa corbeille et les versions de ses fichiers. Les fichiers envoyés dans un partage comptent pour le propriétaire du partage. Un envoi qui dépasserait la limite est refusé avec `507`. L'administration fixe une limite par compte, qui remplace celle par défaut : un nombre d'octets, ou 0 pour aucune limite.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Quotas:DefaultBytes` | `0` | Limite en octets des comptes qui n'en ont pas de propre. 0 signifie aucune limite. Ne peut pas être négative. |
| `Tidhold:Quotas:UsageCacheDuration` | `00:05:00` | Durée pendant laquelle l'espace mesuré d'un compte est réutilisé avant de parcourir à nouveau son dossier personnel. Les envois augmentent la valeur gardée et la suppression définitive d'éléments de la corbeille l'efface, si bien que la vérification suivante mesure à nouveau. Les fichiers ajoutés sur le disque en dehors de Tidhold sont comptés une fois ce délai passé. 0 mesure à chaque envoi. |

## Déplacement des dossiers personnels

Un administrateur peut déplacer le dossier personnel d'un utilisateur vers un autre emplacement de stockage (ADR 0013). Le dossier est en lecture seule pendant le déplacement. La cible doit garder `Tidhold:Storage:MinimumFreeSpaceMegabytes` libres une fois le dossier copié.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:HomeMoves:CopyBufferBytes` | `1048576` | Tampon qui sert à copier chaque fichier puis à le relire pour le contrôle SHA-256, entre 4096 et 4194304 octets. Un seul déplacement tourne à la fois, donc un seul tampon est utilisé. |
| `Tidhold:HomeMoves:MaximumPasses` | `3` | Nombre de copies du dossier avant que le déplacement abandonne : après la première copie, les fichiers modifiés entre-temps (par une écriture commencée avant le déplacement) sont recopiés, jusqu'à ce que rien n'ait changé. Au moins 1. |
| `Tidhold:HomeMoves:ProgressSaveInterval` | `00:00:02` | Délai minimal entre deux enregistrements du nombre d'octets copiés, affiché par l'écran d'administration. Supérieur à zéro. |
| `Tidhold:HomeMoves:MaximumListedMoves` | `50` | Nombre maximal de déplacements listés par l'administration, du plus récent au plus ancien, entre 1 et 1000. |

## Partages

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Shares:DirectoryQueryMinimumLength` | `2` | Nombre minimal de caractères à saisir pour chercher des personnes et des groupes avec qui partager, pour qu'une requête ne puisse pas lister tous les comptes. |
| `Tidhold:Shares:DirectoryQueryMaximumLength` | `64` | Longueur maximale du texte cherché. Au moins égale à `DirectoryQueryMinimumLength`. |
| `Tidhold:Shares:DirectorySearchLimit` | `30` | Recherches dans l'annuaire permises à un utilisateur par `DirectorySearchWindow`. Au-delà, réponse 429. Au moins 1. |
| `Tidhold:Shares:DirectorySearchWindow` | `00:01:00` | Fenêtre sur laquelle `DirectorySearchLimit` est compté. Supérieure à zéro. |
| `Tidhold:Shares:DirectoryMaximumResults` | `20` | Nombre maximal de comptes, et de groupes, renvoyés par une recherche, entre 1 et 1000. Les comptes désactivés et la personne qui cherche ne sont jamais renvoyés. |

## Liens publics

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:PublicLinks:DefaultLifetime` | `7.00:00:00` | Expiration proposée par l'interface pour un nouveau lien. Au moins un jour et au plus `MaximumLifetime`. |
| `Tidhold:PublicLinks:MaximumLifetime` | `90.00:00:00` | Durée maximale de validité d'un lien public. Son créateur choisit une expiration dans cette limite. Supérieure à zéro. |
| `Tidhold:PublicLinks:PasswordMinimumLength` | `8` | Longueur minimale du mot de passe d'un lien, au moins 1. |
| `Tidhold:PublicLinks:PasswordMaximumLength` | `128` | Longueur maximale du mot de passe d'un lien, au moins `PasswordMinimumLength`. |
| `Tidhold:PublicLinks:MaximumDownloadLimit` | `100000` | Limite de téléchargements la plus haute qu'un lien peut porter, au moins 1. |
| `Tidhold:PublicLinks:MaximumLinksPerUser` | `500` | Liens qu'un utilisateur peut avoir en même temps, hors liens expirés. Au moins 1. |
| `Tidhold:PublicLinks:UnlockLifetime` | `01:00:00` | Durée pendant laquelle un mot de passe de lien correct garde le lien ouvert dans le navigateur du visiteur. Supérieure à zéro. |
| `Tidhold:PublicLinks:RobotsTag` | `noindex, nofollow` | Valeur de l'en-tête `X-Robots-Tag` des pages de lien, pour que les moteurs de recherche ne les listent pas. |
| `Tidhold:PublicLinks:UnlockMaxFailures` | `10` | Mauvais mots de passe sur un même lien, toutes adresses confondues, avant que le lien refuse les mots de passe pendant `UnlockLockoutDuration`. Au moins 1. |
| `Tidhold:PublicLinks:UnlockLockoutDuration` | `00:15:00` | Durée pendant laquelle un lien refuse les mots de passe après `UnlockMaxFailures`. Les échecs plus anciens sont oubliés. Supérieure à zéro. |
| `Tidhold:PublicLinks:TrackedLinks` | `10000` | Liens dont les échecs de mot de passe sont comptés en même temps en mémoire. Au-delà, un nouveau lien n'est compté que lorsque d'autres redeviennent calmes. Au moins 1. |
| `Tidhold:PublicLinks:MaximumDropMegabytes` | `10240` | Quantité maximale, en mégaoctets, qu'un lien de dépôt peut recevoir au total. C'est aussi celle d'un lien de dépôt créé sans quantité. Au moins 1. |
| `Tidhold:PublicLinks:MaximumDropFiles` | `100` | Nombre de fichiers qu'un visiteur peut envoyer à la fois par un lien de dépôt. Au moins 1. |
| `Tidhold:PublicLinks:MaximumDropFilesPerLink` | `1000` | Nombre total de fichiers qu'un lien de dépôt peut recevoir, quelle que soit leur taille. Au moins `MaximumDropFiles`. |
| `Tidhold:PublicLinks:MaximumConcurrentDropsPerLink` | `2` | Nombre d'envois qu'un lien de dépôt reçoit en même temps. Les visiteurs n'utilisent jamais les créneaux d'envoi du propriétaire. Au moins 1. |
| `Tidhold:PublicLinks:UnlockFormMaximumBytes` | `4096` | Taille maximale, en octets, du formulaire de mot de passe envoyé par un visiteur. Au moins 64. |

## Miniatures

Miniatures des images, faites avec libvips (ADR 0011).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Thumbnails:Size` | `256` | Plus grande largeur et hauteur d'une miniature, en pixels. Les images plus petites ne sont pas agrandies. De 16 à 2048. |
| `Tidhold:Thumbnails:Quality` | `75` | Qualité WebP des miniatures, de 1 à 100. |
| `Tidhold:Thumbnails:Extensions` | `.jpg`, `.jpeg`, `.png`, `.webp`, `.gif`, `.tif`, `.tiff`, `.avif` | Extensions de nom de fichier pour lesquelles l'interface demande une miniature. Les autres fichiers gardent leur icône. Chacune commence par un point. |
| `Tidhold:Thumbnails:Loaders` | `VipsForeignLoadJpegSource`, `VipsForeignLoadPngSource`, `VipsForeignLoadWebpSource`, `VipsForeignLoadNsgifSource`, `VipsForeignLoadTiffSource`, `VipsForeignLoadHeifSource` | Chargeurs libvips autorisés à lire une source. libvips choisit le chargeur d'après le contenu, quel que soit le nom : un fichier dont le chargeur n'est pas listé n'a pas de miniature. |
| `Tidhold:Thumbnails:SourceMaximumBytes` | `104857600` (100 Mio) | Plus gros fichier source lu pour une miniature, en octets. |
| `Tidhold:Thumbnails:MaximumPixels` | `40000000` | Plus grande image source lue pour une miniature, en pixels (largeur fois hauteur), vérifiée avant le décodage. Les JPEG progressifs, les PNG entrelacés et certains TIFF sont décodés en entier, environ 3 octets par pixel : ce réglage borne la mémoire d'une miniature (environ 120 Mo par défaut). |
| `Tidhold:Thumbnails:MaximumConcurrent` | `1` | Miniatures faites en même temps. Chacune coûte quelques Mo de mémoire. Au moins 1. |
| `Tidhold:Thumbnails:MaximumWaiting` | `64` | Requêtes qui peuvent attendre une miniature. Au-delà, le serveur répond 503 et le fichier garde son icône. Au moins 0. |
| `Tidhold:Thumbnails:BusyRetryAfter` | `00:00:05` | Délai d'attente demandé au client (Retry-After) quand toutes les places de miniature sont prises. |
| `Tidhold:Thumbnails:LibvipsThreads` | `1` | Threads utilisés par libvips pour une image. Davantage va plus vite et consomme plus de mémoire. |
| `Tidhold:Thumbnails:SandboxCommand` | vide | Chemin complet d'un programme qui lance le processus des miniatures dans un bac à sable, comme `/usr/local/bin/tidhold-thumbnail` (bubblewrap, réglé par `get-tidhold.sh` quand le serveur peut créer des bacs à sable). Il reçoit le programme du serveur et ses arguments, le dossier de travail en dernier. Vide lance le processus des miniatures directement, toujours à part du serveur. Le serveur ne démarre pas quand le chemin ne désigne aucun fichier. |
| `Tidhold:Thumbnails:Timeout` | `00:00:30` | Temps que peut prendre le processus des miniatures pour une image. Au-delà, il est arrêté et le fichier garde son icône. |
| `Tidhold:Thumbnails:OutputMaximumBytes` | `1048576` (1 Mio) | Plus grande miniature gardée du processus des miniatures, en octets. Ce que laisse le processus est traité comme hostile : tout ce qui est plus grand, n'est pas un fichier ordinaire ou n'est pas une image WebP est refusé, et le fichier garde son icône. |
| `Tidhold:Thumbnails:CacheMaximumBytes` | `1073741824` (1 Gio) | Taille à laquelle le cache des miniatures est ramené, les plus anciennes d'abord, en octets. |
| `Tidhold:Thumbnails:CacheTrimInterval` | `01:00:00` | Délai entre deux réductions des caches de miniatures et de documents. |

## Aperçus

Aperçus PDF des documents, affichés par la visionneuse PDF du navigateur (ADR 0011). Les documents bureautiques demandent
LibreOffice. Voir le [guide des aperçus](operations/previews.fr.md).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Previews:PdfExtensions` | `.pdf` | Extensions des fichiers affichés tels quels, après vérification qu'ils commencent comme un PDF. Chacune commence par un point. |
| `Tidhold:Previews:ConvertedExtensions` | `.doc`, `.docx`, `.odt`, `.rtf`, `.xls`, `.xlsx`, `.ods`, `.ppt`, `.pptx`, `.odp` | Extensions des documents convertis en PDF par LibreOffice, quand `LibreOfficePath` est renseigné. Chacune commence par un point. |
| `Tidhold:Previews:LibreOfficePath` | vide | Chemin complet du programme LibreOffice (`soffice`), ou d'un script qui l'isole. Vide désactive les conversions. Renseigné, il doit désigner un fichier existant, sinon le serveur ne démarre pas. |
| `Tidhold:Previews:ConversionTimeout` | `00:01:00` | Durée maximale d'une conversion. LibreOffice est alors arrêté et le document n'a pas d'aperçu. |
| `Tidhold:Previews:MaximumConcurrentConversions` | `1` | Conversions menées en même temps. Chaque LibreOffice coûte 100 à 200 Mo de mémoire. Au moins 1. |
| `Tidhold:Previews:MaximumWaiting` | `8` | Requêtes qui peuvent attendre une conversion. Au-delà, le serveur répond 503. Au moins 0. |
| `Tidhold:Previews:BusyRetryAfter` | `00:00:10` | Délai d'attente demandé au client (Retry-After) quand toutes les places de conversion sont prises. |
| `Tidhold:Previews:SourceMaximumBytes` | `52428800` (50 Mio) | Plus gros document converti, en octets. |
| `Tidhold:Previews:OutputMaximumBytes` | `104857600` (100 Mio) | Plus gros PDF gardé d'une conversion, en octets. Un petit tableur compressé peut donner un PDF énorme. Au-delà, il est abandonné et le document n'a pas d'aperçu. |
| `Tidhold:Previews:CacheDirectory` | vide | Dossier du cache des miniatures et des documents convertis, en chemin complet. Vide signifie `cache` dans le dossier de données. Il peut être supprimé à tout moment. Il contient des aperçus des fichiers de tous les utilisateurs : aucun emplacement de stockage ne peut le contenir. |
| `Tidhold:Previews:CacheMaximumBytes` | `1073741824` (1 Gio) | Taille à laquelle le cache des documents convertis est ramené, les plus anciens d'abord, en octets. |

## Groupes

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Groups:NameMaximumLength` | `64` | Longueur maximale du nom d'un groupe, entre 1 et 256. Les noms sont comparés sans tenir compte de la casse. |

## Passkeys

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Passkeys:ServerDomain` | vide | Domaine auquel les passkeys sont liées, par exemple `cloud.example.org`. Vide utilise le nom d'hôte de chaque requête. Le changer plus tard rend les passkeys existantes inutilisables. |
| `Tidhold:Passkeys:AuthenticatorTimeout` | `00:05:00` | Temps que le navigateur laisse pour répondre sur le téléphone ou la clé de sécurité. Les navigateurs peuvent l'ignorer. |
| `Tidhold:Passkeys:NameMaximumLength` | `64` | Longueur maximale du nom d'une passkey, par exemple « Téléphone ». |
| `Tidhold:Passkeys:MaximumPerUser` | `20` | Passkeys qu'un compte peut avoir. |

## Mots de passe

Les mots de passe des comptes et des liens sont hachés avec Argon2id (ADR 0043). Chaque empreinte garde le coût avec
lequel elle a été calculée. Un changement de coût vaut donc pour les nouveaux mots de passe, et pour chaque mot de passe
existant à sa prochaine vérification réussie.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Passwords:HashMemoryMegabytes` | `19` | Mémoire occupée par un calcul d'empreinte, entre 1 et 1024 mégaoctets. Plus elle est grande, plus chaque essai sur une empreinte volée coûte cher. |
| `Tidhold:Passwords:HashIterations` | `2` | Nombre de passes d'Argon2id sur cette mémoire, entre 1 et 16. Chaque passe allonge chaque connexion. |
| `Tidhold:Passwords:MaximumConcurrentHashes` | `2` | Calculs d'empreinte menés en même temps, au moins 1. Chacun occupe `HashMemoryMegabytes` le temps du calcul : avec la valeur par défaut, une rafale de connexions reste sous 40 Mo. Lu au démarrage. |
| `Tidhold:Passwords:MaximumHashWait` | `00:00:05` | Attente maximale d'une connexion ou d'un changement de mot de passe avant qu'un calcul se libère. Elle compte dès l'arrivée de la demande, y compris le temps passé derrière d'autres vérifications du même compte ou de la même adresse. Passé ce délai, le serveur répond `503` avec `Retry-After`, sans rien compter contre le compte ni l'adresse. |
| `Tidhold:Passwords:LegacyHashCheckInterval` | `00:05:00` | Fréquence à laquelle Tidhold compte les comptes dont l'empreinte date d'avant Argon2id, zéro ou plus. Tant qu'il en reste un, la réponse à un nom d'utilisateur inconnu prend aussi le temps d'une telle vérification, pour que les temps de réponse ne révèlent pas quels comptes existent. |
| `Tidhold:Passwords:BusyWarningInterval` | `00:01:00` | Délai minimal entre deux avertissements du journal signalant que le serveur a répondu `503` faute de calcul d'empreinte libre, supérieur à zéro. Les demandes refusées entre-temps sont comptées dans l'avertissement suivant : une rafale de connexions ne remplit donc pas le journal. |
| `Tidhold:Passwords:RefuseLeakedPasswords` | `true` | Refuse un nouveau mot de passe de compte ou de lien présent dans la liste d'environ 100 000 mots de passe divulgués livrée avec Tidhold, sans tenir compte de la casse. Aucun service extérieur n'est interrogé. |

## Protection de la connexion

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:SignInProtection:AccountMaxFailures` | `5` | Échecs de connexion consécutifs qui verrouillent un compte. |
| `Tidhold:SignInProtection:AccountLockoutDuration` | `00:05:00` | Premier verrouillage d'un compte. Chaque nouveau verrouillage le double, jusqu'à une connexion réussie. Un administrateur peut déverrouiller un compte. |
| `Tidhold:SignInProtection:AddressMaxFailures` | `20` | Échecs de connexion depuis une adresse cliente, quels que soient les comptes essayés, qui verrouillent l'adresse. Les clients IPv6 sont comptés par réseau de `Tidhold:RateLimiting:Ipv6PrefixLength`. |
| `Tidhold:SignInProtection:AddressLockoutDuration` | `00:05:00` | Premier verrouillage d'une adresse. Chaque nouveau verrouillage le double. Une adresse verrouillée reçoit `429` avec `Retry-After`. |
| `Tidhold:SignInProtection:MaximumLockoutDuration` | `1.00:00:00` | Verrouillage le plus long. Une adresse sans échec pendant cette durée repart du premier verrouillage. |
| `Tidhold:SignInProtection:TrackedAddresses` | `10000` | Adresses clientes gardées en mémoire. Quand toutes sont verrouillées, les nouvelles ne sont plus comptées, mais leurs échecs arrivent toujours au journal de sécurité et à fail2ban. |

## Reverse proxy

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ReverseProxy:KnownProxies` | vide | Adresses IP des proxys autorisés à envoyer `X-Forwarded-For` et `X-Forwarded-Proto`, comme Nginx Proxy Manager. |
| `Tidhold:ReverseProxy:KnownNetworks` | vide | Idem, sous forme de plages CIDR (`172.18.0.0/16`). |
| `Tidhold:ReverseProxy:ForwardLimit` | `1` | Nombre de proxys devant Tidhold, comptés depuis le plus proche. Mettre `2` pour un CDN devant Nginx Proxy Manager, et déclarer les deux. |

Tant que les deux sont vides, les en-têtes transmis sont ignorés et chaque requête est comptée pour l'adresse de sa connexion TCP. Si une adresse non déclarée envoie `X-Forwarded-For`, Tidhold écrit un avertissement unique qui la nomme : derrière un proxy, cette adresse doit être déclarée, sinon tous les clients partagent une seule limite.

## Limitation de débit

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:RateLimiting:PermitLimit` | `300` | Requêtes par fenêtre. Les requêtes d'un utilisateur connecté sont comptées par compte, les autres par adresse cliente. Un administrateur peut donner à un compte sa propre limite (Administration > Users > Request limit). S'applique aussitôt quand il est changé dans l'administration. |
| `Tidhold:RateLimiting:Window` | `00:01:00` | Durée de la fenêtre. Un client refusé reçoit `429` avec `Retry-After` égal à cette durée en secondes. |
| `Tidhold:RateLimiting:ExemptPaths` | vide | Préfixes de chemins jamais limités, chacun commençant par `/`. Les contrôles de santé sont limités comme tout chemin par défaut, puisque le proxy les rend accessibles depuis Internet. Une entrée vide ou `/` seul arrête le démarrage. |
| `Tidhold:RateLimiting:Ipv6PrefixLength` | `64` | Les clients IPv6 sont comptés par réseau de cette longueur de préfixe, car une connexion domestique reçoit un /64 entier et pourrait changer d'adresse. |

## Clés de session

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:DataProtection:KeysDirectory` | `keys` sous le dossier de données | Clés qui protègent les cookies de connexion, les jetons anti-falsification, les liens de compte et les liens publics déverrouillés. Elles survivent aux redémarrages, aux mises à jour et aux retours arrière. Les perdre déconnecte tout le monde et annule les liens envoyés. Seul le compte de service peut les lire. Gardez-les dans les sauvegardes du dossier de données. Doit être un chemin absolu. Tidhold ne démarre pas si le dossier ne peut pas être écrit. |

## Journal de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Security:LogFile` | `logs/security.log` sous le dossier de données | Fichier lu par fail2ban ou CrowdSec. Voir [fail2ban](operations/fail2ban.fr.md). |
| `Tidhold:Security:MaximumPathLength` | `256` | Longueur maximale du chemin de requête gardé dans une ligne, comptée après encodage, pour qu'un client ne remplisse pas le disque avec des URL longues. |
| `Tidhold:Security:EventInterval` | `00:01:00` | Les requêtes refusées par la limite de débit ou venant d'une adresse verrouillée sont écrites une fois par client et par intervalle. Les échecs de connexion et de code d'installation sont toujours écrits, puisque fail2ban compte chacun. `00:00:00` écrit chaque événement. |
| `Tidhold:Security:TrackedClients` | `10000` | Clients mémorisés pendant l'intervalle. Quand tous sont récents, les événements des nouveaux clients sont tout de même écrits. |
| `Tidhold:Security:QueueCapacity` | `1000` | Lignes en attente d'écriture. Au-delà, les nouvelles lignes sont abandonnées, et le journal de l'application indique combien. |

## Contrôles de santé

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Health:CacheDuration` | `00:00:05` | Durée pendant laquelle une réponse de disponibilité saine est réutilisée, pour qu'une interrogation répétée ne refasse pas le travail sur le disque. `00:00:00` désactive le cache. |
| `Tidhold:Health:StorageProbeTimeout` | `00:00:10` | Durée maximale d'attente de la réponse d'un emplacement de stockage dans le contrôle `storage-locations`. Un emplacement qui ne répond pas à temps est signalé en Degraded, si bien qu'un disque réseau bloqué ne bloque pas les contrôles. Doit être positive. |

## Discussion

Le module de discussion permet aux comptes d'échanger entre eux et avec leurs groupes (ADR 0026). Les nouveaux messages arrivent sur les pages ouvertes par un flux d'événements envoyés par le serveur sur `/api/chat/events`. Derrière Nginx Proxy Manager, le serveur demande déjà au proxy de ne pas le mettre en mémoire tampon, aucune option n'est donc nécessaire. Désactivé, le module n'expose aucune route et l'interface le masque.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Chat:Enabled` | `true` | Active la discussion. Un changement s'applique après un redémarrage. |
| `Tidhold:Chat:MessageMaximumLength` | `4000` | Nombre maximal de caractères d'un message, espaces de début et de fin retirés, entre 1 et 20000. |
| `Tidhold:Chat:TitleMaximumLength` | `100` | Nombre maximal de caractères du nom d'une discussion, entre 1 et 200. |
| `Tidhold:Chat:MaximumMembers` | `50` | Nombre maximal de comptes dans une discussion, créateur compris. Au moins 2. |
| `Tidhold:Chat:PageSize` | `50` | Messages renvoyés par une requête. Les plus anciens se chargent quand le lecteur remonte. Au moins 1. |
| `Tidhold:Chat:StreamLifetime` | `00:15:00` | Durée au bout de laquelle le serveur ferme un flux d'événements. La page en ouvre aussitôt un nouveau, qui vérifie de nouveau la session : une session révoquée ailleurs cesse de recevoir les messages dans ce délai. |
| `Tidhold:Chat:KeepAliveInterval` | `00:00:25` | Intervalle entre deux événements vides sur un flux inactif. À garder sous le délai de lecture du proxy placé devant, 60 secondes pour nginx. |
| `Tidhold:Chat:MaximumListedConversations` | `200` | Nombre de discussions listées, celles aux messages les plus récents d'abord. Au moins 1. |
| `Tidhold:Chat:RequestBodyLimit` | `32768` | Taille maximale du corps d'une requête de discussion, en octets. Doit contenir six fois `MessageMaximumLength` plus 1024, car le JSON peut prendre six octets par caractère. Sinon le serveur refuse de démarrer. Lu au démarrage. |
| `Tidhold:Chat:MaximumStreamsPerUser` | `4` | Nombre de flux qu'un compte peut garder ouverts en même temps, un par onglet ou appareil. Un flux de plus est refusé avec `429`, et la page réessaie plus tard. En HTTP/1.1, un navigateur ouvre au plus six connexions vers un site : de nombreux onglets ouverts peuvent toutes les prendre, gardez donc HTTP/2 activé dans le proxy. |
| `Tidhold:Chat:StreamBufferSize` | `100` | Messages gardés pour un flux qui lit lentement. Les plus anciens sont abandonnés et la page recharge la discussion. |
| `Tidhold:Chat:RetentionDays` | `0` | Jours pendant lesquels un message est gardé avant que le serveur le supprime, entre 0 et 3650. 0 garde tous les messages. Personne d'autre ne peut supprimer un message, pas même son auteur. Les discussions restent quand leur dernier message part (ADR 0036). |
| `Tidhold:Chat:RetentionBatchSize` | `1000` | Nombre maximal de messages supprimés par instruction, entre 1 et 100000, pour qu'un long arriéré ne bloque jamais la base longtemps. |
| `Tidhold:Chat:RetentionInterval` | `01:00:00` | Temps entre deux passages qui suppriment les messages expirés. Au moins une minute. Lu au démarrage. |
| `Tidhold:Chat:Directory` | `Everyone` | Les personnes à qui l'on peut écrire ou que l'on peut inviter (ADR 0038). Avec `Everyone`, tous les comptes actifs sont proposés. Avec `SharedGroups`, seulement ceux qui partagent au moins un groupe avec la personne. Un compte désactivé ou supprimé n'apparaît jamais, et la présence n'est montrée qu'aux personnes de cette liste. Réglage sensible, car `Everyone` fait connaître le nom de chaque compte à tous les autres. |
| `Tidhold:Chat:MaximumListedPeople` | `500` | Nombre maximal de personnes proposées pour une nouvelle discussion, par ordre alphabétique. Au moins 1. |
| `Tidhold:Chat:PresenceOnlineWindow` | `00:02:00` | Une personne apparaît en ligne si l'une de ses pages s'est signalée dans ce délai. Doit être positif. |
| `Tidhold:Chat:PresenceAwayWindow` | `00:15:00` | Passé le délai précédent, une personne apparaît absente si l'une de ses pages s'est signalée dans ce délai, et hors ligne ensuite. Doit dépasser `PresenceOnlineWindow`. |
| `Tidhold:Chat:PresenceHeartbeatInterval` | `00:01:00` | Intervalle entre deux signaux envoyés par une page visible pour indiquer que son compte est présent. Doit être positif et plus court que `PresenceOnlineWindow`, pour qu'une page ouverte n'apparaisse jamais absente. |

## API

L'API permet à un script ou à un programme comme Home Assistant d'utiliser Tidhold sous `/api/v1/`. Il s'identifie avec un jeton d'API personnel, envoyé dans l'en-tête `Authorization: Bearer` (ADR 0041, guide dans [api.fr.md](api.fr.md)). Chacun crée ses jetons sur la page Account, avec les seuls droits utiles et une date de fin. Un jeton n'ouvre jamais l'administration ni la sécurité d'un compte. Les jetons d'un compte de service sont créés par un administrateur, depuis le panneau de détails de l'utilisateur. Un jeton faux, expiré ou révoqué compte contre l'adresse comme une connexion ratée (voir Protection de la connexion). Il est journalisé comme `api-token-rejected`, que lit le filtre fail2ban livré. Le verrouillage du serveur révoque tous les jetons.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ApiTokens:MaximumPerAccount` | `20` | Nombre de jetons qu'un compte peut avoir. Au moins 1. |
| `Tidhold:ApiTokens:MaximumLifetimeDays` | `365` | Durée de vie maximale d'un jeton, en jours, entre 1 et 3650. Tout jeton a une fin. |
| `Tidhold:ApiTokens:NameMaximumLength` | `100` | Nombre maximal de caractères du nom d'un jeton, entre 1 et 200. |
| `Tidhold:ApiTokens:MaximumNetworks` | `20` | Nombre maximal de réseaux auxquels un jeton peut être limité, entre 1 et 64. |
| `Tidhold:ApiTokens:LastUsedUpdateInterval` | `00:05:00` | Fréquence d'écriture de la dernière utilisation d'un jeton, pour qu'un script qui envoie de nombreuses requêtes n'écrive pas la base à chaque fois. Pas négative. |

## WebDAV

WebDAV permet à un ordinateur ou à une application de téléphone de monter les fichiers du dossier personnel du compte comme un lecteur réseau, à l'adresse `https://<votre domaine>/dav/` (ADR 0027). Il se connecte avec un mot de passe d'application créé sur la page Account, jamais avec le mot de passe du compte, et un mot de passe d'application n'ouvre rien d'autre que `/dav/`. Un mauvais mot de passe d'application compte contre l'adresse comme une connexion ratée (voir Protection de la connexion) et est journalisé comme `app-password-failed`, que lit le filtre fail2ban livré. Les éléments supprimés vont dans la corbeille. Les verrous sont accordés mais pas appliqués, si bien que deux clients qui écrivent le même fichier gardent la dernière écriture. Désactivé, le module n'expose aucune route et la page Account masque les mots de passe d'application.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Dav:Enabled` | `true` | Active WebDAV. Un changement s'applique après un redémarrage. |
| `Tidhold:Dav:MaximumAppPasswords` | `20` | Nombre de mots de passe d'application qu'un compte peut avoir. Au moins 1. |
| `Tidhold:Dav:NameMaximumLength` | `100` | Nombre maximal de caractères du nom d'un mot de passe d'application, entre 1 et 200. |
| `Tidhold:Dav:LastUsedUpdateInterval` | `00:05:00` | Fréquence d'écriture de la dernière utilisation d'un mot de passe d'application, pour qu'un client qui envoie de nombreuses requêtes n'écrive pas la base à chaque fois. Pas négative. |
| `Tidhold:Dav:MaximumListingEntries` | `10000` | Nombre maximal d'éléments renvoyés par la liste d'un dossier. WebDAV n'a pas de pagination : un dossier plus grand ne montre que ses premiers éléments. Au moins 1. |
| `Tidhold:Dav:LockTimeout` | `01:00:00` | Durée de vie d'un verrou : tant qu'il dure, les autres clients et l'interface web ne peuvent pas modifier l'élément verrouillé. Les clients le renouvellent avant la fin, et un verrou abandonné prend fin avec elle. Au moins une seconde. |
| `Tidhold:Dav:MaximumLocksPerAccount` | `1000` | Verrous qu'un compte peut tenir à la fois. Au-delà, un nouveau verrou est refusé avec 503. Au moins 1. |
| `Tidhold:Dav:Realm` | `Tidhold` | Nom que le client affiche quand il demande le nom d'utilisateur et le mot de passe d'application. ASCII imprimable, sans guillemets ni barres obliques inverses. |

## Activité

Chaque compte a un fil d'activité : dossiers partagés avec lui, fichiers ajoutés par quelqu'un d'autre dans ses dossiers
partagés, fichiers reçus par ses liens de dépôt, et ses liens sur le point d'expirer (ADR 0034). Les utilisateurs qui
indiquent une adresse e-mail ou un sujet ntfy dans l'écran de leur compte reçoivent aussi un résumé des nouvelles
entrées. Les résumés par e-mail passent par le serveur de messagerie de `Notifications:Email`. Une adresse e-mail ne reçoit de résumés qu'une fois saisi le code qui
y a été envoyé. Les résumés ntfy vont à
`NtfyServer`, seule adresse à laquelle le serveur les envoie.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Activity:GroupingWindow` | `01:00:00` | Durée pendant laquelle les fichiers ajoutés par la même personne dans le même dossier, ou reçus par le même lien, augmentent le compte d'une seule entrée non lue au lieu d'ajouter des entrées. Pas négatif. `00:00:00` ajoute une entrée à chaque fois. |
| `Tidhold:Activity:ExpiryNotice` | `1.00:00:00` | Durée avant sa fin à laquelle un lien est signalé à son propriétaire comme sur le point d'expirer, une fois par lien. Pas négatif. |
| `Tidhold:Activity:RetentionDays` | `90` | Jours de conservation d'une entrée. Le balayage supprime les plus anciennes. Au moins 1. |
| `Tidhold:Activity:MaximumListed` | `100` | Nombre maximal d'entrées affichées par l'écran d'activité, les plus récentes d'abord. Au moins 1. |
| `Tidhold:Activity:DigestMaximumEntries` | `20` | Nombre maximal d'entrées écrites dans un résumé. Les autres sont comptées dans une dernière ligne. Au moins 1. |
| `Tidhold:Activity:BatchSize` | `500` | Liens ou entrées traités par une instruction du balayage. Au moins 1. |
| `Tidhold:Activity:ScanInterval` | `01:00:00` | Intervalle entre deux balayages des liens sur le point d'expirer et des entrées trop anciennes. Doit être positif. Lu au démarrage. |
| `Tidhold:Activity:DeliveryInterval` | `00:05:00` | Intervalle entre deux tournées de résumés. Doit être positif. Lu au démarrage. |
| `Tidhold:Activity:NtfyServer` | vide | Adresse du serveur ntfy où partent les résumés des utilisateurs, par exemple `https://ntfy.sh`. Un utilisateur ne donne qu'un nom de sujet, en lettres, chiffres, `-` et `_`, et le résumé part à cette adresse suivie du sujet. Vide désactive ntfy pour les utilisateurs. Une adresse http ou https sans requête. Ne se change pas dans l'administration. |
| `Tidhold:Activity:NtfyTopicMinimumLength` | `20` | Nombre minimal de caractères du sujet ntfy d'un utilisateur. Quiconque connaît un sujet d'un serveur ntfy public peut le lire, et un sujet long garde donc les résumés privés. Entre 1 et 64. |
| `Tidhold:Activity:EmailConfirmationLifetime` | `1.00:00:00` | Durée de validité d'un code de confirmation envoyé à une nouvelle adresse. Doit être positif. |
| `Tidhold:Activity:EmailConfirmationMaximumAttempts` | `5` | Codes faux après lesquels un code de confirmation ne peut plus servir. Au moins 1. |
| `Tidhold:Activity:ConfirmationEmailsPerDay` | `3` | E-mails de confirmation qu'un compte peut faire envoyer en un jour (UTC). Au-delà, enregistrer une nouvelle adresse est refusé jusqu'au lendemain. Au moins 1. |
| `Tidhold:Activity:DigestsPerDay` | `24` | Résumés qu'un canal envoie à un compte en un jour (UTC). Les entrées au-delà attendent le lendemain. Au moins 1. |
| `Tidhold:Activity:MaximumDeliveryAttempts` | `10` | Échecs d'envoi d'affilée après lesquels un canal abandonne les entrées qu'il n'a pas pu livrer. Le journal le signale une fois. Au moins 1. |
| `Tidhold:Activity:UsersPerRound` | `200` | Comptes servis par tournée de résumés, ceux qui attendent depuis le plus longtemps d'abord. Au moins 1. |
| `Tidhold:Activity:DeliveryParallelism` | `4` | Comptes dont les résumés partent en même temps, pour qu'un canal lent d'un compte ne retarde pas les autres. Au moins 1. |
| `Tidhold:Activity:RecordTimeout` | `00:00:05` | Temps laissé à l'écriture d'une entrée une fois l'envoi ou le dépôt qu'elle raconte terminé. Au-delà, l'entrée est abandonnée et journalisée, jamais l'envoi. Doit être positif. |

## Notifications

Les alertes parviennent à l'administrateur par ntfy, par e-mail, par un webhook, ou par plusieurs de ces canaux. Sans canal réglé, elles sont seulement écrites dans le journal.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Notifications:CheckInterval` | `00:05:00` | Durée entre deux passages des contrôles de santé et du décompte des erreurs. Doit être positive. |
| `Tidhold:Notifications:RepeatInterval` | `06:00:00` | Durée avant de renvoyer la même alerte tant que son problème dure. Une alerte dont le problème a cessé est renvoyée aussitôt s'il revient. |
| `Tidhold:Notifications:ErrorThreshold` | `20` | Nombre d'erreurs journalisées pendant `ErrorWindow` qui déclenche une alerte. 0 désactive cette alerte. |
| `Tidhold:Notifications:ErrorWindow` | `00:10:00` | Durée sur laquelle les erreurs sont comptées. Doit être positive. |
| `Tidhold:Notifications:Language` | `en` | Langue des alertes, une étiquette telle que `en` ou `fr`. L’anglais quand il n’y a pas de fichier de traduction pour elle (ADR 0031). |
| `Tidhold:Notifications:SendTimeout` | `00:00:15` | Durée maximale d'envoi d'une alerte par un canal. Doit être positive. |
| `Tidhold:Notifications:Ntfy:Url` | vide | Adresse du sujet ntfy, par exemple `https://ntfy.sh/mon-sujet`. Vide désactive ntfy. Doit utiliser https quand `AccessToken` est réglé. |
| `Tidhold:Notifications:Ntfy:AccessToken` | vide | Jeton d'accès d'un sujet protégé. N'apparaît jamais dans le diagnostic. |
| `Tidhold:Notifications:Email:Host` | vide | Nom du serveur de messagerie. Vide désactive l'e-mail. |
| `Tidhold:Notifications:Email:Port` | `587` | Port du serveur de messagerie : 587 pour STARTTLS, 465 pour TLS dès la connexion. |
| `Tidhold:Notifications:Email:Security` | `StartTls` | `StartTls`, `SslOnConnect` ou `None`. `None` est refusé quand un mot de passe est réglé. |
| `Tidhold:Notifications:Email:UserName` | vide | Compte sur le serveur de messagerie. Vide envoie sans s'authentifier. |
| `Tidhold:Notifications:Email:Password` | vide | Mot de passe de ce compte. N'apparaît jamais dans le diagnostic. |
| `Tidhold:Notifications:Email:From` | vide | Adresse d'expédition des alertes et des résumés d'activité des utilisateurs. Obligatoire quand `Host` est réglé. |
| `Tidhold:Notifications:Email:To` | `[]` | Adresses qui reçoivent les alertes. Au moins une est obligatoire quand `Host` est réglé. |
| `Tidhold:Notifications:Webhook:Url` | vide | Adresse qui reçoit les alertes en JSON, par exemple un webhook de Home Assistant. Vide désactive le webhook. Doit être une adresse http ou https complète, sans nom d'utilisateur, mot de passe ni fragment. |
| `Tidhold:Notifications:Webhook:SigningSecret` | vide | Clé de la signature HMAC-SHA256 envoyée dans l'en-tête `X-Tidhold-Signature`. Vide, aucune signature n'est envoyée. |
| `Tidhold:Notifications:Webhook:ServerName` | vide | Nom de ce serveur dans le champ `server` de chaque alerte, pour qu'un même récepteur distingue plusieurs serveurs. Vide, c'est le nom de la machine. |
| `Tidhold:Notifications:Webhook:Attempts` | `3` | Nombre d'essais pour une alerte, le premier compris. De 1 à 10. Tidhold ne réessaie que si le récepteur ne répond pas, ou répond 408, 429 ou 5xx. |
| `Tidhold:Notifications:Webhook:RetryDelay` | `00:00:01` | Attente entre deux essais. Ne peut pas être négative. |
| `Tidhold:Notifications:Webhook:AttemptTimeout` | `00:00:04` | Durée maximale d'un essai. Doit être positive. L'ensemble des essais d'une alerte reste limité par `SendTimeout`. |

## Réglages changés dans l'administration

La plupart des réglages se changent aussi dans **Administration > Settings**. Une valeur changée là est gardée dans la base
de données et l'emporte sur ce fichier et sur les variables d'environnement. Chaque réglage a l'un de ces trois niveaux (ADR 0037).

- **Fichier de réglages uniquement.** Le réglage est affiché en lecture seule, avec la raison pour laquelle il reste
  dans le fichier. Une session d'administrateur volée ne peut ainsi pas s'en servir pour prendre la main sur le serveur :
  - l'emplacement des données : `Storage`, `Database`, `DataProtection`, `Files:DefaultLocationFolder`, et tout réglage
    dont le nom finit par `Directory` ou `File` ;
  - l'accès au serveur : adresses d'écoute, `ReverseProxy`, `Administration`, `SecurityHeaders`, `Hsts`, `Interface`,
    `ApiDocument`, `Accounts:CookieNamePrefix`, `Passkeys:ServerDomain`, `RateLimiting:ExemptPaths`,
    `RateLimiting:Ipv6PrefixLength` et `PublicLinks:RobotsTag` ;
  - les programmes lancés par le serveur et les fichiers qu'ils lisent : `MediaTypes`, `Thumbnails:Loaders`,
    `Thumbnails:Extensions`, `Previews:ConvertedExtensions`, `Previews:PdfExtensions`, et tout réglage dont le nom finit
    par `Path` ou `Command` ;
  - la destination des alertes et des résumés : `Notifications:Ntfy`, `Notifications:Email`,
    `Notifications:Webhook`, `Activity:NtfyServer`, et tous les mots de passe, jetons et secrets, affichés seulement comme définis ou non ;
  - le fonctionnement de cet écran : cette section.
- **Sensible.** Assouplir le réglage affaiblit une protection : longueur des mots de passe, durée des sessions,
  protection des connexions, limites de requêtes, blocage des mots de passe de liens publics, tailles maximales et
  délais des vignettes et des aperçus, limites de la liste de blocage et du journal de sécurité, bannissements automatiques, taille des listes de réseaux autorisés, recherche de
  personnes, personnes proposées dans la discussion (`Chat:Directory`), taille des requêtes et seuils d'alerte. Sont aussi sensibles les réglages qui fixent la durée de
  conservation de la corbeille, des versions, des messages et de l'activité (`Trash:RetentionDays`,
  `Versions:RetentionDays`, `Versions:MaximumPerFile`, `Versions:Enabled`, `Chat:RetentionDays`,
  `Activity:RetentionDays`) : les raccourcir efface les données de tous les utilisateurs au nettoyage suivant. L'écran des réglages le signale par un cadenas. Pour le changer ou
  le remettre à sa valeur d'origine, l'administrateur saisit de nouveau son mot de passe, avec le code de son
  application d'authentification, ou avec une clé d'accès si son compte n'a pas d'application d'authentification. Cette
  confirmation vaut pendant `ReauthenticationLifetime`, pour la session qui l'a donnée. Un mauvais mot de passe ou un
  mauvais code compte comme un échec de connexion pour la protection des connexions et pour fail2ban. Chaque
  changement apparaît dans le fil d'activité de chacun des autres administrateurs.
- **Ordinaire.** Tous les autres réglages, changés sans nouvelle confirmation.

Chaque changement ou retour à la valeur d'origine fait depuis l'écran, quel que soit le niveau, est écrit dans le journal
de sécurité sous l'événement `setting-changed`, avec l'administrateur, le réglage, l'ancienne et la nouvelle valeur. Les
mots de passe et les jetons n'y figurent jamais.

Les limites de requêtes, quotas, la corbeille, les liens publics, les notifications, l'activité et les bannissements automatiques s'appliquent
aussitôt. Les autres réglages, ainsi que `Trash:PurgeInterval`, `Notifications:CheckInterval`, `Activity:ScanInterval`
et `Activity:DeliveryInterval`, s'appliquent après un redémarrage.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Settings:IgnoreStored` | `false` | `true` ignore toutes les valeurs changées dans l'administration, pour un serveur qui ne démarre plus après un changement. Les valeurs restent dans la base et s'appliquent de nouveau quand ce réglage revient à `false`. |
| `Tidhold:Settings:RestartExitCode` | `75` | Code de sortie de **Restart the server** dans l'administration. systemd relance le service sur tout code autre que 0 (`Restart=on-failure`). Entre 1 et 255. Beaucoup de redémarrages d'affilée peuvent atteindre la limite de démarrages de systemd (`StartLimitBurst`), après quoi il faut `systemctl restart tidhold`. |
| `Tidhold:Settings:ReauthenticationLifetime` | `00:05:00` | Durée pendant laquelle un administrateur qui a ressaisi son mot de passe et son second facteur peut changer les réglages sensibles dans la même session. Supérieure à zéro. |

## Kestrel

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Kestrel:EndpointDefaults:SslProtocols` | `["Tls12", "Tls13"]` | Versions de TLS acceptées par Kestrel quand il sert lui-même le HTTPS. Derrière Nginx Proxy Manager, Kestrel écoute en HTTP simple sur l'adresse de bouclage et ce sont les réglages TLS du proxy qui s'appliquent. TLS 1.0 et 1.1 sont cassés. Laisser ce réglage vide laisse le système choisir, et certains les proposent encore. |

## Interface

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Interface:AssetCacheDuration` | `365.00:00:00` | Durée pendant laquelle un navigateur garde un fichier du dossier `assets` de l'interface sans le redemander. Leurs noms changent à chaque version : une longue durée ne sert donc jamais une ancienne interface. La page elle-même, `robots.txt` et l'icône sont envoyés avec `Cache-Control: no-cache`, pour qu'une mise à jour atteigne les navigateurs tout de suite. |

L'interface sert aussi un `robots.txt` qui demande aux moteurs de recherche de ne rien référencer.

## En-têtes de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:MediaTypes` | voir `appsettings.json` | Extensions que le navigateur affiche ou lit sur place (galerie, visionneuse, liens publics), avec le type de contenu envoyé. Une valeur remplace celle par défaut, une valeur vide retire l'extension. Seuls les types image, vidéo et audio sont acceptés, jamais SVG. Sinon le serveur refuse de démarrer. |
| `Tidhold:SecurityHeaders` | voir `appsettings.json` | En-têtes ajoutés à chaque réponse, une entrée par nom d'en-tête. Une valeur remplace celle par défaut, une valeur vide retire l'en-tête, un nouveau nom ajoute un en-tête. |

Les valeurs par défaut empêchent aussi d'autres sites de charger les fichiers de Tidhold (`Cross-Origin-Resource-Policy`) et désactivent les fonctions du navigateur dont Tidhold ne se sert pas, comme la caméra ou la localisation (`Permissions-Policy`). Les clés d'accès restent autorisées. Toute réponse sous `/api` porte en plus `Cache-Control: no-store`, hors de ce réglage, car elle contient des données privées. La `Content-Security-Policy` par défaut n'autorise rien venant d'une autre origine. L'assouplir permet à un script injecté dans une page de joindre d'autres sites.

## HSTS

Envoyé sur les réponses HTTPS hors de l'environnement `Development`.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Hsts:MaxAge` | `365.00:00:00` | Durée pendant laquelle les navigateurs refusent le HTTP simple pour le domaine. |
| `Tidhold:Hsts:IncludeSubDomains` | `false` | Étend la règle à tous les sous-domaines. À n'activer que si tous servent du HTTPS. |
| `Tidhold:Hsts:Preload` | `false` | Permet d'inscrire le domaine dans la liste de préchargement des navigateurs, difficile à annuler. |

## Outil de gestion des versions

`tidholdctl` installe, vérifie et annule les versions (ADR 0012). Il lit `tidholdctl.json` à côté de lui, puis le fichier nommé par la variable d'environnement `TIDHOLDCTL_SETTINGS` (`/etc/tidhold/tidholdctl.json` avec les scripts fournis), puis les variables d'environnement. Une valeur absente ou invalide l'arrête avec le code de sortie 2 et un message qui nomme le réglage.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Releases:InstallDirectory` | `/opt/tidhold` | Dossier qui contient `releases/`, `current-release`, `previous-release` et `bin/`. Le script `bin/tidholdctl` le fixe à sa propre installation. |
| `Tidhold:Releases:ServerAddress` | `http://127.0.0.1:5000` | Adresse où l'outil joint le serveur pour les contrôles de santé et de fumée quand `ServerSettingsFile` ne donne pas de `Urls`. |
| `Tidhold:Releases:ServerSettingsFile` | `/etc/tidhold/tidhold.json` | Fichier de réglages du serveur. L'outil contrôle le serveur à la première adresse de son `Urls`. Une adresse sur toutes les interfaces (`0.0.0.0`, `*`, `+`, `[::]`) est jointe par la boucle locale. Un `Urls` qui n'est pas une adresse http ou https arrête l'outil. |
| `Tidhold:Releases:RestartCommand` | `["/usr/bin/systemctl", "restart", "tidhold"]` | Programme, par son chemin complet, et arguments qui redémarrent le service après une bascule. Ils s'exécutent sans shell. |
| `Tidhold:Releases:StopCommand` | `["/usr/bin/systemctl", "stop", "tidhold"]` | Programme, par son chemin complet, et arguments qui arrêtent le service avant une restauration de la base. |
| `Tidhold:Releases:StartCommand` | `["/usr/bin/systemctl", "start", "tidhold"]` | Programme, par son chemin complet, et arguments qui démarrent le service après une restauration de la base. |
| `Tidhold:Releases:CommandTimeout` | `00:01:00` | Attente maximale d'une commande du service. Au-delà, la commande est arrêtée et l'opération échoue. |
| `Tidhold:Releases:ReadyTimeout` | `00:01:00` | Attente maximale d'une réponse 200 de `/health/ready` après un redémarrage. La migration de la base se fait pendant cette attente. |
| `Tidhold:Releases:ReadyPollInterval` | `00:00:01` | Pause entre deux appels à `/health/ready`. |
| `Tidhold:Releases:RequestTimeout` | `00:00:10` | Attente maximale d'une réponse HTTP pendant les contrôles. |
| `Tidhold:Releases:ReleasesToKeep` | `3` | Anciennes versions que `prune` conserve en plus de la version courante et de la précédente. |
| `Tidhold:Releases:MaximumArchiveSize` | `1073741824` (1 Gio) | Plus grande archive que `update` copie, en octets. Les archives de version font environ 100 Mo. La limite empêche un fichier du dossier de téléchargement de remplir le disque. |
| `Tidhold:Releases:DatabaseFile` | `/var/lib/tidhold/tidhold.db` | Base que `rollback --restore-database` remplace. Elle doit correspondre au dossier de données et au nom de fichier de la base du serveur. |
| `Tidhold:Releases:BackupDirectory` | `/var/lib/tidhold/backups` | Dossier où le serveur écrit ses sauvegardes avant une migration, lu par `rollback --restore-database`. |
| `Tidhold:Releases:SigningKeyFile` | `/etc/tidhold/release-signing.pub` | Clé publique qui doit avoir signé `SHA256SUMS.txt`. `update` refuse toute autre version. Le script d'installation l'écrit depuis la première archive et ne la remplace jamais. |
| `Tidhold:Releases:AllowedNetworksClearFile` | `/var/lib/tidhold/clear-allowed-networks` | Demande écrite par `allowed-networks clear` avant de redémarrer le serveur. Elle doit correspondre au dossier de données du serveur et à `Tidhold:AllowedNetworks:ClearRequestFile`. |
| `Tidhold:Releases:LockdownRequestFile` | `/var/lib/tidhold/lockdown` | Demande écrite par `lockdown` avant de redémarrer le serveur. Elle doit correspondre au dossier de données du serveur et à `Tidhold:Emergency:LockdownRequestFile`. |
| `Tidhold:Releases:AdministratorRecoveryRequestFile` | `/var/lib/tidhold/recover-administrator` | Demande écrite par `recover-admin` avant de redémarrer le serveur. Elle doit correspondre au dossier de données du serveur et à `Tidhold:Emergency:AdministratorRecoveryRequestFile`. |
| `Tidhold:Releases:RecoveryLinkLifetime` | `00:30:00` | Durée de validité du lien de `recover-admin`, à partir du lancement de la commande. Plus longue que zéro, et un jour au plus, la valeur par défaut de `Tidhold:Emergency:MaximumRecoveryLinkLifetime`. |
| `Tidhold:Releases:PublicAddress` | vide | Adresse à laquelle on ouvre Tidhold, par exemple `https://cloud.example.org`. `recover-admin` l'affiche devant son lien. Vide, la commande affiche le lien seul et vous ajoutez l'adresse vous-même. |
