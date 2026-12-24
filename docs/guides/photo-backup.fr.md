# Sauvegarder les photos d'un téléphone dans Tidhold

Tidhold n'a pas d'application mobile à lui. Une application WebDAV installée sur le téléphone envoie d'elle-même, en
arrière-plan, les nouvelles photos et vidéos dans un dossier de votre espace personnel. L'application web de Tidhold,
que vous pouvez installer sur l'écran d'accueil du téléphone, sert à parcourir vos fichiers et à envoyer des photos à
la main.

## Avant de commencer

- L'administrateur doit avoir activé WebDAV. La page de votre compte affiche alors une partie
  **Mots de passe d'application**.
- Le téléphone joint Tidhold à la même adresse que votre navigateur, en Wi-Fi comme en données mobiles, par le reverse
  proxy placé devant le serveur.

## Créer un mot de passe d'application

L'application du téléphone se connecte avec un mot de passe d'application, jamais avec le mot de passe de votre compte.
Un mot de passe d'application n'ouvre vos fichiers que par WebDAV. Vous pouvez le révoquer à tout moment, par exemple si
vous perdez le téléphone.

1. Ouvrez la page de votre compte, avec vos initiales en haut de l'écran puis **Mon compte**, et allez à la partie
   **Mots de passe d'application**.
2. Saisissez un nom qui désigne l'appareil, par exemple `Photos du téléphone`, puis cliquez sur
   **Créer un mot de passe d'application**.
3. Copiez aussitôt le mot de passe : il ne s'affichera plus.

Cette même partie indique l'adresse et le nom d'utilisateur à donner à l'application.

## Paramètres à saisir dans l'application

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav/`, telle que l'affiche la partie **Mots de passe d'application** |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché dans la même partie |
| Mot de passe | Le mot de passe d'application |
| Dossier distant | Un dossier de votre espace personnel, par exemple `Photos/Téléphone`. Créez-le d'abord dans l'écran Fichiers. |

Pour un dossier partagé avec vous, utilisez plutôt l'adresse `https://<votre domaine>/dav-shares/`, si vous avez le
droit d'y écrire.

## Choisir une application

Ces applications sont développées par des tiers. Le projet Tidhold ne les développe pas et ne les recommande pas. Le
nom de leurs réglages change d'une application à l'autre et d'une version à l'autre. Cherchez un serveur ou un compte
WebDAV, puis un envoi automatique du dossier de l'appareil photo vers le dossier distant.

- **Android** : FolderSync (un compte WebDAV, puis une paire de dossiers qui envoie à intervalles réguliers le dossier
  de l'appareil photo vers le dossier distant) ou PhotoSync (une destination WebDAV avec transfert automatique).
- **iPhone et iPad** : PhotoSync (une destination WebDAV avec transfert automatique). iOS limite le travail en
  arrière-plan, si bien que l'application risque de n'envoyer les nouvelles photos qu'à son ouverture ou pendant la
  charge du téléphone.
- **Une copie à la main** : ouvrez Tidhold dans le navigateur du téléphone ou dans l'application installée, allez dans
  le dossier, puis touchez **Envoyer des photos**. La galerie ou l'appareil photo s'ouvre. L'application Fichiers d'iOS
  se connecte à des serveurs SMB, mais pas à un serveur WebDAV sans application supplémentaire.

## À quoi s'attendre

- **Grosses vidéos** : un fichier plus gros que `Tidhold:Files:MaximumUploadBytes` (10 Gio par défaut) est refusé. Le
  reverse proxy doit lui aussi accepter des envois de cette taille (`client_max_body_size`). Voir
  [la référence de la configuration](../configuration.fr.md#fichiers) et
  [Placer Tidhold derrière Nginx Proxy Manager](../operations/nginx-proxy-manager.fr.md).
- **Plusieurs fichiers à la fois** : Tidhold traite au plus `Tidhold:Files:MaximumConcurrentUploadsPerUser` envois en
  même temps par compte (4 par défaut) et refuse les autres avec `429`. Réglez l'application sur un ou deux transferts
  à la fois.
- **Limite de stockage** : les photos comptent dans votre espace de stockage. Un envoi qui dépasse votre limite est
  refusé avec `507`.
- **Les suppressions ne sont pas reproduites** : une application de sauvegarde envoie les nouvelles photos et ne touche
  pas à Tidhold quand vous supprimez une photo sur le téléphone. Une application réglée pour reproduire les
  suppressions (une synchronisation dans les deux sens) supprime aussi dans Tidhold. Ces fichiers vont alors dans votre
  corbeille, où ils restent pendant la durée de conservation que l'administrateur a fixée.
- **Une photo envoyée de nouveau** remplace le fichier et garde le contenu précédent comme version.
- **Les photos d'iPhone en HEIC** sont enregistrées telles qu'elles sont envoyées, mais la plupart des navigateurs ne
  savent pas les afficher. Si vous voulez les voir dans Tidhold, demandez à l'application ou à iOS d'envoyer du JPEG
  (sur iOS : Réglages > Appareil photo > Formats > Le plus compatible).
- **Un mauvais mot de passe d'application** compte comme un échec de connexion pour l'adresse du téléphone. Après
  plusieurs échecs, cette adresse est mise de côté pendant un moment, comme pour un navigateur.

## Installer Tidhold sur le téléphone

Une fois installé, Tidhold s'ouvre depuis l'écran d'accueil dans sa propre fenêtre, sans la barre d'adresse du
navigateur.

- **Android, avec Chrome** : ouvrez votre adresse Tidhold, puis le menu, et touchez **Installer l'application** (ou
  **Ajouter à l'écran d'accueil**). La page de votre compte propose aussi **Installer l'application** quand le
  navigateur le permet.
- **iPhone et iPad, avec Safari** : ouvrez votre adresse Tidhold, touchez **Partager**, puis
  **Sur l'écran d'accueil**.

L'application installée ne garde sur le téléphone que l'application elle-même, jamais vos fichiers, vos dossiers ni vos
photos. Sans connexion, elle s'ouvre quand même et indique que le serveur est injoignable. Se déconnecter efface aussi
cette copie.
