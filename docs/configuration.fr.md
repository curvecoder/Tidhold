# Référence de la configuration

[Documentation](README.fr.md) · [English version](configuration.md)

Tout ce qu'un administrateur peut vouloir changer dans Tidhold est un réglage. Vous pouvez le fixer à plusieurs
endroits. Tidhold les lit dans l'ordre suivant, et la dernière valeur trouvée l'emporte :

1. `appsettings.json`, à côté de l'exécutable. Ce fichier contient tous les réglages avec leur valeur par défaut.
2. `appsettings.<Environnement>.json`, s'il existe.
3. Le fichier indiqué par la variable d'environnement `TIDHOLD_SETTINGS`. C'est là que vous écrirez vos propres valeurs.
   Il est rangé hors des dossiers de version, donc les mises à jour n'y touchent pas. Avec le service fourni, c'est
   `/etc/tidhold/tidhold.json`. Si la variable indique un fichier absent, le serveur ne démarre pas.
4. Les variables d'environnement, où `__` remplace `:`, par exemple `Tidhold__Storage__DataDirectory=/var/lib/tidhold`.
5. Les arguments de la ligne de commande, par exemple `--Tidhold:Storage:DataDirectory=/var/lib/tidhold`.

Tidhold vérifie les réglages au démarrage. Si une valeur manque ou n'est pas valide, il refuse de démarrer et nomme le
réglage à corriger.

Les durées s'écrivent `[j.]hh:mm:ss`. Par exemple, `00:01:00` vaut une minute et `365.00:00:00` vaut 365 jours. Dans
l'administration, une durée sans deux-points est refusée, car `60` seul voudrait dire 60 jours. Un intervalle ou un délai
d'attente ne peut pas dépasser 24 jours.

## Stockage

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Storage:DataDirectory` | aucun, obligatoire | Dossier où Tidhold range toutes ses données. Il est créé au démarrage s'il n'existe pas. Si Tidhold ne peut pas y écrire, il ne démarre pas. |
| `Tidhold:Storage:MinimumFreeSpaceMegabytes` | `1024` | Espace libre à garder sur le disque du dossier de données. S'il en reste moins, `/health/ready` indique `Degraded`. `0` désactive cette alerte. |

## Base de données

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Database:FileName` | `tidhold.db` | Nom du fichier de la base SQLite, dans le dossier de données. Indiquez un nom seul, sans dossier. Si le fichier disparaît pendant que le serveur fonctionne, `/health/ready` répond `Unhealthy`, et le serveur ne crée pas de base vide à la place. |
| `Tidhold:Database:BackupDirectory` | `backups` dans le dossier de données | Dossier où Tidhold copie la base avant qu'une mise à jour modifie son schéma. Choisissez de préférence un autre disque : si celui des données tombe en panne, il vous restera les copies. |
| `Tidhold:Database:BackupsToKeep` | `10` | Nombre de copies de la base à garder. Tidhold supprime les plus anciennes après chaque nouvelle copie. Minimum : `1`, car il faut une copie pour pouvoir revenir en arrière. |

## Comptes

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Accounts:PasswordMinimumLength` | `12` | Longueur minimale d'un mot de passe. Tidhold n'impose ni chiffres ni symboles, car la longueur protège mieux. Minimum : `8`. |
| `Tidhold:Accounts:PasswordMaximumLength` | `1024` | Longueur maximale d'un mot de passe. Sans cette limite, une requête malveillante pourrait occuper longtemps le processeur avec un mot de passe démesuré. Ne peut pas être inférieure à `PasswordMinimumLength`. |
| `Tidhold:Accounts:UserNameMaximumLength` | `64` | Longueur maximale d'un nom d'utilisateur, de `1` à `256`. |
| `Tidhold:Accounts:DisplayNameMaximumLength` | `100` | Longueur maximale d'un nom affiché. |
| `Tidhold:Accounts:RequestBodyLimit` | `16384` | Taille maximale, en octets, des requêtes de connexion, d'installation et de compte. Si une requête est plus grosse, le serveur répond `413`. Minimum : `1024`. |
| `Tidhold:Accounts:SessionLifetime` | `14.00:00:00` | Temps au bout duquel une session inutilisée se ferme. Chaque requête remet ce délai à zéro. |
| `Tidhold:Accounts:SessionValidationInterval` | `00:01:00` | Temps entre deux vérifications d'une session. Tidhold s'assure alors qu'elle est toujours valable pour son compte. Après un changement de mot de passe ou un clic sur « Se déconnecter partout », les autres sessions se ferment donc dans ce délai. Avec `00:00:00`, la vérification a lieu à chaque requête. Le maximum est de cinq minutes, sinon une session d'administrateur volée pourrait allonger ce délai pour survivre à « Se déconnecter partout ». Après un verrouillage du serveur ou la récupération d'un compte, les sessions plus anciennes sont vérifiées dès leur requête suivante, quelle que soit cette valeur (ADR 0040). |
| `Tidhold:Accounts:CookieNamePrefix` | `__Host-tidhold` | Début du nom des cookies. Si deux instances partagent le même nom d'hôte sur des ports différents, donnez-leur des préfixes différents. Lettres, chiffres, `-` et `_` uniquement. Gardez `__Host-` au début : les navigateurs exigent alors des cookies sécurisés. |
| `Tidhold:Accounts:AuthenticatorIssuer` | `Tidhold` | Nom que l'application d'authentification affiche à côté du compte. |
| `Tidhold:Accounts:RecoveryCodeCount` | `10` | Nombre de codes de secours donnés à l'utilisateur quand il active l'application d'authentification ou renouvelle ses codes. Chaque code ne sert qu'une fois. |
| `Tidhold:Accounts:SecondFactorTimeout` | `00:05:00` | Temps laissé à l'utilisateur pour saisir son code après son mot de passe. Ensuite, il doit ressaisir le mot de passe. |
| `Tidhold:Accounts:InvitationLifetime` | `7.00:00:00` | Durée de validité d'un lien d'invitation. C'est avec ce lien qu'un nouvel utilisateur choisit son premier mot de passe. |
| `Tidhold:Accounts:ResetLinkLifetime` | `1.00:00:00` | Durée de validité d'un lien de réinitialisation du mot de passe. Créer un nouveau lien annule le précédent. |
| `Tidhold:Accounts:SetupCodeFile` | `setup-code` dans le dossier de données | Fichier où le serveur écrit le code à saisir pour créer le premier administrateur. Le code figure aussi dans son journal. Le fichier n'existe que tant qu'il n'y a aucun compte, et disparaît dès que cet administrateur est créé. |

## Administration

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Administration:AllowedNetworks` | vide | Réseaux depuis lesquels l'administration répond, au format CIDR, par exemple `192.168.1.0/24`. Si vous remplissez cette liste, elle remplace celle de l'onglet **Réseaux autorisés**, qui passe en lecture seule. Si vous la laissez vide, c'est l'onglet qui décide, et un onglet vide laisse passer tous les réseaux. Tidhold compare l'adresse du client, telle que la transmettent les proxys de confiance (voir [Reverse proxy](#reverse-proxy)). Dans tous les cas, l'administration demande aussi un administrateur connecté avec ses deux facteurs. |
| `Tidhold:ApiDocument:Enabled` | `false` | Publie la description OpenAPI du serveur à l'adresse `/api/admin/openapi.json`, avec les mêmes contrôles d'accès que l'administration. Elle sert aux instances de test, où la [suite de tests de sécurité](operations/security-tests.fr.md) l'active. Laissez ce réglage désactivé en production. |

Par défaut, cette liste est vide : l'administration est accessible depuis Internet, et seuls les deux facteurs de
l'administrateur la protègent.

Si vous utilisez un reverse proxy, déclarez-le d'abord dans les réglages [Reverse proxy](#reverse-proxy). Sinon, toutes
les requêtes semblent venir du proxy, dont l'adresse se trouve en général dans un réseau privé. La restriction
laisserait alors passer tout le monde.

## Liste de blocage

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:BlockList:MaximumEntries` | `10000` | Nombre maximal de réseaux dans la liste de blocage, que les administrateurs remplissent depuis l'interface. Tidhold garde cette liste en mémoire et la consulte avant tout autre traitement d'une requête. Il en retire les entrées expirées à chaque ajout. |
| `Tidhold:BlockList:MaximumDuration` | `365.00:00:00` | Durée maximale qu'un administrateur peut donner à un blocage. Un blocage sans durée reste en place jusqu'à ce que quelqu'un le retire. |
| `Tidhold:BlockList:PurgeInterval` | `01:00:00` | Temps entre deux nettoyages de la liste. Tidhold y supprime les entrées expirées, y compris les bannissements automatiques. Minimum : une minute. |

## Bannissements automatiques

Après trop d'échecs de connexion, la [protection de la connexion](#protection-de-la-connexion) bloque une adresse
quelque temps. Si cela se répète, Tidhold bannit cette adresse : il l'ajoute à la liste de blocage pour une durée
limitée. L'entrée apparaît dans **Administration > Réseaux bloqués**, marquée comme automatique, avec le nombre de
blocages qui l'ont provoquée. Vous pouvez la retirer comme n'importe quelle autre. À chaque bannissement, Tidhold écrit
un événement `address-banned` dans le journal de sécurité et prévient tous les administrateurs dans leur fil d'activité.

Certaines adresses ne sont jamais bannies : l'adresse de bouclage, les proxys déclarés (voir
[Reverse proxy](#reverse-proxy)) et celles qui figurent dans une liste de réseaux autorisés. Derrière un proxy de
confiance, Tidhold compte l'adresse du client, pas celle du proxy.

Sauf mention contraire, une modification de ces réglages s'applique tout de suite.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:AutoBan:Enabled` | `true` | Bannit d'office une adresse bloquée plusieurs fois. |
| `Tidhold:AutoBan:LockoutsBeforeBan` | `3` | Nombre de blocages, pendant la période `Window`, qui font bannir une adresse. Une adresse IPv6 est comptée avec son réseau, comme pour la protection de la connexion. Minimum : 1. |
| `Tidhold:AutoBan:Window` | `1.00:00:00` | Période pendant laquelle les blocages s'additionnent. Le compte est gardé en mémoire et repart de zéro quand le serveur redémarre. |
| `Tidhold:AutoBan:Duration` | `30.00:00:00` | Durée d'un bannissement automatique. Il est enregistré dans la base et reste donc en place après un redémarrage. |
| `Tidhold:AutoBan:TrackedAddresses` | `10000` | Nombre d'adresses dont Tidhold retient les blocages. Au-delà, il oublie celle dont le dernier blocage est le plus ancien. |
| `Tidhold:AutoBan:MaximumEntries` | `2000` | Nombre maximal de bannissements automatiques dans la liste de blocage. Il doit rester inférieur à `Tidhold:BlockList:MaximumEntries`, pour que les administrateurs aient toujours de la place. Ainsi, un client qui dispose de nombreuses adresses, par exemple tout un /48 IPv6, ne peut pas remplir la liste. Quand la limite est atteinte, Tidhold écrit un seul événement `automatic-ban-limit-reached` dans le journal de sécurité. Il ne bannit plus personne tant qu'un bannissement n'a pas pris fin ou n'a pas été levé. |
| `Tidhold:AutoBan:QueueCapacity` | `1000` | Nombre de blocages qui peuvent attendre d'être comptés. Si la file est pleine, un nouveau blocage n'est pas compté, mais l'adresse reste bloquée. Une modification s'applique après un redémarrage. |

## Réseaux autorisés

L'onglet **Administration > Réseaux autorisés** contient deux listes, enregistrées dans la base. Une liste vide ne
limite rien.

- **Administration** : les réseaux depuis lesquels l'administration répond. Si vous avez rempli
  `Tidhold:Administration:AllowedNetworks`, c'est ce réglage qui compte.
- **Espace connecté** : les réseaux depuis lesquels on peut se connecter et utiliser l'interface, l'API et WebDAV.
  Quelques adresses restent ouvertes à tous :
  - Les pages des liens publics et des liens de dépôt, sous `/s/`, ainsi que les fichiers que ces pages chargent.
  - Les contrôles de santé.
  - Pour la machine du serveur seulement, `/` et `/api/account/security`, que `tidholdctl` vérifie après une mise à
    jour. La requête ne doit contenir aucun en-tête de transfert. Un proxy installé sur la même machine sans être
    déclaré ne profite donc pas de cette exception.

Pour modifier une liste, vous devez ressaisir votre mot de passe et votre second facteur, comme pour un réglage
sensible. Tidhold refuse une liste qui ne contient pas votre propre adresse. Il inscrit la modification au journal de
sécurité, sous l'événement `allowed-networks-changed`, et l'affiche dans le fil d'activité des autres administrateurs.

