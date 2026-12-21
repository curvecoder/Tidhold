# Sauvegarder les photos d'un téléphone dans Tidhold

Tidhold n'a pas d'application de téléphone à lui. Une application WebDAV sur le téléphone envoie les nouvelles photos et
vidéos dans un dossier de votre espace, d'elle-même, en arrière-plan. L'application web de Tidhold, que l'on peut
installer sur l'écran d'accueil du téléphone, sert à parcourir les fichiers et à envoyer des photos à la main.

## Avant de commencer

- WebDAV doit être activé par l'administrateur. Quand il l'est, la page de votre compte montre une section **Mots de passe
  d'application**.
- Le téléphone joint Tidhold à la même adresse que votre navigateur, en Wi-Fi ou en données mobiles, à travers le
  reverse proxy placé devant le serveur.

## Créer un mot de passe d'application

L'application du téléphone se connecte avec un mot de passe d'application, jamais avec le mot de passe de votre compte.
Un mot de passe d'application n'ouvre vos fichiers que par WebDAV, et vous pouvez le révoquer à tout moment, par exemple
quand le téléphone est perdu.

1. Ouvrez la page de votre compte, depuis votre nom en haut de l'écran, puis allez à la section **Mots de passe
   d'application**.
2. Tapez un nom qui désigne l'appareil, par exemple `Photos du téléphone`, et choisissez **Créer un mot de passe
   d'application**.
3. Copiez le mot de passe tout de suite : il n'est affiché que cette fois.

La même section indique l'adresse et le nom d'utilisateur à donner à l'application.

## Réglages à donner à l'application

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav/`, comme indiqué dans la section **Mots de passe d'application** |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, comme indiqué dans la même section |
| Mot de passe | Le mot de passe d'application |
| Dossier distant | Un dossier de votre espace, par exemple `Photos/Téléphone`. Créez-le d'abord dans l'écran Fichiers. |

Un dossier partagé avec vous se joint plutôt à `https://<votre domaine>/dav-shares/`, si vous pouvez y écrire.

## Choisir une application

Ces applications sont faites par des tiers. Le projet Tidhold ne les fait pas et ne les recommande pas, et le nom de
leurs réglages change d'une application et d'une version à l'autre. Cherchez un serveur ou un compte WebDAV, puis un
envoi automatique du dossier de l'appareil photo vers le dossier distant.

- **Android** : FolderSync (un compte WebDAV, puis une paire de dossiers qui envoie le dossier de l'appareil photo vers
  le dossier distant selon un horaire), ou PhotoSync (une cible WebDAV avec transfert automatique).
- **iPhone et iPad** : PhotoSync (une cible WebDAV avec transfert automatique). iOS limite le travail en arrière-plan,
  donc l'application peut n'envoyer les nouvelles photos qu'à son ouverture ou pendant la charge du téléphone.
- **Une copie à la main** : ouvrez Tidhold dans le navigateur du téléphone ou dans l'application installée, allez dans le
  dossier et choisissez **Envoyer des photos**, qui ouvre la galerie ou l'appareil photo. L'app Fichiers d'iOS se
  connecte aux serveurs SMB, pas à WebDAV sans une autre application.

## À quoi s'attendre

- **Grandes vidéos** : un fichier plus grand que `Tidhold:Files:MaximumUploadBytes` (10 Gio par défaut) est refusé, et
  le reverse proxy doit accepter des corps aussi grands (`client_max_body_size`). Voir [la référence de la
  configuration](../configuration.fr.md#fichiers) et [Faire tourner Tidhold derrière Nginx Proxy Manager](../operations/nginx-proxy-manager.fr.md).
- **Plusieurs fichiers à la fois** : Tidhold mène au plus `Tidhold:Files:MaximumConcurrentUploadsPerUser` envois par
  compte en même temps (4 par défaut) et refuse les autres avec `429`. Réglez l'application sur un ou deux transferts à
  la fois.
- **Limite de stockage** : les photos comptent dans votre stockage. Un envoi qui dépasse votre limite est refusé avec
  `507`.
- **Les suppressions ne sont pas reproduites** : une application de sauvegarde envoie les nouvelles photos et ne touche
  pas à Tidhold quand vous en supprimez une sur le téléphone. Une application réglée pour reproduire les suppressions
  (une synchronisation dans les deux sens) supprime aussi dans Tidhold. Ces fichiers vont dans votre corbeille, où ils
  restent pendant la durée de conservation fixée par l'administrateur.
- **Une photo envoyée de nouveau** remplace le fichier et garde le contenu précédent comme version.
- **Les photos d'iPhone en HEIC** sont gardées telles qu'envoyées, mais la plupart des navigateurs ne savent pas les
  afficher. Demandez à l'application ou à iOS d'envoyer du JPEG pour les voir dans Tidhold (Réglages > Appareil photo >
  Formats > Le plus compatible sur iOS).
- **Un mauvais mot de passe d'application** compte comme un échec de connexion pour l'adresse du téléphone. Après
  plusieurs échecs, l'adresse est retenue un moment, comme pour un navigateur.

## Installer Tidhold sur le téléphone

Installé, Tidhold s'ouvre depuis l'écran d'accueil dans sa propre fenêtre, sans la barre d'adresse du navigateur.

- **Android, avec Chrome** : ouvrez votre adresse Tidhold, puis le menu, puis **Installer l'application** (ou **Ajouter
  à l'écran d'accueil**). La page de votre compte montre aussi **Installer l'application** quand le navigateur le propose.
- **iPhone et iPad, avec Safari** : ouvrez votre adresse Tidhold, puis **Partager**, puis **Sur l'écran d'accueil**.

L'application installée ne garde sur le téléphone que l'application elle-même, jamais vos fichiers, dossiers ou photos.
Sans connexion, elle s'ouvre quand même et indique que le serveur est injoignable. La déconnexion efface aussi cette
copie.
