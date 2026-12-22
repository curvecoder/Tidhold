# Sauvegarder les photos d'un téléphone dans Tidhold

Tidhold n'a pas d'application mobile dédiée. Pour la sauvegarde automatique, une application WebDAV installée sur le
téléphone envoie d'elle-même, en arrière-plan, les nouvelles photos et vidéos dans un dossier de votre espace personnel.
L'application web de Tidhold, que vous pouvez installer sur l'écran d'accueil du téléphone, sert à consulter vos
fichiers et à envoyer des photos manuellement.

## Avant de commencer

- L'administrateur doit avoir activé WebDAV. Dans ce cas, la page de votre compte comporte une partie **Mots de passe
  d'application**.
- Le téléphone accède à Tidhold à la même adresse que votre navigateur, en Wi-Fi comme en données mobiles, par
  l'intermédiaire du reverse proxy placé devant le serveur.

## Créer un mot de passe d'application

L'application du téléphone se connecte avec un mot de passe d'application, jamais avec le mot de passe de votre compte.
Ce mot de passe ne donne accès à vos fichiers que par WebDAV. Vous pouvez le révoquer à tout moment, par exemple si vous
perdez votre téléphone.

1. Ouvrez la page de votre compte en cliquant sur vos initiales, en haut de l'écran, puis sur **Mon compte**, et
   rendez-vous dans la partie
   **Mots de passe d'application**.
2. Saisissez un nom qui identifie l'appareil, par exemple `Photos du téléphone`, puis cliquez sur
   **Créer un mot de passe d'application**.
3. Copiez aussitôt le mot de passe : il ne s'affichera plus.

Cette même partie indique l'adresse et le nom d'utilisateur à saisir dans l'application.

## Paramètres à saisir dans l'application

| Paramètre dans l'application | Valeur |
|------------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav/`, telle qu'indiquée dans la partie **Mots de passe d'application** |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, tel qu'indiqué dans la même partie |
| Mot de passe | Le mot de passe d'application |
| Dossier distant | Un dossier de votre espace personnel, par exemple `Photos/Téléphone`. Créez-le d'abord dans l'écran Fichiers. |

Pour un dossier partagé avec vous, utilisez plutôt l'adresse `https://<votre domaine>/dav-shares/`, à condition d'avoir
le droit d'y écrire.

## Choisir une application

Les applications ci-dessous sont développées par des tiers. Le projet Tidhold ne les développe pas et ne les cautionne
pas. Le nom de leurs réglages varie d'une application à l'autre et d'une version à l'autre. Cherchez un serveur ou un
compte WebDAV, puis un envoi automatique du dossier de l'appareil photo vers le dossier distant.

- **Android** :
  - FolderSync : créez un compte WebDAV, puis une paire de dossiers qui envoie à intervalles réguliers le dossier de
    l'appareil photo vers le dossier distant.
  - PhotoSync : créez une destination WebDAV avec transfert automatique.
- **iPhone et iPad** : PhotoSync, avec une destination WebDAV et le transfert automatique. Comme iOS limite le travail
  en arrière-plan, l'application risque de n'envoyer les nouvelles photos qu'à son ouverture ou pendant la charge du
  téléphone.
- **Une copie à la main** : ouvrez Tidhold dans le navigateur du téléphone ou dans l'application installée, allez dans
  le dossier, puis touchez **Envoyer des photos**. La galerie ou l'appareil photo s'ouvre. L'application Fichiers d'iOS
  sait se connecter à un serveur SMB, mais pas à un serveur WebDAV sans application supplémentaire.

## À quoi s'attendre

- **Grandes vidéos** : un fichier qui dépasse `Tidhold:Files:MaximumUploadBytes` (10 Gio par défaut) est refusé. Le
  reverse proxy doit lui aussi accepter des envois de cette taille (`client_max_body_size`). Voir
  [la référence de la configuration](../configuration.fr.md#fichiers) et
  [Placer Tidhold derrière Nginx Proxy Manager](../operations/nginx-proxy-manager.fr.md).
- **Plusieurs fichiers à la fois** : Tidhold traite au plus `Tidhold:Files:MaximumConcurrentUploadsPerUser` envois
  simultanés par compte (4 par défaut) et refuse les autres avec le code `429`. Réglez l'application sur un ou deux
  transferts simultanés.
- **Limite de stockage** : les photos comptent dans votre espace de stockage. Un envoi qui dépasse votre limite est
  refusé avec le code `507`.
- **Les suppressions ne sont pas reproduites** : une application de sauvegarde envoie les nouvelles photos, mais ne
  touche à rien dans Tidhold quand vous supprimez une photo du téléphone. En revanche, une application réglée pour
  reproduire les suppressions (synchronisation dans les deux sens) supprime aussi le fichier dans Tidhold. Il part alors
  dans votre corbeille, où il reste pendant la durée de conservation fixée par l'administrateur.
- **Une photo envoyée de nouveau** remplace le fichier. Le contenu précédent est conservé sous forme de version.
- **Les photos d'iPhone en HEIC** sont enregistrées telles quelles, mais la plupart des navigateurs ne savent pas les
  afficher. Pour les voir dans Tidhold, demandez à l'application ou à iOS d'envoyer du JPEG (sur iOS : Réglages >
  Appareil photo > Formats > Le plus compatible).
- **Un mauvais mot de passe d'application** compte comme un échec de connexion depuis l'adresse du téléphone. Après
  plusieurs échecs, cette adresse est verrouillée pendant un moment, comme pour un navigateur.

## Installer Tidhold sur le téléphone

Une fois installé, Tidhold s'ouvre depuis l'écran d'accueil dans sa propre fenêtre, sans la barre d'adresse du
navigateur.

- **Android, avec Chrome** : ouvrez votre adresse Tidhold, puis le menu, et touchez **Installer l'application** (ou
  **Ajouter à l'écran d'accueil**). La page de votre compte propose aussi **Installer l'application** quand le
  navigateur le permet.
- **iPhone et iPad, avec Safari** : ouvrez votre adresse Tidhold, touchez **Partager**, puis
  **Sur l'écran d'accueil**.

L'application installée ne conserve sur le téléphone que l'application elle-même, jamais vos fichiers, vos dossiers ou
vos photos. Hors connexion, elle s'ouvre quand même et indique que le serveur est injoignable. La déconnexion efface
aussi cette copie.
