# Sauvegarder les photos d'un téléphone dans Tidhold

[Documentation](../README.fr.md) · [English version](photo-backup.md)

Une application installée sur votre téléphone peut envoyer vos nouvelles photos et vidéos dans Tidhold, sans que vous
ayez à y penser. Tidhold n'a pas sa propre application pour cela : vous en choisissez une qui sait utiliser WebDAV.

Vous pouvez aussi installer Tidhold sur l'écran d'accueil du téléphone. Vous y parcourez vos fichiers et y envoyez des
photos à la main, mais il ne fait pas de sauvegarde automatique.

## Avant de commencer

- Ouvrez **Mon compte** et vérifiez que la partie **Mots de passe d'application** apparaît. Sinon, demandez à
  l'administrateur d'activer WebDAV.
- Le téléphone utilise la même adresse que votre navigateur, en Wi-Fi comme en données mobiles. C'est celle du reverse
  proxy placé devant le serveur.

## Créer un mot de passe d'application

Ne donnez pas à l'application le mot de passe de votre compte. Créez-lui un mot de passe d'application : il n'ouvre que
vos fichiers, par WebDAV, et vous pouvez le révoquer à tout moment, par exemple si vous perdez le téléphone.

1. Cliquez sur vos initiales, en haut de l'écran, puis sur **Mon compte**. Allez à la partie
   **Mots de passe d'application**.
2. Donnez un nom qui rappelle l'appareil, par exemple `Photos du téléphone`, puis cliquez sur
   **Créer un mot de passe d'application**.
3. Copiez-le tout de suite : vous ne le reverrez pas.

Vous trouvez au même endroit l'adresse et le nom d'utilisateur à donner à l'application.

## Paramètres à saisir dans l'application

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav/`, affichée dans la partie **Mots de passe d'application** |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché au même endroit |
| Mot de passe | Le mot de passe d'application |
| Dossier distant | Un dossier de votre espace personnel, par exemple `Photos/Téléphone`. Créez-le d'abord dans l'écran Fichiers. |

Vous pouvez aussi envoyer les photos dans un dossier que l'on partage avec vous, si vous avez le droit d'y ajouter des
fichiers. L'adresse est alors `https://<votre domaine>/dav-shares/`.

## Choisir une application

Ces applications ne viennent pas du projet Tidhold, qui n'en recommande aucune en particulier. Le nom de leurs réglages
peut changer d'une version à l'autre. Cherchez comment ajouter un serveur ou un compte WebDAV, puis comment envoyer
automatiquement le dossier de l'appareil photo vers le dossier distant.

- **Android** : dans FolderSync, ajoutez un compte WebDAV, puis une paire de dossiers qui envoie régulièrement le
  dossier de l'appareil photo vers le dossier distant. Dans PhotoSync, ajoutez une destination WebDAV avec transfert
  automatique.
- **iPhone et iPad** : dans PhotoSync, ajoutez une destination WebDAV avec transfert automatique. Comme iOS limite ce
  que les applications font en arrière-plan, les photos ne partiront peut-être que lorsque vous ouvrez PhotoSync ou que
  le téléphone est en charge.
- **Une copie à la main** : ouvrez Tidhold dans le navigateur du téléphone ou depuis l'écran d'accueil. Allez dans le
  dossier, puis touchez **Envoyer des photos** pour ouvrir la galerie ou l'appareil photo. L'application Fichiers d'iOS
  ne convient pas : elle se connecte à des serveurs SMB, mais il lui faut une application supplémentaire pour WebDAV.

## À quoi s'attendre

- **Grosses vidéos** : Tidhold refuse un fichier plus gros que `Tidhold:Files:MaximumUploadBytes` (10 Gio par défaut).
  Le reverse proxy doit accepter des envois de la même taille (`client_max_body_size`). Voir
  [la référence de la configuration](../configuration.fr.md#fichiers) et
  [Placer Tidhold derrière Nginx Proxy Manager](../operations/nginx-proxy-manager.fr.md).
- **Plusieurs fichiers à la fois** : réglez l'application sur un ou deux transferts en même temps. Tidhold en accepte 4
  par compte par défaut (`Tidhold:Files:MaximumConcurrentUploadsPerUser`) et refuse les autres avec `429`.
- **Limite de stockage** : les photos occupent votre espace de stockage. Si vous dépassez votre limite, l'envoi est
  refusé avec `507`.
- **Les suppressions ne sont pas reproduites** : si vous supprimez une photo du téléphone, elle reste dans Tidhold.
  Attention, c'est différent si vous réglez l'application sur une synchronisation dans les deux sens. La photo est alors
  supprimée aussi dans Tidhold. Vous la retrouvez dans votre corbeille, pendant la durée fixée par l'administrateur.
- **Une photo envoyée de nouveau** remplace la précédente, dont le contenu est gardé comme version.
- **Les photos d'iPhone en HEIC** sont gardées telles quelles, mais la plupart des navigateurs ne savent pas les
  afficher. Pour les voir dans Tidhold, réglez l'application ou l'iPhone pour envoyer du JPEG (sur iOS : Réglages >
  Appareil photo > Formats > Le plus compatible).
- **Un mauvais mot de passe d'application** compte comme un échec de connexion. Après plusieurs échecs, Tidhold refuse
  pendant un moment les connexions depuis l'adresse du téléphone, comme il le ferait pour un navigateur.

## Installer Tidhold sur le téléphone

Tidhold s'ouvre alors depuis l'écran d'accueil, dans sa propre fenêtre, sans la barre d'adresse du navigateur.

- **Android, avec Chrome** : ouvrez votre adresse Tidhold, puis le menu de Chrome, et touchez
  **Installer l'application** ou **Ajouter à l'écran d'accueil**. Si le navigateur le permet, le bouton
  **Installer l'application** se trouve aussi sur la page de votre compte.
- **iPhone et iPad, avec Safari** : ouvrez votre adresse Tidhold, touchez **Partager**, puis **Sur l'écran d'accueil**.

Le téléphone garde seulement une copie de l'application, jamais vos fichiers, vos dossiers ni vos photos. Sans
connexion, Tidhold s'ouvre quand même et vous indique que le serveur est injoignable. Si vous vous déconnectez, cette
copie est effacée aussi.