Si vous n'avez plus accès parce que votre adresse a changé, lancez `tidholdctl allowed-networks clear` sur le serveur
pour vider les listes (voir [Outil de gestion des versions](#outil-de-gestion-des-versions)).

Il peut aussi arriver qu'une entrée soit illisible, par exemple après une modification faite à la main dans la base. Par
prudence, la liste reste alors fermée à tous les autres réseaux, et le journal du serveur nomme l'entrée en cause. Là
encore, `tidholdctl allowed-networks clear` vide la liste.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:AllowedNetworks:MaximumEntries` | `100` | Nombre maximal de réseaux dans une liste. Minimum : 1. |
| `Tidhold:AllowedNetworks:ClearRequestFile` | `clear-allowed-networks` | Fichier que `tidholdctl allowed-networks clear` écrit pour demander de vider des listes. Au démarrage, le serveur vide celles que le fichier nomme, l'inscrit au journal de sécurité, puis supprime le fichier. Un chemin relatif part du dossier de données. |

## Urgence

Deux commandes servent en cas d'urgence : `tidholdctl lockdown` et `tidholdctl recover-admin`. Chacune dépose une
demande dans le dossier de données, puis redémarre le serveur, qui l'applique en démarrant et la supprime. Si la demande
est impossible, par exemple parce que le compte à récupérer n'existe pas, le serveur la renomme avec l'extension
`.refused` et explique pourquoi dans son journal.

Sous Linux, le serveur refuse aussi une demande qui est un lien, qui n'appartient pas à root, ou que son groupe ou
d'autres comptes peuvent modifier. La demande de `tidholdctl allowed-networks clear` est contrôlée de la même façon.

Pour savoir quand et comment utiliser ces commandes, voir [Si le serveur a été compromis](operations/emergency.fr.md).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Emergency:LockdownRequestFile` | `lockdown` | Nom du fichier que `tidholdctl lockdown` dépose dans le dossier de données. Il contient `start` ou `lift`. Indiquez un nom de fichier seul, sans dossier. |
| `Tidhold:Emergency:AdministratorRecoveryRequestFile` | `recover-administrator` | Nom du fichier que `tidholdctl recover-admin` dépose dans le dossier de données. Il contient le nom du compte, l'empreinte du lien et sa date d'expiration. Indiquez un nom de fichier seul, sans dossier. |
| `Tidhold:Emergency:MaximumRecoveryLinkLifetime` | `1.00:00:00` (un jour) | Durée de validité maximale d'un lien de récupération, mesurée au moment où le serveur lit la demande. Il refuse un lien valable plus longtemps. Doit dépasser zéro. |

## Migration depuis Nextcloud

`tidholdctl import-nextcloud` dépose une demande dans le dossier de données, puis redémarre le serveur. En démarrant, le
serveur contrôle la demande comme celles de `tidholdctl recover-admin`. Il crée ensuite le compte et son lien
d'invitation, puis importe les agendas et les carnets d'adresses joints. Pour finir, il écrit son compte rendu à côté de
la demande, avec l'extension `.result`, et supprime la demande. Voir
[Passer de Nextcloud à Tidhold](guides/nextcloud-migration.fr.md).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Migration:NextcloudImportRequestFile` | `import-nextcloud` | Nom du fichier que `tidholdctl import-nextcloud` dépose dans le dossier de données. Indiquez un nom de fichier seul, sans dossier. |
| `Tidhold:Migration:MaximumRequestBytes` | `67108864` (64 Mio) | Taille maximale d'une demande, en octets, agendas et carnets d'adresses compris. Le serveur refuse une demande plus grosse. Doit dépasser zéro. |

## Fichiers

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Files:PortableNames` | `true` | Refuse les noms de fichiers et de dossiers que Windows ou un partage SMB refuseraient : `< > : " \| ? *`, un point ou un espace à la fin du nom, les noms de périphériques comme `CON`. Vous pouvez ainsi copier vos données sur n'importe quel disque. Sous Windows, les deux-points restent refusés même avec `false`. |
| `Tidhold:Files:MaximumPathLength` | `1024` | Longueur maximale d'un chemin dans un dossier personnel, en caractères. De 1 à 32767. En plus de cette limite, chaque nom est limité à 255 octets. |
| `Tidhold:Files:MaximumUploadBytes` | `10737418240` | Taille maximale d'un fichier envoyé, en octets (10 Gio par défaut). Nginx Proxy Manager doit accepter des requêtes au moins aussi grosses (`client_max_body_size`). |
| `Tidhold:Files:TransferBufferBytes` | `81920` | Taille de la mémoire tampon par laquelle un envoi passe du réseau au disque, de 4096 à 4194304 octets. Chaque envoi en cours a la sienne. |
| `Tidhold:Files:FlushToDiskBytes` | `8388608` | Quantité de données reçues, en octets, après laquelle le serveur attend que le disque ait tout écrit avant de lire la suite (8 Mio par défaut). Sans cette attente, un réseau plus rapide que le disque remplirait la mémoire de données à écrire, et le système finirait par arrêter un serveur qui en a peu. De 65536 à 1073741824. |
| `Tidhold:Files:FreeSpaceCheckBytes` | `67108864` | Quantité de données reçues, en octets, après laquelle le serveur mesure de nouveau l'espace libre du disque (64 Mio par défaut). S'il devait rester moins de `Tidhold:Storage:MinimumFreeSpaceMegabytes`, l'envoi s'arrête avec une erreur 507. |
| `Tidhold:Files:MaximumConcurrentUploadsPerUser` | `4` | Nombre de fichiers qu'un utilisateur peut envoyer en même temps. Pour un envoi de plus, le serveur répond 429. |
| `Tidhold:Files:MaximumListingEntries` | `10000` | Nombre maximal d'éléments affichés dans un dossier. Les dossiers viennent en premier, et tout est trié par nom. S'il y en a davantage, la liste le signale. |
| `Tidhold:Files:DefaultLocationFolder` | `files` | Dossier du premier emplacement de stockage, créé à la première utilisation. Il doit se trouver dans le dossier de données. Un chemin relatif part de `Tidhold:Storage:DataDirectory`. Dès qu'un emplacement existe, ce réglage ne sert plus. |
| `Tidhold:Files:DefaultLocationName` | `Default` | Nom du premier emplacement de stockage, tel qu'il s'affiche. |
| `Tidhold:Files:LocationNameMaximumLength` | `64` | Longueur maximale du nom d'un emplacement de stockage. De 1 à 64. |
| `Tidhold:Files:HomeArchiveName` | `Files` | Nom de l'archive, sans `.zip`, quand un utilisateur télécharge tout son dossier personnel. Pour les autres dossiers, l'archive prend le nom du dossier. |
| `Tidhold:Files:ArchiveCompressionLevel` | `Fastest` | Niveau de compression des dossiers téléchargés : `Fastest`, `Optimal`, `SmallestSize` ou `NoCompression`. Comme les photos et les vidéos sont déjà compressées, `Fastest` donne presque la même taille pour peu de calcul. |

## Éditeur de texte

Le bouton **Modifier** ouvre un fichier texte directement dans le navigateur (ADR 0044). L'éditeur affiche le texte
brut. Pour un fichier Markdown, il propose aussi un aperçu, qui n'exécute jamais de HTML ni de script.

Si quelqu'un d'autre a modifié le fichier pendant que vous l'aviez ouvert, Tidhold refuse d'enregistrer. L'éditeur vous
propose alors de recharger le fichier ou de garder votre texte. Pour s'en apercevoir, il renvoie avec chaque
enregistrement l'étiquette de la version ouverte.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:TextEditor:Extensions` | `.txt`, `.text`, `.md`, `.markdown`, `.csv`, `.tsv`, `.log`, `.ini`, `.conf`, `.cfg`, `.json`, `.yaml`, `.yml`, `.toml`, `.xml` | Extensions des fichiers que l'éditeur peut ouvrir. Chacune commence par un point. Seuls `.md` et `.markdown` ont un aperçu. Si vous créez un fichier texte sans indiquer d'extension, il reçoit la première de la liste. |
| `Tidhold:TextEditor:MaximumBytes` | `1048576` | Taille maximale d'un fichier ouvert dans l'éditeur, en octets (1 Mio par défaut). De 1 à 67108864. Le navigateur garde le fichier entier en mémoire pendant la modification. |

## Corbeille

Un fichier ou un dossier supprimé va dans la corbeille de son propriétaire, même si c'est un autre utilisateur qui le
supprime dans un partage. Sur le disque, il rejoint un dossier `trash` du même emplacement de stockage (ADR 0019).

Les agendas et les carnets d'adresses supprimés apparaissent dans la même corbeille, et y restent aussi longtemps. Ils
ne quittent pas la base de données, où ils sont seulement marqués comme supprimés (ADR 0048).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Trash:RetentionDays` | `30` | Nombre de jours pendant lesquels un élément reste dans la corbeille avant de disparaître pour de bon. De 1 à 3650. En attendant, il occupe toujours de la place sur le disque. |
| `Tidhold:Trash:PurgeInterval` | `01:00:00` | Temps entre deux purges, qui suppriment les éléments expirés. Minimum : une minute. |
| `Tidhold:Trash:MaximumListedItems` | `1000` | Nombre maximal d'éléments affichés dans la corbeille, les plus récents d'abord. De 1 à 100000. Le filtre par nom cherche dans toute la corbeille, au-delà de cette limite. Vider la corbeille supprime tout, même ce qui n'est pas affiché, par lots de cette taille. |
| `Tidhold:Trash:PurgeBatchSize` | `500` | Nombre d'éléments expirés que Tidhold lit à la fois dans la base pendant la purge. De 1 à 100000. |

## Recherche

Le champ de recherche trouve les fichiers et les dossiers dont le nom contient le texte saisi, en majuscules ou en
minuscules. Il cherche dans l'espace de l'utilisateur et dans ce que l'on partage avec lui (ADR 0030), sans suivre les
liens symboliques.

Chaque recherche parcourt le disque. Les limites ci-dessous évitent qu'une seule d'entre elles l'occupe trop longtemps.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Search:MinimumQueryLength` | `2` | Nombre de caractères à saisir au minimum pour lancer une recherche. De 1 à 255. |
| `Tidhold:Search:MaximumQueryLength` | `255` | Nombre maximal de caractères d'une recherche, ou du filtre de la corbeille. Ne peut ni être inférieur au minimum, ni dépasser 255. |
| `Tidhold:Search:MaximumResults` | `200` | Nombre maximal de résultats. De 1 à 10000. S'il y en avait davantage, la réponse le signale. |
| `Tidhold:Search:MaximumScannedEntries` | `1000000` | Nombre maximal de fichiers et de dossiers parcourus pendant une recherche. De 1 à 10000000. Si la recherche s'arrête avant d'avoir tout vu, la réponse le signale. |
| `Tidhold:Search:MaximumConcurrentPerUser` | `3` | Nombre de recherches qu'un utilisateur peut lancer en même temps. De 1 à 100. Pour une recherche de plus, le serveur répond 429. |

## Dossiers protégés

Un utilisateur peut protéger un de ses dossiers depuis le site. Plus rien ne peut alors modifier ou supprimer ce qui s'y
trouve, quel que soit l'appareil, mais on peut toujours y ajouter des fichiers (ADR 0076). Pour le déverrouiller, il faut
saisir de nouveau son mot de passe, et son second facteur si le compte en a un.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ProtectedFolders:UnlockDuration` | `00:30:00` | Durée pendant laquelle un dossier reste déverrouillé. De une minute à un jour. |
| `Tidhold:ProtectedFolders:MaximumPerAccount` | `100` | Nombre maximal de dossiers qu'un compte peut protéger. De 1 à 1000. |

## Versions

Quand un fichier est remplacé, Tidhold garde l'ancien contenu comme version (ADR 0028). Cela vaut pour un envoi avec
**Remplacer**, pour une écriture par WebDAV et pour la restauration d'une version, qui met elle aussi de côté le contenu
actuel. Depuis le panneau du fichier, l'utilisateur peut télécharger, restaurer ou supprimer chaque version.

Les versions suivent leur fichier quand il est déplacé ou renommé, et disparaissent avec lui. Sur le disque, elles sont
rangées dans le dossier de la corbeille du même emplacement de stockage, et la même purge les supprime.

Elles comptent dans l'espace du propriétaire du fichier. S'il ne lui reste pas assez de place dans son quota, le fichier
est quand même remplacé, mais l'ancien contenu n'est pas gardé.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Versions:Enabled` | `true` | Garde l'ancien contenu d'un fichier quand il est remplacé. Si vous désactivez ce réglage, les versions déjà gardées restent jusqu'à leur expiration. |
| `Tidhold:Versions:RetentionDays` | `30` | Nombre de jours pendant lesquels une version est gardée. De 1 à 3650. |
| `Tidhold:Versions:MaximumPerFile` | `10` | Nombre maximal de versions gardées par fichier. De 1 à 1000. Quand il est dépassé, la plus ancienne est supprimée. |

## Quotas

Vous pouvez limiter l'espace de chaque compte (ADR 0021). Tidhold compte le dossier personnel, la corbeille et les
versions des fichiers. Un fichier envoyé dans un partage compte pour le propriétaire du partage. Un envoi qui ferait
dépasser la limite est refusé avec `507`.

La limite par défaut vaut pour tous les comptes. Dans l'administration, vous pouvez en donner une autre à un compte
précis : un nombre d'octets, ou 0 pour ne pas le limiter.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Quotas:DefaultBytes` | `0` | Limite, en octets, des comptes qui n'ont pas la leur. Avec 0, ils ne sont pas limités. Ne peut pas être négative. |
| `Tidhold:Quotas:UsageCacheDuration` | `00:05:00` | Temps pendant lequel Tidhold réutilise l'espace mesuré pour un compte, au lieu de parcourir de nouveau son dossier personnel. Entre-temps, les envois s'ajoutent à cette mesure. Supprimer définitivement des éléments de la corbeille l'annule, et la vérification suivante mesure de nouveau. Les fichiers ajoutés sur le disque sans passer par Tidhold ne sont comptés qu'après ce délai. Avec 0, chaque envoi déclenche une mesure. |

## Déplacement des dossiers personnels

Vous pouvez déplacer le dossier personnel d'un utilisateur vers un autre emplacement de stockage (ADR 0013). Pendant le
déplacement, ce dossier est en lecture seule. Prévoyez assez de place à l'arrivée : une fois la copie faite, il doit y
rester au moins `Tidhold:Storage:MinimumFreeSpaceMegabytes` d'espace libre.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:HomeMoves:CopyBufferBytes` | `1048576` | Taille de la mémoire tampon qui sert à copier chaque fichier, puis à le relire pour contrôler son empreinte SHA-256. De 4096 à 4194304 octets. Il n'y en a jamais plus d'une, car Tidhold ne fait qu'un déplacement à la fois. |
| `Tidhold:HomeMoves:MaximumPasses` | `3` | Nombre de copies que Tidhold tente avant d'abandonner le déplacement. Une écriture commencée avant le déplacement peut modifier des fichiers pendant la première copie. Tidhold recopie alors ces fichiers, jusqu'à ce que plus rien ne change. Minimum : 1. |
| `Tidhold:HomeMoves:ProgressSaveInterval` | `00:00:02` | Temps minimal entre deux mises à jour du nombre d'octets copiés, que l'administration affiche. Doit dépasser zéro. |
| `Tidhold:HomeMoves:MaximumListedMoves` | `50` | Nombre maximal de déplacements affichés dans l'administration, les plus récents d'abord. De 1 à 1000. |

## Partages

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Shares:DirectoryQueryMinimumLength` | `2` | Nombre de caractères à saisir au minimum pour chercher une personne ou un groupe avec qui partager. Une seule requête ne peut ainsi pas donner la liste de tous les comptes. |
| `Tidhold:Shares:DirectoryQueryMaximumLength` | `64` | Longueur maximale du texte recherché. Ne peut pas être inférieure à `DirectoryQueryMinimumLength`. |
| `Tidhold:Shares:DirectorySearchLimit` | `30` | Nombre de recherches de personnes et de groupes qu'un utilisateur peut faire pendant la période `DirectorySearchWindow`. Ensuite, le serveur répond 429. Minimum : 1. |
| `Tidhold:Shares:DirectorySearchWindow` | `00:01:00` | Période sur laquelle `DirectorySearchLimit` est compté. Doit dépasser zéro. |
| `Tidhold:Shares:DirectoryMaximumResults` | `20` | Nombre maximal de comptes, et de groupes, affichés par une recherche. De 1 à 1000. Les comptes désactivés n'apparaissent jamais, ni la personne qui cherche. |

## Liens publics

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:PublicLinks:DefaultLifetime` | `7.00:00:00` | Durée de validité que l'interface propose pour un nouveau lien. Au moins un jour, et pas plus que `MaximumLifetime`. |
| `Tidhold:PublicLinks:MaximumLifetime` | `90.00:00:00` | Durée de validité maximale d'un lien public. L'utilisateur choisit une date d'expiration dans cette limite. Doit dépasser zéro. |
| `Tidhold:PublicLinks:PasswordMinimumLength` | `8` | Longueur minimale du mot de passe d'un lien. Minimum : 1. |
| `Tidhold:PublicLinks:PasswordMaximumLength` | `128` | Longueur maximale du mot de passe d'un lien. Ne peut pas être inférieure à `PasswordMinimumLength`. |
| `Tidhold:PublicLinks:MaximumDownloadLimit` | `100000` | Valeur la plus haute qu'un utilisateur peut choisir quand il limite le nombre de téléchargements d'un lien. Minimum : 1. |
| `Tidhold:PublicLinks:MaximumLinksPerUser` | `500` | Nombre de liens qu'un utilisateur peut avoir en même temps. Les liens expirés ne comptent pas. Minimum : 1. |
| `Tidhold:PublicLinks:UnlockLifetime` | `01:00:00` | Temps pendant lequel un visiteur qui a donné le bon mot de passe peut rouvrir le lien dans le même navigateur sans le ressaisir. Doit dépasser zéro. |
| `Tidhold:PublicLinks:RobotsTag` | `noindex, nofollow` | Valeur de l'en-tête `X-Robots-Tag` des pages de lien. Elle demande aux moteurs de recherche de ne pas les référencer. |
| `Tidhold:PublicLinks:UnlockMaxFailures` | `10` | Nombre de mauvais mots de passe après lequel un lien n'en accepte plus aucun pendant `UnlockLockoutDuration`. Les essais comptent ensemble, même s'ils viennent d'adresses différentes. Minimum : 1. |
| `Tidhold:PublicLinks:UnlockLockoutDuration` | `00:15:00` | Temps pendant lequel un lien refuse les mots de passe après `UnlockMaxFailures` échecs. Les échecs plus anciens que ce délai ne comptent plus. Doit dépasser zéro. |
| `Tidhold:PublicLinks:MaximumListedLinks` | `1000` | Nombre maximal de liens affichés sur la page **Liens publics**, y compris les liens expirés. S'il y en a trop, Tidhold garde ceux qui expirent le plus tard, donc d'abord les liens encore valides. Minimum : 1. |
| `Tidhold:PublicLinks:TrackedLinks` | `10000` | Nombre de liens dont Tidhold compte en même temps les mauvais mots de passe, en mémoire. Quand ce nombre est atteint, un lien de plus n'est suivi que lorsqu'un autre n'a plus d'échec récent. Minimum : 1. |
| `Tidhold:PublicLinks:MaximumDropMegabytes` | `10240` | Quantité totale maximale qu'un lien de dépôt peut recevoir, en mégaoctets. Un lien créé sans préciser de quantité reçoit cette valeur. Minimum : 1. |
| `Tidhold:PublicLinks:MaximumDropFiles` | `100` | Nombre de fichiers qu'un visiteur peut envoyer en une fois par un lien de dépôt. Minimum : 1. |
| `Tidhold:PublicLinks:MaximumDropFilesPerLink` | `1000` | Nombre total de fichiers qu'un lien de dépôt peut recevoir, quelle que soit leur taille. Ne peut pas être inférieur à `MaximumDropFiles`. |
| `Tidhold:PublicLinks:MaximumConcurrentDropsPerLink` | `2` | Nombre d'envois qu'un lien de dépôt accepte en même temps. Ils ne réduisent jamais le nombre d'envois permis au propriétaire du lien. Minimum : 1. |
| `Tidhold:PublicLinks:UnlockFormMaximumBytes` | `4096` | Taille maximale, en octets, du formulaire de mot de passe qu'un visiteur envoie. Minimum : 64. |
| `Tidhold:PublicLinks:ExpiredLinkRetention` | `30.00:00:00` | Temps pendant lequel un lien expiré reste sur la page **Liens publics**, où son propriétaire peut encore le prolonger. Ensuite, le serveur le supprime. De zéro à 3650 jours. Avec zéro, un lien disparaît au premier nettoyage qui suit son expiration. Seul le lien est supprimé : les fichiers du dossier restent, y compris ceux reçus par un lien de dépôt. |
| `Tidhold:PublicLinks:ExpiredLinkCleanupInterval` | `01:00:00` | Temps entre deux nettoyages, qui suppriment les liens expirés depuis plus longtemps que `ExpiredLinkRetention`. Minimum : une minute. Une modification s'applique après un redémarrage. |
| `Tidhold:PublicLinks:ExpiredLinkCleanupBatchSize` | `500` | Nombre maximal de liens expirés supprimés par une même requête SQL. De 1 à 100000. Même s'il y en a beaucoup à supprimer, la base n'est ainsi jamais bloquée longtemps. |

## Miniatures

Tidhold crée les miniatures des images avec libvips (ADR 0011).

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Thumbnails:Size` | `256` | Largeur et hauteur maximales d'une miniature, en pixels. De 16 à 2048. Une image plus petite n'est pas agrandie. |
| `Tidhold:Thumbnails:Quality` | `75` | Qualité des miniatures, au format WebP. De 1 à 100. |
| `Tidhold:Thumbnails:Extensions` | `.jpg`, `.jpeg`, `.png`, `.webp`, `.gif`, `.tif`, `.tiff`, `.avif` | Extensions des fichiers qui ont une miniature dans l'interface. Les autres gardent leur icône. Chaque extension commence par un point. |
| `Tidhold:Thumbnails:Loaders` | `VipsForeignLoadJpegSource`, `VipsForeignLoadPngSource`, `VipsForeignLoadWebpSource`, `VipsForeignLoadNsgifSource`, `VipsForeignLoadTiffSource`, `VipsForeignLoadHeifSource` | Chargeurs libvips autorisés à lire une image. libvips choisit le chargeur d'après le contenu du fichier, pas d'après son nom. Si ce chargeur n'est pas dans la liste, le fichier n'a pas de miniature. |
| `Tidhold:Thumbnails:SourceMaximumBytes` | `104857600` (100 Mio) | Taille maximale, en octets, d'un fichier dont Tidhold fait une miniature. |
| `Tidhold:Thumbnails:MaximumPixels` | `40000000` | Taille maximale, en pixels (largeur fois hauteur), d'une image dont Tidhold fait une miniature. Elle est vérifiée avant le décodage. Ce réglage limite surtout la mémoire utilisée, soit environ 120 Mo par défaut. En effet, les JPEG progressifs, les PNG entrelacés et certains TIFF sont décodés en entier, à raison d'environ 3 octets par pixel. |
| `Tidhold:Thumbnails:MaximumConcurrent` | `1` | Nombre de miniatures créées en même temps. Chacune demande quelques Mo de mémoire. Minimum : 1. |
| `Tidhold:Thumbnails:MaximumWaiting` | `64` | Nombre de requêtes qui peuvent attendre une miniature. Pour une requête de plus, le serveur répond 503 et le fichier garde son icône. Minimum : 0. |
| `Tidhold:Thumbnails:BusyRetryAfter` | `00:00:05` | Délai après lequel le serveur invite le client à réessayer (`Retry-After`) quand toutes les places sont prises. |
| `Tidhold:Thumbnails:LibvipsThreads` | `1` | Nombre de threads que libvips utilise pour une image. Avec plus de threads, la création va plus vite mais demande plus de mémoire. |
| `Tidhold:Thumbnails:SandboxCommand` | vide | Chemin complet du programme qui enferme le processus des miniatures dans un bac à sable, comme `/usr/local/bin/tidhold-thumbnail`. Ce programme s'appuie sur bubblewrap. `get-tidhold.sh` remplit ce réglage si le serveur peut créer des bacs à sable. Si vous le laissez vide, le processus des miniatures se lance sans bac à sable, mais reste séparé du serveur. Si le chemin ne mène à aucun fichier, le serveur ne démarre pas. Pour écrire votre propre programme : il reçoit le programme du serveur et ses arguments, avec le dossier de travail en dernier. |
| `Tidhold:Thumbnails:Timeout` | `00:00:30` | Temps accordé au processus des miniatures pour une image. S'il le dépasse, Tidhold l'arrête et le fichier garde son icône. |
| `Tidhold:Thumbnails:OutputMaximumBytes` | `1048576` (1 Mio) | Taille maximale, en octets, d'une miniature. Le serveur se méfie de tout ce que produit le processus des miniatures. Il refuse un résultat trop gros, qui n'est pas un fichier ordinaire ou qui n'est pas une image WebP. Le fichier d'origine garde alors son icône. |
| `Tidhold:Thumbnails:CacheMaximumBytes` | `1073741824` (1 Gio) | Taille maximale du cache des miniatures, en octets. Au-delà, Tidhold retire d'abord ce qui n'a pas servi depuis longtemps. |
| `Tidhold:Thumbnails:CacheTrimInterval` | `01:00:00` | Temps entre deux nettoyages du cache des miniatures et de celui des documents, qui les ramènent à leur taille maximale. |

## Aperçus

Tidhold affiche les documents en PDF, sans qu'il faille les télécharger. Sur un ordinateur, il utilise la visionneuse
PDF du navigateur (ADR 0011). Sur un téléphone et dans l'application installée, il utilise la sienne (ADR 0058). Pour
les documents bureautiques, il faut LibreOffice, qui les convertit d'abord en PDF. Le
[guide des aperçus](operations/previews.fr.md) explique comment l'installer.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Previews:PdfExtensions` | `.pdf` | Extensions des fichiers affichés tels quels. Tidhold vérifie d'abord qu'ils commencent bien comme un PDF. Chaque extension commence par un point. |
| `Tidhold:Previews:ConvertedExtensions` | `.doc`, `.docx`, `.odt`, `.rtf`, `.xls`, `.xlsx`, `.ods`, `.ppt`, `.pptx`, `.odp` | Extensions des documents que LibreOffice convertit en PDF, si `LibreOfficePath` est renseigné. Chaque extension commence par un point. |
| `Tidhold:Previews:LibreOfficePath` | vide | Chemin complet du programme LibreOffice (`soffice`), ou d'un script qui le lance dans un environnement isolé. Laissez vide pour ne rien convertir. Si le chemin ne mène à aucun fichier, le serveur ne démarre pas. |
| `Tidhold:Previews:ConversionTimeout` | `00:01:00` | Temps accordé à une conversion. Si elle le dépasse, Tidhold arrête LibreOffice et le document n'a pas d'aperçu. |
| `Tidhold:Previews:MaximumConcurrentConversions` | `1` | Nombre de conversions faites en même temps. Chacune lance un LibreOffice, qui utilise 100 à 200 Mo de mémoire. Minimum : 1. |
| `Tidhold:Previews:MaximumWaiting` | `8` | Nombre de requêtes qui peuvent attendre une conversion. Pour une requête de plus, le serveur répond 503. Minimum : 0. |
| `Tidhold:Previews:BusyRetryAfter` | `00:00:10` | Délai après lequel le serveur invite le client à réessayer (`Retry-After`) quand toutes les places de conversion sont prises. |
| `Tidhold:Previews:SourceMaximumBytes` | `52428800` (50 Mio) | Taille maximale, en octets, d'un document à convertir. |
| `Tidhold:Previews:OutputMaximumBytes` | `104857600` (100 Mio) | Taille maximale, en octets, du PDF obtenu. Elle est utile parce qu'un petit tableur compressé peut donner un PDF énorme. Si le PDF la dépasse, Tidhold l'abandonne et le document n'a pas d'aperçu. |
| `Tidhold:Previews:CacheDirectory` | vide | Chemin complet du dossier où Tidhold garde les miniatures et les documents convertis. Laissez vide pour utiliser le dossier `cache` du dossier de données. Vous pouvez supprimer ce cache à tout moment. Il contient des aperçus des fichiers de tous les utilisateurs, donc il ne peut se trouver dans aucun emplacement de stockage. |
| `Tidhold:Previews:CacheMaximumBytes` | `1073741824` (1 Gio) | Taille maximale du cache des documents convertis, en octets. Au-delà, Tidhold retire d'abord ce qui n'a pas servi depuis longtemps. |

## Groupes

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Groups:NameMaximumLength` | `64` | Longueur maximale du nom d'un groupe. De 1 à 256. Deux noms qui ne diffèrent que par les majuscules sont considérés comme identiques. |

## Passkeys

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Passkeys:ServerDomain` | vide | Domaine auquel les clés d'accès sont liées, par exemple `cloud.example.org`. Si vous laissez vide, Tidhold utilise le nom d'hôte de chaque requête. Attention : si vous changez ce domaine plus tard, les clés d'accès existantes ne fonctionneront plus. |
| `Tidhold:Passkeys:AuthenticatorTimeout` | `00:05:00` | Temps laissé à l'utilisateur pour répondre sur son téléphone ou sa clé de sécurité. Certains navigateurs n'en tiennent pas compte. |
| `Tidhold:Passkeys:NameMaximumLength` | `64` | Longueur maximale du nom d'une clé d'accès, par exemple « Téléphone ». |
| `Tidhold:Passkeys:MaximumPerUser` | `20` | Nombre maximal de clés d'accès par compte. |

## Mots de passe

Tidhold ne garde pas les mots de passe des comptes et des liens, seulement leur empreinte, calculée avec Argon2id
(ADR 0043). Plus ce calcul coûte cher, plus il est difficile de retrouver un mot de passe à partir d'une empreinte
volée.

Si vous changez ce coût, il s'applique tout de suite aux nouveaux mots de passe. Pour les autres, l'empreinte est
recalculée la prochaine fois que le mot de passe est saisi correctement.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Passwords:HashMemoryMegabytes` | `19` | Mémoire utilisée pour calculer une empreinte, en mégaoctets. De 1 à 1024. Plus elle est grande, plus chaque essai sur une empreinte volée coûte cher à l'attaquant. |
| `Tidhold:Passwords:HashIterations` | `2` | Nombre de passes d'Argon2id sur cette mémoire. De 1 à 16. Chaque passe allonge toutes les connexions. |
| `Tidhold:Passwords:MaximumConcurrentHashes` | `2` | Nombre d'empreintes calculées en même temps. Minimum : 1. Chaque calcul occupe `HashMemoryMegabytes` jusqu'à ce qu'il soit terminé. Avec les valeurs par défaut, une rafale de connexions utilise moins de 40 Mo. Une modification s'applique après un redémarrage. |
| `Tidhold:Passwords:MaximumHashWait` | `00:00:05` | Temps maximal qu'une connexion ou un changement de mot de passe peut attendre son tour. Il commence dès l'arrivée de la demande, et inclut l'attente derrière d'autres vérifications du même compte ou de la même adresse. Ensuite, le serveur répond `503` avec `Retry-After`. Ce refus n'est pas compté comme un échec, ni pour le compte ni pour l'adresse. |
| `Tidhold:Passwords:LegacyHashCheckInterval` | `00:05:00` | Temps entre deux recherches des comptes dont l'empreinte date d'avant Argon2id. Tant qu'il en reste un, la réponse à un nom d'utilisateur inconnu prend aussi le temps de vérifier une telle empreinte. Personne ne peut donc deviner quels comptes existent en mesurant les temps de réponse. Zéro ou plus. |
| `Tidhold:Passwords:BusyWarningInterval` | `00:01:00` | Temps minimal entre deux avertissements dans le journal quand le serveur répond `503` parce que tous les calculs d'empreinte sont occupés. Une rafale de connexions ne remplit ainsi pas le journal : les demandes refusées entre-temps sont comptées dans l'avertissement suivant. Doit dépasser zéro. |
| `Tidhold:Passwords:RefuseLeakedPasswords` | `true` | Refuse un nouveau mot de passe, de compte ou de lien, s'il figure dans la liste d'environ 100 000 mots de passe divulgués fournie avec Tidhold. Changer les majuscules ne suffit pas à le faire accepter. Tidhold n'interroge aucun service extérieur. |

## Protection de la connexion

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:SignInProtection:AccountMaxFailures` | `5` | Nombre d'échecs de connexion à la suite qui verrouillent un compte. |
| `Tidhold:SignInProtection:AccountLockoutDuration` | `00:05:00` | Durée du premier verrouillage d'un compte. Elle double à chaque nouveau verrouillage, jusqu'à ce que l'utilisateur réussisse à se connecter. Un administrateur peut aussi déverrouiller le compte. |
| `Tidhold:SignInProtection:AddressMaxFailures` | `20` | Nombre d'échecs de connexion qui verrouillent une adresse, quels que soient les comptes essayés. En IPv6, Tidhold compte par réseau, de la taille fixée par `Tidhold:RateLimiting:Ipv6PrefixLength`. |
| `Tidhold:SignInProtection:AddressLockoutDuration` | `00:05:00` | Durée du premier verrouillage d'une adresse. Elle double à chaque nouveau verrouillage. En attendant, l'adresse reçoit `429` avec `Retry-After`. |
| `Tidhold:SignInProtection:MaximumLockoutDuration` | `1.00:00:00` | Durée maximale d'un verrouillage. Si une adresse ne fait aucune erreur pendant ce temps, son prochain verrouillage reprend la durée du premier. |
| `Tidhold:SignInProtection:TrackedAddresses` | `10000` | Nombre d'adresses dont Tidhold retient les échecs, en mémoire. Si toutes sont verrouillées, il ne compte plus ceux des nouvelles adresses, mais continue de les inscrire au journal de sécurité, que lit fail2ban. |

## Reverse proxy

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ReverseProxy:KnownProxies` | vide | Adresses IP des proxys, par exemple celle de Nginx Proxy Manager. Tidhold n'accepte `X-Forwarded-For` et `X-Forwarded-Proto` que s'ils viennent de ces adresses. |
| `Tidhold:ReverseProxy:KnownNetworks` | vide | Même rôle, pour des réseaux entiers au format CIDR (`172.18.0.0/16`). |
| `Tidhold:ReverseProxy:ForwardLimit` | `1` | Nombre de proxys placés devant Tidhold, en partant du plus proche. Si un CDN précède Nginx Proxy Manager, indiquez `2` et déclarez les deux. |

Derrière un proxy, déclarez son adresse dans l'une de ces listes. Sinon, Tidhold ignore les en-têtes transmis et ne voit
que l'adresse de la connexion TCP, donc celle du proxy : tous les clients partagent alors une seule et même limite. Pour
vous alerter, il écrit un seul avertissement dans son journal quand une adresse non déclarée envoie `X-Forwarded-For`,
et nomme cette adresse.

## Limitation de débit

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:RateLimiting:PermitLimit` | `300` | Nombre de requêtes acceptées par période. Tidhold compte par compte pour un utilisateur connecté, et par adresse pour les autres. Vous pouvez donner à un compte sa propre limite (**Administration > Utilisateurs > Limite de requêtes**). Une modification faite dans l'administration s'applique tout de suite. |
| `Tidhold:RateLimiting:SyncPermitLimit` | `3000` | Nombre de requêtes acceptées par période pour Tidhold Sync et WebDAV, par compte. Ce compte est tenu à part : une grosse synchronisation ne bloque donc pas le navigateur de la même personne. La limite propre à un compte s'applique aussi ici si elle est inférieure à `PermitLimit`, ou supérieure à cette valeur. Une modification faite dans l'administration s'applique tout de suite. |
| `Tidhold:RateLimiting:Window` | `00:01:00` | Durée de la période. Un client qui dépasse la limite reçoit `429`, avec un `Retry-After` égal à cette durée en secondes. |
| `Tidhold:RateLimiting:ExemptPaths` | vide | Débuts de chemins que Tidhold ne limite jamais. Chacun commence par `/`. Les contrôles de santé n'en font pas partie par défaut, car le proxy les rend accessibles depuis Internet. Une entrée vide ou `/` seul empêche le démarrage. |
| `Tidhold:RateLimiting:Ipv6PrefixLength` | `64` | Taille des réseaux par lesquels Tidhold compte les clients IPv6. Une connexion domestique reçoit en effet tout un /64, et peut y changer d'adresse à volonté. |

## Clés de session

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:DataProtection:KeysDirectory` | `keys` sous le dossier de données | Dossier des clés qui protègent les cookies de connexion, les jetons anti-falsification, les liens de compte et les liens publics déverrouillés. Pensez à sauvegarder ces clés avec le dossier de données : si vous les perdez, tout le monde est déconnecté et les liens déjà envoyés ne fonctionnent plus. Elles restent valables après un redémarrage, une mise à jour ou un retour en arrière. Seul le compte de service peut les lire. Indiquez un chemin absolu. Si Tidhold ne peut pas écrire dans ce dossier, il ne démarre pas. |

## Journal de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Security:LogFile` | `logs/security.log` sous le dossier de données | Fichier lu par fail2ban ou CrowdSec. Voir [fail2ban](operations/fail2ban.fr.md). |
| `Tidhold:Security:MaximumPathLength` | `256` | Longueur maximale du chemin de requête inscrit sur une ligne, une fois encodé. Sans cette limite, un client pourrait remplir le disque avec des URL très longues. |
| `Tidhold:Security:EventInterval` | `00:01:00` | Temps pendant lequel Tidhold n'inscrit qu'une fois, pour un même client, les requêtes refusées par la limitation de débit ou venant d'une adresse verrouillée. Les échecs de connexion et de code d'installation sont toujours inscrits, car fail2ban les compte un par un. Avec `00:00:00`, chaque événement est inscrit. |
| `Tidhold:Security:TrackedClients` | `10000` | Nombre de clients que Tidhold retient pendant cet intervalle. Si la liste est pleine de clients récents, les événements des nouveaux sont quand même inscrits. |
| `Tidhold:Security:QueueCapacity` | `1000` | Nombre de lignes qui peuvent attendre d'être écrites. Au-delà, les nouvelles sont abandonnées, et le journal de l'application indique combien. |

## Contrôles de santé

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Health:CacheDuration` | `00:00:05` | Temps pendant lequel Tidhold réutilise une réponse saine du contrôle de disponibilité, au lieu de refaire le travail sur le disque à chaque appel. `00:00:00` désactive ce cache. |
| `Tidhold:Health:StorageProbeTimeout` | `00:00:10` | Temps laissé à un emplacement de stockage pour répondre au contrôle `storage-locations`. S'il ne répond pas à temps, il est signalé en `Degraded`. Un disque réseau en panne ne bloque donc pas les contrôles. Doit dépasser zéro. |

## Discussion

Les comptes peuvent s'écrire entre eux, ou écrire à leurs groupes (ADR 0026). Les nouveaux messages apparaissent tout de
suite dans les pages ouvertes : le serveur les envoie par un flux d'événements, sur `/api/chat/events`. Vous n'avez rien
à régler dans Nginx Proxy Manager, car le serveur lui demande déjà de ne pas mettre ce flux en mémoire tampon.

Si vous désactivez la discussion, ses routes n'existent plus et l'interface la masque.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Chat:Enabled` | `true` | Active la discussion. Une modification s'applique après un redémarrage. |
| `Tidhold:Chat:MessageMaximumLength` | `4000` | Longueur maximale d'un message, en caractères. De 1 à 20000. Les espaces au début et à la fin ne comptent pas. |
| `Tidhold:Chat:TitleMaximumLength` | `100` | Longueur maximale du nom d'une discussion, en caractères. De 1 à 200. |
| `Tidhold:Chat:MaximumMembers` | `50` | Nombre maximal de participants à une discussion, y compris celui qui l'a créée. Minimum : 2. |
| `Tidhold:Chat:PageSize` | `50` | Nombre de messages chargés à la fois. Les plus anciens arrivent quand le lecteur remonte. Minimum : 1. |
| `Tidhold:Chat:StreamLifetime` | `00:15:00` | Temps après lequel le serveur ferme un flux d'événements. La page en ouvre aussitôt un autre, ce qui oblige à revérifier la session. Une session révoquée depuis un autre appareil ne reçoit donc plus de messages passé ce délai. |
| `Tidhold:Chat:KeepAliveInterval` | `00:00:25` | Temps après lequel le serveur envoie un événement vide sur un flux inactif, pour que le proxy ne le coupe pas. Choisissez une valeur plus courte que le délai de lecture de ce proxy, qui est de 60 secondes pour nginx. |
| `Tidhold:Chat:MaximumListedConversations` | `200` | Nombre maximal de discussions affichées, en commençant par les plus récemment actives. Minimum : 1. |
| `Tidhold:Chat:RequestBodyLimit` | `32768` | Taille maximale, en octets, d'une requête de discussion. Il faut au moins six fois `MessageMaximumLength`, plus 1024, car un caractère peut occuper six octets en JSON. Sinon, le serveur refuse de démarrer. Une modification s'applique après un redémarrage. |
| `Tidhold:Chat:MaximumStreamsPerUser` | `4` | Nombre de flux qu'un compte peut garder ouverts en même temps, à raison d'un par onglet ou par appareil. Un flux de plus est refusé avec `429`, et la page réessaie plus tard. Gardez HTTP/2 activé sur le proxy : en HTTP/1.1, un navigateur ouvre au plus six connexions vers un même site, et plusieurs onglets peuvent les prendre toutes. |
| `Tidhold:Chat:StreamBufferSize` | `100` | Nombre de messages mis de côté pour une page qui les lit lentement. Au-delà, les plus anciens sont abandonnés et la page recharge la discussion. |
| `Tidhold:Chat:RetentionDays` | `0` | Nombre de jours pendant lesquels un message est gardé. De 0 à 3650. Avec 0, tous les messages sont gardés. Personne ne peut supprimer un message à la main, pas même son auteur. Une discussion reste en place même quand son dernier message a disparu (ADR 0036). |
| `Tidhold:Chat:RetentionBatchSize` | `1000` | Nombre maximal de messages supprimés par une même requête SQL. De 1 à 100000. Même s'il y en a beaucoup à supprimer, la base n'est ainsi jamais bloquée longtemps. |
| `Tidhold:Chat:RetentionInterval` | `01:00:00` | Temps entre deux nettoyages, qui suppriment les messages trop anciens. Minimum : une minute. Une modification s'applique après un redémarrage. |
| `Tidhold:Chat:Directory` | `Everyone` | Personnes à qui chacun peut écrire, ou qu'il peut inviter (ADR 0038). Avec `Everyone`, ce sont tous les comptes actifs. Avec `SharedGroups`, ce sont seulement ceux qui ont au moins un groupe en commun avec lui. La même liste sert à choisir avec qui partager (ADR 0072). Si `Tidhold:Chat:Enabled` vaut `false`, le partage ne propose que les personnes qui ont un groupe en commun. On ne voit la présence que des personnes de cette liste. Un compte désactivé ou supprimé n'y figure jamais. Réglage sensible : `Everyone` fait connaître le nom de chaque compte à tous les autres. |
| `Tidhold:Chat:MaximumListedPeople` | `500` | Nombre maximal de personnes proposées pour une nouvelle discussion ou un partage, par ordre alphabétique. Minimum : 1. |
| `Tidhold:Chat:PresenceOnlineWindow` | `00:02:00` | Temps pendant lequel une personne reste affichée en ligne après le dernier signal de l'une de ses pages. Doit dépasser zéro. |
| `Tidhold:Chat:PresenceAwayWindow` | `00:15:00` | Temps après lequel une personne passe d'absente à hors ligne, toujours depuis le dernier signal de l'une de ses pages. Elle est absente entre `PresenceOnlineWindow` et cette durée, qui doit être la plus longue des deux. |
| `Tidhold:Chat:PresenceHeartbeatInterval` | `00:01:00` | Temps entre deux signaux de présence envoyés par une page visible. Doit dépasser zéro et rester inférieur à `PresenceOnlineWindow`. Sinon, quelqu'un dont la page est ouverte pourrait apparaître absent. |

## API

L'API ouvre Tidhold aux scripts et aux programmes comme Home Assistant. Elle répond sous `/api/v1/`, et le
[guide de l'API](api.fr.md) explique comment l'appeler. Le programme s'identifie avec un jeton d'API personnel, qu'il
envoie dans l'en-tête `Authorization: Bearer` (ADR 0041).

- Chacun crée ses jetons sur la page **Votre compte**. Il leur donne une date d'expiration et seulement les droits
  nécessaires.
- Pour un compte de service, c'est un administrateur qui crée les jetons, dans le panneau de détails de l'utilisateur.
- Un jeton ne donne jamais accès à l'administration ni à la sécurité d'un compte.
- Un jeton faux, expiré ou révoqué est compté pour l'adresse, comme un échec de connexion (voir la section Protection de
  la connexion). Il est inscrit au journal sous `api-token-rejected`, que le filtre fail2ban fourni sait lire.
- Verrouiller le serveur révoque tous les jetons.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ApiTokens:MaximumPerAccount` | `20` | Nombre maximal de jetons par compte. Minimum : 1. |
| `Tidhold:ApiTokens:MaximumLifetimeDays` | `365` | Durée de validité maximale d'un jeton, en jours. De 1 à 3650. Aucun jeton n'est valable indéfiniment. |
| `Tidhold:ApiTokens:NameMaximumLength` | `100` | Longueur maximale du nom d'un jeton, en caractères. De 1 à 200. |
| `Tidhold:ApiTokens:MaximumNetworks` | `20` | Nombre maximal de réseaux auxquels un jeton peut être limité. De 1 à 64. |
| `Tidhold:ApiTokens:LastUsedUpdateInterval` | `00:05:00` | Temps minimal entre deux mises à jour de la date de dernière utilisation d'un jeton. Un script qui envoie beaucoup de requêtes ne provoque ainsi pas une écriture dans la base à chaque fois. Ne peut pas être négatif. |

## WebDAV

Avec WebDAV, un ordinateur ou une application de téléphone ouvre le dossier personnel comme un lecteur réseau, à
l'adresse `https://<votre domaine>/dav/` (ADR 0027).

**Les mots de passe d'application**

- L'utilisateur crée un mot de passe d'application sur la page **Votre compte**, et le donne au client WebDAV. Le mot de
  passe du compte ne fonctionne pas ici.
- Un mot de passe d'application pour les fichiers n'ouvre que `/dav/`, `/dav-shares/` et `/dav-sync/` (voir la section
  Synchronisation). Celui des agendas et contacts n'ouvre aucune de ces adresses (voir la section Agendas et contacts).
- Un mot de passe d'application peut être limité à un dossier, qui devient alors le haut de `/dav/`. Il n'ouvre aucun
  partage et ne montre pas l'espace occupé par le compte (ADR 0044). Si ce dossier est supprimé ou remplacé, le mot de
  passe n'ouvre plus rien, même si un autre dossier prend sa place.
- Un mauvais mot de passe d'application est compté pour l'adresse, comme un échec de connexion (voir la section
  Protection de la connexion). Il est inscrit au journal sous `app-password-failed`, que le filtre fail2ban fourni sait
  lire.

**Les fichiers**

- Un élément supprimé va dans la corbeille.
- Quand un client verrouille un élément, les autres ne peuvent pas le modifier tant que le verrou n'est pas levé ou
  expiré (ADR 0029).
- Chaque fichier porte une étiquette (ETag), qui change avec son contenu. Si un client renvoie l'étiquette qu'il a lue
  dans `If-Match`, il reçoit `412` quand le fichier a changé depuis. Avec `If-None-Match: *`, il est sûr de ne pas
  écraser un fichier existant.
- L'étiquette d'un dossier ne change pas quand son contenu change. Pour un dossier, tout `If-Match` autre que `*` reçoit
  donc `412`.

Si vous désactivez WebDAV, ses routes n'existent plus et la page **Votre compte** masque les mots de passe
d'application.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Dav:Enabled` | `true` | Active WebDAV. Une modification s'applique après un redémarrage. |
| `Tidhold:Dav:MaximumAppPasswords` | `20` | Nombre maximal de mots de passe d'application par compte. Minimum : 1. |
| `Tidhold:Dav:NameMaximumLength` | `100` | Longueur maximale du nom d'un mot de passe d'application, en caractères. De 1 à 200. |
| `Tidhold:Dav:LastUsedUpdateInterval` | `00:05:00` | Temps minimal entre deux mises à jour de la date de dernière utilisation d'un mot de passe d'application. Un client qui envoie beaucoup de requêtes ne provoque ainsi pas une écriture dans la base à chaque fois. Ne peut pas être négatif. |
| `Tidhold:Dav:MaximumListingEntries` | `10000` | Nombre maximal d'éléments affichés dans un dossier. WebDAV ne sait pas afficher la suite. Un dossier plus grand est donc refusé (code 507) au lieu d'être affiché en partie, car un logiciel qui en fait une copie supprimerait le reste. Minimum : 1. |
| `Tidhold:Dav:LockTimeout` | `01:00:00` | Durée d'un verrou. Pendant ce temps, ni les autres clients ni l'interface web ne peuvent modifier l'élément. Un client qui en a encore besoin renouvelle son verrou avant la fin. S'il l'abandonne, le verrou expire tout seul. Minimum : une seconde. |
| `Tidhold:Dav:MaximumLocksPerAccount` | `1000` | Nombre de verrous qu'un compte peut avoir en même temps. Un verrou de plus est refusé avec 503. Minimum : 1. |
| `Tidhold:Dav:Realm` | `Tidhold` | Nom que le client affiche quand il demande le nom d'utilisateur et le mot de passe d'application. Caractères ASCII imprimables uniquement, sans guillemet ni barre oblique inverse. |

## Synchronisation

Un client comme Tidhold Sync garde un dossier de l'ordinateur identique aux fichiers du compte (ADR 0059). Il se
connecte avec un mot de passe d'application pour les fichiers et écrit par WebDAV, dont ce module a besoin. Les adresses
`/dav-sync/` lui servent à :

- lister les fichiers ;
- savoir ce qui a changé depuis sa dernière visite ;
- être prévenu aussitôt d'un changement ;
- envoyer un gros fichier en plusieurs parties, et reprendre après une coupure.

Pour cela, le serveur note dans un journal chaque changement fait dans Tidhold. Si vous modifiez un fichier directement
sur le disque du serveur, le journal n'en sait rien. Les clients s'en aperçoivent seulement quand ils relisent la liste
complète.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Sync:Enabled` | `true` | Active les adresses `/dav-sync/`. Même quand elles sont désactivées, le serveur continue de tenir le journal, pour que les clients ne manquent rien. Une modification s'applique après un redémarrage. |
| `Tidhold:Sync:JournalRetentionDays` | `90` | Nombre de jours pendant lesquels le journal est gardé. De 1 à 3650. Un ordinateur resté éteint plus longtemps relit la liste complète quand il revient. Aucun fichier n'est perdu ni supprimé. |
| `Tidhold:Sync:EntriesReadAtOnce` | `1000` | Nombre de fichiers et dossiers que le serveur prépare avant de les envoyer, quand Tidhold Sync demande la liste complète. De 1 à 100000. Un nombre plus grand va un peu plus vite et prend plus de mémoire. |
| `Tidhold:Sync:MaximumChangesPerAnswer` | `1000` | Nombre maximal de changements dans une réponse. De 1 à 100000. S'il y en a d'autres, le client demande la suite. |
| `Tidhold:Sync:KeepAliveInterval` | `00:00:30` | Temps après lequel le serveur envoie un événement vide sur un flux inactif, pour que les proxys ne le coupent pas. Minimum : une seconde. |
| `Tidhold:Sync:MaximumConcurrentListings` | `2` | Nombre de listes complètes qu'un compte peut demander en même temps. De 1 à 100. Pour chacune, le serveur lit tous les dossiers. Le compte peut en plus comparer le contenu d'autant de fichiers à la fois. Au-delà, le serveur répond 429. |
| `Tidhold:Sync:MaximumJournalLines` | `100000` | Nombre maximal de changements gardés par compte. De 100 à 10000000. Les plus anciens disparaissent en premier. Un ordinateur qui les a manqués relit la liste complète. |
| `Tidhold:Sync:MaximumPartBytes` | `33554432` | Taille maximale, en octets, de chaque partie d'un gros fichier envoyé en plusieurs fois. De 65536 à 1073741824. Après une coupure, il n'y a au plus qu'une partie à renvoyer. |
| `Tidhold:Sync:MaximumPendingUploads` | `20` | Nombre de fichiers qu'un compte peut avoir en cours d'envoi. De 1 à 10000. Dès le début d'un envoi, la taille complète du fichier est réservée dans le quota. |
| `Tidhold:Sync:MaximumChoicesPerAccount` | `50` | Nombre d'ordinateurs d'un même compte dont les exclusions sont gardées pour les autres. De 1 à 10000. Au-delà, l'ordinateur silencieux depuis le plus longtemps est oublié. |
| `Tidhold:Sync:MaximumChoicesBytes` | `262144` | Taille maximale, en octets, des exclusions d'un ordinateur pour un dossier. De 1024 à 16777216. Une liste plus longue est refusée et n'est pas proposée aux autres ordinateurs. |
| `Tidhold:Sync:MaximumComputersPerAccount` | `20` | Nombre d'ordinateurs d'un même compte dont les dossiers reliés et les réglages sont sauvegardés. De 1 à 1000. Au-delà, l'ordinateur silencieux depuis le plus longtemps est oublié. |
| `Tidhold:Sync:MaximumComputerBytes` | `1048576` | Taille maximale, en octets, des dossiers reliés et des réglages d'un ordinateur. De 1024 à 16777216. Au-delà, ils ne sont pas sauvegardés. |
| `Tidhold:Sync:ChoicesRetentionDays` | `365` | Nombre de jours pendant lesquels les exclusions, les dossiers reliés et les réglages d'un ordinateur sont gardés après son dernier signe de vie. De 1 à 3650. |
| `Tidhold:Sync:MaximumStreamsPerAccount` | `20` | Nombre d'ordinateurs d'un même compte qui peuvent attendre les changements en même temps. De 1 à 1000. Au-delà, le serveur répond 429. |
| `Tidhold:Sync:PendingUploadLifetime` | `3.00:00:00` | Temps après lequel un envoi inachevé est supprimé, à partir de la dernière partie reçue. Minimum : une heure. |
| `Tidhold:Sync:StreamLifetime` | `01:00:00` | Temps après lequel le serveur ferme un flux de changements. Le client en rouvre un aussitôt. Ne peut pas être inférieur à `KeepAliveInterval`. |

## Agendas et contacts

Chaque compte a ses agendas, avec événements et tâches, et ses carnets d'adresses. Les téléphones, les tablettes et les
ordinateurs y accèdent en CalDAV et CardDAV (ADR 0045).

**Pour les utilisateurs**

- À la première utilisation, le serveur crée un agenda et un carnet d'adresses, nommés dans la langue du compte. Dans
  **Agendas et contacts**, chacun peut en créer d'autres, les renommer et les supprimer. Il peut aussi les partager avec
  des comptes ou des groupes, en lecture seule ou en lecture et écriture.
- Une application se connecte avec un mot de passe d'application créé pour les agendas et contacts. Les autres mots de
  passe ne les ouvrent pas, et celui-là n'ouvre aucun fichier. WebDAV doit être activé.
- L'adresse à donner à l'application est `https://<votre domaine>/dav-principal/`. L'application la trouve aussi à
  partir de l'adresse du serveur, grâce à `/.well-known/caldav` et `/.well-known/carddav`.

**Stockage et limites**

- Les événements, les tâches et les fiches sont gardés dans la base de données, tels que les applications les ont
  envoyés. Ils comptent dans le quota du propriétaire de l'agenda ou du carnet d'adresses, même si quelqu'un d'autre les
  a écrits. Si le quota est dépassé, l'écriture est refusée avec 507.
- Les valeurs par défaut sont larges. Un agenda peut contenir 10 000 événements de 256 Kio au plus, ce qui dépasse de
  loin des années d'utilisation, et une fiche avec photo est bien plus petite que cela. Un compte ne peut pas pour
  autant remplir le disque avec ses agendas.

**Échanges avec les applications**

- Un événement répété est renvoyé pour toute période postérieure à son début. C'est l'application qui calcule quelles
  occurrences tombent dans la période.
- Une requête dont le corps imbrique plus de 32 éléments est refusée avec 400, avant d'être lue.
- Une synchronisation renvoie au plus `MaximumSyncResults` changements. S'il en reste, la réponse contient un 507 pour
  l'agenda ou le carnet d'adresses, et un jeton avec lequel l'application demande la suite.

Si vous désactivez ce module, ses routes n'existent plus et l'interface masque les agendas et les contacts.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Calendars:Enabled` | `true` | Active les agendas et les contacts. `Tidhold:Dav:Enabled` doit l'être aussi. Une modification s'applique après un redémarrage. |
| `Tidhold:Calendars:MaximumCollectionsPerAccount` | `50` | Nombre d'agendas et de carnets d'adresses qu'un compte peut avoir, y compris les deux créés à la première utilisation. Minimum : 2. |
| `Tidhold:Calendars:MaximumObjectsPerCollection` | `10000` | Nombre d'événements, de tâches ou de fiches qu'un agenda ou un carnet d'adresses peut contenir. Un élément de plus est refusé avec 507. Tidhold garde aussi la trace des suppressions sur ce même nombre de changements, pour les appareils qui synchronisent. Minimum : 1. |
| `Tidhold:Calendars:MaximumObjectBytes` | `262144` | Taille maximale, en octets, d'un événement, d'une tâche ou d'une fiche. Un élément plus gros est refusé avec 413. Minimum : 1024. Réglage sensible. |
| `Tidhold:Calendars:MaximumRequestBytes` | `1048576` | Taille maximale, en octets, d'une requête XML (PROPFIND, PROPPATCH, REPORT) envoyée par une application. Une requête plus grosse est refusée avec 413. Minimum : 1024. Réglage sensible. |
| `Tidhold:Calendars:MaximumMultigetHrefs` | `1000` | Nombre maximal d'événements ou de fiches qu'une application peut demander dans un seul rapport multiget. Si elle en demande plus, le rapport est refusé avec 403. Minimum : 1. Réglage sensible. |
| `Tidhold:Calendars:MaximumSyncResults` | `500` | Nombre maximal de changements dans une réponse de synchronisation. L'application peut en demander moins, et réclame la suite avec le jeton de la réponse. Minimum : 1. Réglage sensible. |
| `Tidhold:Calendars:ObjectsPerRead` | `50` | Nombre d'événements, de tâches ou de fiches que Tidhold lit à la fois dans la base quand il prépare une réponse. Il n'en garde jamais plus en mémoire pour un rapport. De 1 à 500. |
| `Tidhold:Calendars:ChangeRetentionDays` | `90` | Nombre de jours pendant lesquels le serveur se souvient d'un événement ou d'une fiche supprimé, pour le signaler aux applications qui synchronisent. Une application qui revient plus tard doit relire tout l'agenda. 0 ou plus. |
| `Tidhold:Calendars:NameMaximumLength` | `100` | Longueur maximale du nom d'un agenda ou d'un carnet d'adresses, en caractères. De 1 à 200. |
| `Tidhold:Calendars:MaximumImportBytes` | `10485760` | Taille maximale, en octets, d'un fichier `.ics` ou `.vcf` importé depuis l'écran **Agendas et contacts**. Le serveur garde le fichier en mémoire pendant qu'il le découpe. Un fichier plus gros est refusé avec 413. Minimum : 1024. Réglage sensible. |
| `Tidhold:Calendars:MaximumImportObjects` | `10000` | Nombre maximal d'événements, de tâches ou de fiches dans un fichier importé. S'il y en a plus, le fichier est refusé avec 413 et rien n'est enregistré. Minimum : 1. Réglage sensible. |
| `Tidhold:Calendars:MaximumImportTextBytes` | `33554432` | Place maximale, en octets, que peuvent prendre ensemble les événements d'un fichier importé. Chaque événement est enregistré avec sa propre copie des fuseaux horaires qu'il utilise : les événements occupent donc plus de place que le fichier, et ils restent en mémoire jusqu'à leur enregistrement. Au-delà, le fichier est refusé avec 413 et rien n'est enregistré. Minimum : 1024. Réglage sensible. |

## Activité

Chaque compte dispose d'un fil d'activité (ADR 0034). Il signale :

- les fichiers et les dossiers partagés avec le compte ;
- les fichiers ajoutés ou modifiés par quelqu'un d'autre dans ce qu'il partage ;
- les fichiers reçus par ses liens de dépôt ;
- ses liens sur le point d'expirer.

Un utilisateur peut aussi recevoir un résumé des nouvelles entrées, par e-mail ou par ntfy. Il lui suffit d'indiquer une
adresse e-mail ou un sujet ntfy sur la page de son compte. Pour l'e-mail, il doit d'abord saisir le code envoyé à cette
adresse. Les résumés partent ensuite par le serveur de messagerie défini dans `Notifications:Email`. Pour ntfy, le
serveur n'envoie les résumés qu'à une seule adresse, celle de `NtfyServer`.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Activity:GroupingWindow` | `01:00:00` | Temps pendant lequel Tidhold regroupe les fichiers ajoutés par la même personne dans le même dossier, ou reçus par le même lien. Au lieu de créer une entrée par fichier, il augmente le compteur d'une seule entrée non lue. Avec `00:00:00`, chaque ajout crée une entrée. Ne peut pas être négatif. |
| `Tidhold:Activity:ExpiryNotice` | `1.00:00:00` | Combien de temps avant l'expiration d'un lien Tidhold prévient son propriétaire. Il ne le prévient qu'une fois par lien. Ne peut pas être négatif. |
| `Tidhold:Activity:RetentionDays` | `90` | Nombre de jours pendant lesquels une entrée est gardée. Minimum : 1. |
| `Tidhold:Activity:MaximumListed` | `100` | Nombre maximal d'entrées affichées sur l'écran d'activité, les plus récentes d'abord. Minimum : 1. |
| `Tidhold:Activity:DigestMaximumEntries` | `20` | Nombre maximal d'entrées détaillées dans un résumé. Une dernière ligne indique combien il y en a d'autres. Minimum : 1. |
| `Tidhold:Activity:BatchSize` | `500` | Nombre de liens ou d'entrées traités par une même requête SQL pendant le balayage. Minimum : 1. |
| `Tidhold:Activity:ScanInterval` | `01:00:00` | Temps entre deux balayages. Un balayage cherche les liens sur le point d'expirer et supprime les entrées trop anciennes. Doit dépasser zéro. Une modification s'applique après un redémarrage. |
| `Tidhold:Activity:DeliveryInterval` | `00:05:00` | Temps entre deux envois des résumés. Doit dépasser zéro. Une modification s'applique après un redémarrage. |
| `Tidhold:Activity:NtfyServer` | vide | Adresse du serveur ntfy qui reçoit les résumés des utilisateurs, par exemple `https://ntfy.sh`. Chaque utilisateur indique seulement son sujet, en lettres, chiffres, `-` et `_`, que Tidhold ajoute à cette adresse. Laissez vide pour ne pas proposer ntfy aux utilisateurs. Adresse http ou https, sans paramètres de requête. Ne se modifie pas dans l'administration. |
| `Tidhold:Activity:NtfyTopicMinimumLength` | `20` | Longueur minimale du sujet ntfy d'un utilisateur, en caractères. De 1 à 64. Sur un serveur ntfy public, il suffit de connaître un sujet pour le lire. Un sujet long est difficile à deviner et garde donc les résumés privés. |
| `Tidhold:Activity:EmailConfirmationLifetime` | `1.00:00:00` | Durée de validité du code de confirmation envoyé à une nouvelle adresse. Doit dépasser zéro. |
| `Tidhold:Activity:EmailConfirmationMaximumAttempts` | `5` | Nombre d'erreurs de saisie après lequel un code de confirmation n'est plus accepté. Minimum : 1. |
| `Tidhold:Activity:ConfirmationEmailsPerDay` | `3` | Nombre d'e-mails de confirmation qu'un compte peut se faire envoyer par jour (UTC). Ensuite, il ne peut plus enregistrer de nouvelle adresse avant le lendemain. Minimum : 1. |
| `Tidhold:Activity:DigestsPerDay` | `24` | Nombre maximal de résumés envoyés à un compte par jour (UTC), pour chaque canal. Ensuite, les entrées attendent le lendemain. Minimum : 1. |
| `Tidhold:Activity:MaximumDeliveryAttempts` | `10` | Nombre d'échecs d'envoi à la suite après lequel un canal abandonne les entrées qu'il n'a pas pu livrer. Le journal le signale une fois. Minimum : 1. |
| `Tidhold:Activity:UsersPerRound` | `200` | Nombre de comptes traités à chaque envoi des résumés, en commençant par ceux qui attendent depuis le plus longtemps. Minimum : 1. |
| `Tidhold:Activity:DeliveryParallelism` | `4` | Nombre de comptes dont les résumés partent en même temps. Si l'envoi est lent pour un compte, les autres n'attendent pas. Minimum : 1. |
| `Tidhold:Activity:RecordTimeout` | `00:00:05` | Temps accordé à Tidhold pour enregistrer une entrée, une fois terminé l'envoi ou le dépôt qu'elle signale. S'il le dépasse, il abandonne l'entrée et l'inscrit au journal. Le fichier envoyé, lui, est toujours gardé. Doit dépasser zéro. |

## Notifications sur les appareils

Tidhold peut prévenir un utilisateur sur son téléphone ou dans son navigateur (ADR 0055). Il signale un nouveau message,
un dossier partagé avec lui, des fichiers ajoutés à un dossier partagé et des fichiers reçus par un lien de dépôt.
Chacun active les notifications appareil par appareil, depuis l'écran de son compte, et choisit celles qu'il veut
recevoir.

Ces notifications restent désactivées tant que `Subject` est vide. Une fois activées, elles passent par le service de
notification du navigateur, que le serveur doit pouvoir joindre sur Internet : voir
[Notifications et alertes](operations/notifications.fr.md). Ce service ne peut pas les lire, car le serveur les chiffre
pour l'appareil et les signe avec sa propre clé.

| Réglage | Défaut | Description |
| --- | --- | --- |
| `Tidhold:Push:Subject` | vide | Contact donné aux services de notification, au cas où ils auraient quelque chose à signaler sur ce serveur : `mailto:` suivi d'une adresse, ou une adresse `https`. Laissez vide pour désactiver les notifications sur les appareils. Ne se modifie pas dans l'administration. |
| `Tidhold:Push:AllowedServiceHosts` | `fcm.googleapis.com`, `*.push.services.mozilla.com`, `web.push.apple.com`, `*.notify.windows.com` | Services de notification auxquels le serveur peut écrire : Google (Chrome, Edge sur Android), Mozilla (Firefox), Apple (Safari) et Microsoft (Edge sur Windows). `*.example.com` désigne tous les hôtes situés sous `example.com`. Tidhold refuse un appareil dont l'adresse de notification est ailleurs. Un utilisateur ne peut donc pas se servir du serveur pour contacter un autre site. Ne se modifie pas dans l'administration. |
| `Tidhold:Push:Proxy` | vide | Adresse du proxy HTTP par lequel passent les notifications, par exemple `http://192.168.1.2:3128`, si le serveur n'a pas le droit de joindre Internet lui-même. Adresse http, sans chemin. Laissez vide pour une connexion directe. Une modification s'applique après un redémarrage. Ne se modifie pas dans l'administration. |
| `Tidhold:Push:MaximumEndpointLength` | `2048` | Longueur maximale, en caractères, de l'adresse de notification que donne un navigateur. De 64 à 4096. |
| `Tidhold:Push:MaximumDevicesPerUser` | `10` | Nombre d'appareils sur lesquels un compte reçoit des notifications. Si l'utilisateur en active un de plus, Tidhold oublie le plus ancien. Minimum : 1. |
| `Tidhold:Push:DeviceNameMaximumLength` | `100` | Longueur maximale du nom d'un appareil, en caractères. De 1 à 256. |
| `Tidhold:Push:MaximumFailures` | `5` | Nombre d'échecs d'envoi à la suite après lequel Tidhold oublie un appareil. Si le service de notification ne connaît plus l'appareil, Tidhold l'oublie tout de suite. Minimum : 1. |
| `Tidhold:Push:TimeToLive` | `1.00:00:00` | Temps pendant lequel un service de notification garde une notification pour un appareil éteint. Ensuite, il l'abandonne. Ne peut pas être négatif. |
| `Tidhold:Push:SendTimeout` | `00:00:10` | Temps accordé à un service de notification pour répondre. Doit dépasser zéro. |
| `Tidhold:Push:SignatureLifetime` | `12:00:00` | Durée de validité de la signature que le serveur présente au service de notification. Doit dépasser zéro, sans aller au-delà d'un jour, le maximum fixé par la RFC 8292. |
| `Tidhold:Push:MessagePreviewLength` | `120` | Nombre de caractères du message affichés dans la notification. De 0 à 1000, car les services de notification limitent la taille des envois. Avec 0, seul l'auteur apparaît, ce qui évite d'afficher les messages sur un écran verrouillé. |
| `Tidhold:Push:TestInterval` | `00:01:00` | Temps minimal entre deux notifications de test pour un même compte. Chaque test part vers tous ses appareils, et les services de notification freinent un serveur qui envoie trop. Avec `00:00:00`, les tests ne sont pas limités. Ne peut pas être négatif. |
| `Tidhold:Push:QueueSize` | `1000` | Nombre de notifications qui peuvent attendre d'être envoyées. Au-delà, les nouvelles sont abandonnées et inscrites au journal, mais le message ou le partage qu'elles signalent reste en place. Une modification s'applique après un redémarrage. Minimum : 1. |
| `Tidhold:Push:Parallelism` | `4` | Nombre de notifications envoyées en même temps. Une modification s'applique après un redémarrage. Minimum : 1. |

## Notifications

Tidhold prévient l'administrateur en cas de problème, par ntfy, par e-mail ou par un webhook. Vous pouvez en configurer
plusieurs. Si vous n'en configurez aucun, les alertes sont seulement inscrites au journal.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Notifications:CheckInterval` | `00:05:00` | Temps entre deux passages, pendant lesquels Tidhold lance les contrôles de santé et compte les erreurs. Doit dépasser zéro. |
| `Tidhold:Notifications:RepeatInterval` | `06:00:00` | Temps à attendre avant de renvoyer la même alerte tant que le problème dure. Si le problème disparaît puis revient, l'alerte repart tout de suite. |
| `Tidhold:Notifications:ErrorThreshold` | `20` | Nombre d'erreurs inscrites au journal pendant `ErrorWindow` qui déclenche une alerte. 0 désactive cette alerte. |
| `Tidhold:Notifications:ErrorWindow` | `00:10:00` | Période sur laquelle les erreurs sont comptées. Doit dépasser zéro. |
| `Tidhold:Notifications:Language` | `en` | Langue des alertes, par exemple `en` ou `fr`. S'il n'existe pas de traduction dans cette langue, les alertes sont en anglais (ADR 0031). |
| `Tidhold:Notifications:SendTimeout` | `00:00:15` | Temps accordé à un canal pour envoyer une alerte. Doit dépasser zéro. |
| `Tidhold:Notifications:BackupMaximumAge` | `2.00:00:00` | Temps sans sauvegarde vérifiée après lequel Tidhold vous alerte. Le contrôle de santé `backup` passe alors à Degraded. 0 désactive cette alerte. Une sauvegarde qui échoue, ou dont la vérification échoue, est toujours signalée tout de suite (ADR 0050). |
| `Tidhold:Notifications:Ntfy:Url` | vide | Adresse du sujet ntfy, par exemple `https://ntfy.sh/mon-sujet`. Laissez vide pour ne pas utiliser ntfy. L'adresse doit être en https si `AccessToken` est renseigné. |
| `Tidhold:Notifications:Ntfy:AccessToken` | vide | Jeton d'accès, si le sujet est protégé. Le diagnostic ne l'affiche jamais. |
| `Tidhold:Notifications:Email:Host` | vide | Nom du serveur de messagerie. Laissez vide pour ne pas utiliser l'e-mail. |
| `Tidhold:Notifications:Email:Port` | `587` | Port du serveur de messagerie : 587 pour STARTTLS, 465 pour TLS dès la connexion. |
| `Tidhold:Notifications:Email:Security` | `StartTls` | Sécurité de la connexion : `StartTls`, `SslOnConnect` ou `None`. Avec un mot de passe, seuls les deux premiers sont acceptés. |
| `Tidhold:Notifications:Email:UserName` | vide | Compte sur le serveur de messagerie. Laissez vide si ce serveur ne demande pas d'authentification. |
| `Tidhold:Notifications:Email:Password` | vide | Mot de passe de ce compte. Le diagnostic ne l'affiche jamais. |
| `Tidhold:Notifications:Email:From` | vide | Adresse d'expédition des alertes et des résumés d'activité envoyés aux utilisateurs. Obligatoire si `Host` est renseigné. |
| `Tidhold:Notifications:Email:To` | `[]` | Adresses qui reçoivent les alertes. Il en faut au moins une si `Host` est renseigné. |
| `Tidhold:Notifications:Webhook:Url` | vide | Adresse à laquelle Tidhold envoie les alertes en JSON, par exemple un webhook de Home Assistant. Laissez vide pour ne pas utiliser de webhook. Indiquez une adresse http ou https complète, sans nom d'utilisateur, mot de passe ni fragment. |
| `Tidhold:Notifications:Webhook:SigningSecret` | vide | Clé avec laquelle Tidhold signe chaque alerte, en HMAC-SHA256. La signature est envoyée dans l'en-tête `X-Tidhold-Signature`. Laissez vide pour ne pas signer. |
| `Tidhold:Notifications:Webhook:ServerName` | vide | Nom de ce serveur dans le champ `server` de chaque alerte, utile si un même récepteur suit plusieurs serveurs. Si vous laissez vide, Tidhold utilise le nom de la machine. |
| `Tidhold:Notifications:Webhook:Attempts` | `3` | Nombre d'essais pour une alerte, en comptant le premier. De 1 à 10. Tidhold ne réessaie que si le récepteur ne répond pas, ou s'il répond 408, 429 ou 5xx. |
| `Tidhold:Notifications:Webhook:RetryDelay` | `00:00:01` | Temps d'attente entre deux essais. Ne peut pas être négatif. |
| `Tidhold:Notifications:Webhook:AttemptTimeout` | `00:00:04` | Temps accordé à chaque essai. Doit dépasser zéro. L'ensemble des essais d'une alerte ne peut pas dépasser `SendTimeout`. |

## Réglages changés dans l'administration

La plupart des réglages se modifient aussi dans **Administration > Réglages**. La valeur choisie à cet endroit est
enregistrée dans la base de données. Elle l'emporte sur les fichiers de réglages et les variables d'environnement.

Les réglages n'ont pas tous la même importance pour la sécurité. Tidhold les répartit donc en trois niveaux (ADR 0037).

- **Fichier de réglages uniquement.** L'écran affiche le réglage en lecture seule et explique pourquoi. Quelqu'un qui
  volerait une session d'administrateur ne peut donc pas s'en servir pour prendre le contrôle du serveur. Ce niveau
  concerne :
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
- **Sensible.** Mal choisie, la valeur peut affaiblir une protection ou effacer des données. L'écran signale ces
  réglages par un cadenas. Ce niveau concerne :
  - la connexion : longueur des mots de passe, durée des sessions, protection de la connexion, blocage des mots de passe
    de liens publics ;
  - les limites : nombre et taille des requêtes, tailles maximales et délais des miniatures et des aperçus, limites de
    la liste de blocage et du journal de sécurité, bannissements automatiques, taille des listes de réseaux autorisés ;
  - la recherche de personnes et les personnes proposées dans la discussion (`Chat:Directory`) ;
  - les seuils d'alerte ;
  - la durée de conservation de la corbeille, des versions, des messages et de l'activité : `Trash:RetentionDays`,
    `Versions:RetentionDays`, `Versions:MaximumPerFile`, `Versions:Enabled`, `Chat:RetentionDays`,
    `Activity:RetentionDays`. Si vous réduisez ces valeurs, le nettoyage suivant efface des données chez tous les
    utilisateurs.
- **Ordinaire.** Tous les autres réglages. Ils se modifient sans confirmation.

Pour changer un réglage sensible, ou lui rendre sa valeur d'origine, vous devez ressaisir votre mot de passe et le code
de votre application d'authentification. Si vous n'utilisez pas d'application d'authentification, c'est une clé d'accès
qui remplace le code. Cette confirmation vaut pour la session en cours, pendant `ReauthenticationLifetime`. Une erreur
compte comme un échec de connexion, pour la protection de la connexion comme pour fail2ban. Tous les autres
administrateurs voient le changement dans leur fil d'activité.

La même confirmation est demandée avant de nommer un administrateur, de réinitialiser les seconds facteurs de quelqu'un ou
de créer un lien pour un nouveau mot de passe.

Quel que soit le niveau du réglage, chaque changement et chaque retour à la valeur d'origine est inscrit au journal de
sécurité, sous l'événement `setting-changed`. On y trouve l'administrateur, le réglage, l'ancienne valeur et la
nouvelle, mais jamais un mot de passe ni un jeton.

Certains réglages s'appliquent tout de suite : les limites de requêtes, les quotas, la corbeille, la synchronisation,
les liens publics, les notifications, l'activité et les bannissements automatiques. Les autres attendent un redémarrage,
de même que `Trash:PurgeInterval`, `Notifications:CheckInterval`, `Activity:ScanInterval` et
`Activity:DeliveryInterval`.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Settings:IgnoreStored` | `false` | Avec `true`, le serveur ignore toutes les valeurs modifiées dans l'administration. C'est utile s'il ne démarre plus après une modification. Les valeurs restent dans la base, et s'appliquent de nouveau quand vous remettez `false`. |
| `Tidhold:Settings:RestartExitCode` | `75` | Code de sortie du serveur quand vous cliquez sur **Redémarrer le serveur** dans l'administration. De 1 à 255. Il doit être différent de 0, car c'est à cela que systemd reconnaît qu'il faut relancer le service (`Restart=on-failure`). Si vous redémarrez trop de fois de suite, systemd peut refuser de relancer le service (`StartLimitBurst`). Lancez alors `systemctl restart tidhold`. |
| `Tidhold:Settings:ReauthenticationLifetime` | `00:05:00` | Temps pendant lequel, après avoir ressaisi votre mot de passe et votre second facteur, vous pouvez changer des réglages sensibles dans la même session. Il vaut aussi pour tout utilisateur qui change ses seconds facteurs. Doit dépasser zéro. |

## Kestrel

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Kestrel:EndpointDefaults:SslProtocols` | `["Tls12", "Tls13"]` | Versions de TLS que Kestrel accepte quand il sert lui-même le HTTPS. TLS 1.0 et 1.1 ne sont plus sûrs. Si vous videz ce réglage, c'est le système qui choisit, et certains les proposent encore. Derrière Nginx Proxy Manager, ce réglage ne joue pas : Kestrel écoute en HTTP simple sur l'adresse de bouclage, et ce sont les réglages TLS du proxy qui comptent. |

## Interface

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Interface:AssetCacheDuration` | `365.00:00:00` | Temps pendant lequel un navigateur garde un fichier du dossier `assets` de l'interface sans le redemander. Même avec une longue durée, personne ne reste sur une ancienne interface, car le nom de ces fichiers change à chaque version. La page elle-même, `robots.txt` et l'icône sont envoyés avec `Cache-Control: no-cache`, pour que les navigateurs voient tout de suite une mise à jour. |

L'interface sert aussi un fichier `robots.txt` qui demande aux moteurs de recherche de ne rien référencer.

## En-têtes de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:MediaTypes` | voir `appsettings.json` | Extensions des fichiers que le navigateur affiche ou lit directement (galerie, visionneuse, liens publics), avec le type de contenu envoyé. Une valeur remplace celle par défaut, et une valeur vide retire l'extension. Seuls les types image, vidéo et audio sont acceptés, mais jamais SVG. Avec un autre type, le serveur refuse de démarrer. |
| `Tidhold:SecurityHeaders` | voir `appsettings.json` | En-têtes ajoutés à chaque réponse, avec une entrée par en-tête. Une valeur remplace celle par défaut, et une valeur vide retire l'en-tête. Pour ajouter un en-tête, ajoutez son nom. |

Par défaut, ces en-têtes protègent Tidhold de trois façons :

- La `Content-Security-Policy` n'autorise rien qui vienne d'une autre origine. Si vous l'assouplissez, un script injecté
  dans une page pourra contacter d'autres sites.
- Les autres sites ne peuvent pas charger les fichiers de Tidhold (`Cross-Origin-Resource-Policy`).
- Les fonctions du navigateur dont Tidhold ne se sert pas, comme la caméra ou la localisation, sont désactivées
  (`Permissions-Policy`). Les clés d'accès restent autorisées.

Les réponses sous `/api` contiennent des données privées. Elles portent donc toujours `Cache-Control: no-store`, quel
que soit ce réglage.

## HSTS

L'en-tête HSTS demande au navigateur de ne plus utiliser que le HTTPS pour le domaine. Tidhold l'ajoute à ses réponses
HTTPS, sauf dans l'environnement `Development`.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Hsts:MaxAge` | `365.00:00:00` | Temps pendant lequel les navigateurs refusent le HTTP simple pour le domaine. |
| `Tidhold:Hsts:IncludeSubDomains` | `false` | Étend la règle à tous les sous-domaines. Ne l'activez que si tous fonctionnent en HTTPS. |
| `Tidhold:Hsts:Preload` | `false` | Autorise l'inscription du domaine dans la liste de préchargement des navigateurs. Réfléchissez avant de l'activer, car cette inscription est difficile à annuler. |

## Outil de gestion des versions

`tidholdctl` installe et vérifie les versions, et revient à la précédente en cas de besoin (ADR 0012). Il a ses propres
réglages. Il les lit dans l'ordre suivant, et la dernière valeur trouvée l'emporte :

1. `tidholdctl.json`, à côté de l'outil ;
2. le fichier indiqué par la variable d'environnement `TIDHOLDCTL_SETTINGS`, soit `/etc/tidhold/tidholdctl.json` avec
   les scripts fournis ;
3. les variables d'environnement.

Si une valeur manque ou n'est pas valide, l'outil s'arrête avec le code de sortie 2 et nomme le réglage.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Releases:InstallDirectory` | `/opt/tidhold` | Dossier d'installation de Tidhold, avec `releases/`, `current-release`, `previous-release` et `bin/`. Le script `bin/tidholdctl` le remplit lui-même, d'après l'endroit où il est installé. |
| `Tidhold:Releases:ServerAddress` | `http://127.0.0.1:5000` | Adresse à laquelle l'outil contacte le serveur pour ses contrôles de santé et de fonctionnement. Elle ne sert que si `ServerSettingsFile` ne contient pas de `Urls`. |
| `Tidhold:Releases:ServerSettingsFile` | `/etc/tidhold/tidhold.json` | Fichier de réglages du serveur. L'outil y lit la première adresse de `Urls` et contrôle le serveur à cette adresse. Si le serveur écoute sur toutes les interfaces (`0.0.0.0`, `*`, `+`, `[::]`), l'outil passe par l'adresse de bouclage. Si `Urls` n'est pas une adresse http ou https, il s'arrête. |
| `Tidhold:Releases:RestartCommand` | `["/usr/bin/systemctl", "restart", "tidhold"]` | Commande qui redémarre le service après un changement de version : le chemin complet du programme, puis ses arguments. Elle est lancée sans shell. |
| `Tidhold:Releases:StopCommand` | `["/usr/bin/systemctl", "stop", "tidhold"]` | Commande qui arrête le service avant de restaurer la base : le chemin complet du programme, puis ses arguments. |
| `Tidhold:Releases:StartCommand` | `["/usr/bin/systemctl", "start", "tidhold"]` | Commande qui démarre le service une fois la base restaurée : le chemin complet du programme, puis ses arguments. |
| `Tidhold:Releases:CommandTimeout` | `00:01:00` | Temps accordé à une commande du service. Si elle le dépasse, l'outil l'arrête et l'opération échoue. |
| `Tidhold:Releases:ReadyTimeout` | `00:01:00` | Temps laissé au serveur, après un redémarrage, pour que `/health/ready` réponde 200. Il comprend la migration de la base : prévoyez-en assez. |
| `Tidhold:Releases:ReadyPollInterval` | `00:00:01` | Temps d'attente entre deux appels à `/health/ready`. |
| `Tidhold:Releases:RequestTimeout` | `00:00:10` | Temps laissé au serveur pour répondre à chaque requête HTTP des contrôles. |
| `Tidhold:Releases:ReleasesToKeep` | `3` | Nombre d'anciennes versions que garde `prune`, en plus de la version en cours et de la précédente. |
| `Tidhold:Releases:MaximumArchiveSize` | `1073741824` (1 Gio) | Taille maximale, en octets, d'une archive que `update` accepte de copier. Une version pèse environ 100 Mo. Avec cette limite, un fichier énorme placé dans le dossier de téléchargement ne peut pas remplir le disque. |
| `Tidhold:Releases:DatabaseFile` | `/var/lib/tidhold/tidhold.db` | Base que `rollback --restore-database` remplace. Indiquez le même dossier de données et le même nom de fichier que dans les réglages du serveur. |
| `Tidhold:Releases:BackupDirectory` | `/var/lib/tidhold/backups` | Dossier où le serveur sauvegarde la base avant une migration. C'est là que `rollback --restore-database` prend la sauvegarde. |
| `Tidhold:Releases:SigningKeyFile` | `/etc/tidhold/release-signing.pub` | Clé publique qui vérifie la signature de `SHA256SUMS.txt`. `update` refuse une version signée avec une autre clé. Le script d'installation écrit cette clé à partir de la première archive et ne la remplace jamais. |
| `Tidhold:Releases:AllowedNetworksClearFile` | `/var/lib/tidhold/clear-allowed-networks` | Fichier que `allowed-networks clear` écrit avant de redémarrer le serveur. Il doit se trouver dans le dossier de données du serveur et correspondre à `Tidhold:AllowedNetworks:ClearRequestFile`. |
| `Tidhold:Releases:LockdownRequestFile` | `/var/lib/tidhold/lockdown` | Fichier que `lockdown` écrit avant de redémarrer le serveur. Il doit se trouver dans le dossier de données du serveur et correspondre à `Tidhold:Emergency:LockdownRequestFile`. |
| `Tidhold:Releases:AdministratorRecoveryRequestFile` | `/var/lib/tidhold/recover-administrator` | Fichier que `recover-admin` écrit avant de redémarrer le serveur. Il doit se trouver dans le dossier de données du serveur et correspondre à `Tidhold:Emergency:AdministratorRecoveryRequestFile`. |
| `Tidhold:Releases:RecoveryLinkLifetime` | `00:30:00` | Durée de validité du lien de `recover-admin`, à partir du lancement de la commande. Doit dépasser zéro, sans aller au-delà d'un jour, la valeur par défaut de `Tidhold:Emergency:MaximumRecoveryLinkLifetime`. |
| `Tidhold:Releases:PublicAddress` | vide | Adresse à laquelle vos utilisateurs ouvrent Tidhold, par exemple `https://cloud.example.org`. `recover-admin` s'en sert pour afficher un lien complet. Si vous laissez vide, il affiche le lien sans l'adresse, et vous l'ajoutez vous-même. |

## Sauvegardes

`tidholdctl backup` sauvegarde la base de données, les fichiers de tous les emplacements de stockage, les clés de
session et les réglages. Il vérifie la copie, puis supprime les plus anciennes (ADR 0050). Le guide
[Sauvegardes](operations/backups.fr.md) explique comment le mettre en place.

Ces réglages s'écrivent dans les mêmes fichiers que ceux de l'outil de gestion des versions. Ils ne sont vérifiés que
par les commandes `backup`, `backup --list`, `backup --enable`, `backup --disable` et `restore`.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Backups:Destination` | vide | Dossier où ranger les copies, de préférence sur un autre disque, par exemple `/mnt/backup/tidhold`. Laissez vide pour désactiver les sauvegardes. Le dossier doit appartenir au compte `tidhold`. Il ne doit chevaucher ni le dossier de données, ni les clés, ni les réglages, ni un emplacement de stockage. Indiquez un chemin complet, sans espace, guillemet, barre oblique inverse ni signe `%`, car `backup --enable` l'écrit dans un fichier systemd. |
| `Tidhold:Backups:CopiesToKeep` | `7` | Nombre de copies vérifiées à garder. Tidhold supprime les plus anciennes après chaque nouvelle copie, à condition que sa vérification ait réussi. Minimum : 1. |
| `Tidhold:Backups:CheckSampleSize` | `20` | Nombre de fichiers vérifiés après chaque copie. Ils sont tirés au hasard, et leur empreinte SHA-256 est comparée à celle de l'original. Avec 0, seule la base de données est vérifiée. |
| `Tidhold:Backups:Schedule` | `*-*-* 03:30:00` | Moment où la sauvegarde se lance, au format des dates de systemd (`daily`, `Mon..Fri 02:00`). C'est `backup --enable` qui transmet cette valeur au minuteur : relancez cette commande après chaque modification. |
| `Tidhold:Backups:KeysDirectory` | `/var/lib/tidhold/keys` | Dossier des clés de session (Data Protection). Il doit correspondre à `Tidhold:DataProtection:KeysDirectory`. Si ces clés manquaient à la sauvegarde, les sessions et les seconds facteurs seraient illisibles après une restauration. |
| `Tidhold:Backups:SettingsPaths` | `["/etc/tidhold", "/etc/systemd/system/tidhold.service.d"]` | Fichiers et dossiers de réglages à copier sous `settings/` dans chaque sauvegarde. Ils vous serviront à remonter un nouveau serveur, car une restauration n'y touche pas. Un chemin qui n'existe pas est ignoré. |
| `Tidhold:Backups:ServiceAccountCommand` | `["/usr/sbin/runuser", "-u", "tidhold", "--"]` | Commande avec laquelle `backup` et `restore`, lancés par root, continuent leur travail sous le compte `tidhold`. Les copies et les fichiers restaurés appartiennent ainsi à ce compte. De plus, un lien placé dans les données ne peut jamais faire écrire root ailleurs. |
| `Tidhold:Backups:SystemdDirectory` | `/etc/systemd/system` | Dossier où `backup --enable` écrit ses compléments à `tidhold-backup.timer` (l'horaire) et à `tidhold-backup.service` (la destination). |
| `Tidhold:Backups:SystemctlPath` | `/usr/bin/systemctl` | Chemin complet de `systemctl`, que lancent `backup --enable` et `backup --disable`. |

## Import depuis Nextcloud

`tidholdctl import-nextcloud` transfère un compte Nextcloud, auquel il se connecte avec un mot de passe d'application de
ce compte. Il demande au serveur de créer le compte Tidhold et d'importer ses agendas et ses carnets d'adresses.
Ensuite, il copie les fichiers sous le compte du service.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Migration:NextcloudImportRequestFile` | `/var/lib/tidhold/import-nextcloud` | Fichier que `import-nextcloud` écrit avant de redémarrer le serveur. Il doit se trouver dans le dossier de données du serveur et correspondre à `Tidhold:Migration:NextcloudImportRequestFile`. L'outil lit le compte rendu du serveur juste à côté, avec l'extension `.result`. |
| `Tidhold:Migration:MaximumRequestBytes` | `67108864` (64 Mio) | Taille maximale de la demande, en octets, agendas et carnets d'adresses compris. Mettez la même valeur que sur le serveur. Si un agenda ou un carnet d'adresses la fait dépasser, l'outil le laisse de côté et affiche son nom. |
| `Tidhold:Migration:InvitationLinkLifetime` | `7.00:00:00` | Durée de validité du lien d'invitation d'un nouveau compte. Doit dépasser zéro. Le serveur refuse un lien valable plus longtemps que son propre `Tidhold:Accounts:InvitationLifetime`. |
| `Tidhold:Migration:RequestTimeout` | `00:02:00` | Temps laissé à Nextcloud pour commencer à répondre à un appel. Ensuite, un téléchargement continue tant que des données arrivent. |
| `Tidhold:Migration:MaximumListingBytes` | `16777216` (16 Mio) | Taille maximale, en octets, d'une liste envoyée par Nextcloud : le compte, ses agendas et carnets d'adresses, ou le contenu d'un dossier. Si une réponse la dépasse, l'import s'arrête. Doit dépasser zéro. |
| `Tidhold:Migration:MaximumFolderDepth` | `64` | Nombre maximal de niveaux de dossiers copiés sous le dossier personnel. L'outil signale les dossiers plus profonds, qu'il ne copie pas. Doit dépasser zéro. |
