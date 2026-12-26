# Synchroniser une base KeePass avec Tidhold

Une base KeePass tient dans un seul fichier chiffré, au format `.kdbx`. Rangée dans Tidhold, c'est le même fichier sur
votre ordinateur et sur vos téléphones. Tidhold ne voit jamais les mots de passe qu'il contient : il stocke le fichier
tel qu'il le reçoit. Chaque appareil ouvre la base par WebDAV, avec son propre mot de passe d'application, limité au
dossier de la base.

## Avant de commencer

- L'administrateur doit avoir activé WebDAV. La page de votre compte affiche alors une partie
  **Mots de passe d'application**.
- Mettez la base dans un dossier à elle, par exemple `KeePass`. Créez ce dossier dans l'écran des fichiers et envoyez-y
  le fichier `.kdbx`, ou laissez le premier appareil l'y enregistrer.

## Créer un mot de passe d'application par appareil

1. Ouvrez la page de votre compte, avec vos initiales en haut de l'écran puis **Mon compte**, et allez à la partie
   **Mots de passe d'application**.
2. Saisissez un nom qui désigne l'appareil, par exemple `KeePass téléphone`.
3. Sous **Dossier ou fichier (facultatif)**, cliquez sur **Choisir un dossier ou un fichier**, ouvrez le dossier de la
   base et cliquez sur le fichier `.kdbx`.
4. Saisissez le mot de passe de votre compte, cliquez sur **Créer un mot de passe d'application** et copiez-le aussitôt :
   il ne s'affichera plus. L'adresse du fichier, à donner à l'application, s'affiche juste en dessous.

Ce mot de passe ouvre tout le dossier qui contient le fichier, et rien d'autre. Il n'est pas limité au seul fichier, car
beaucoup d'applications écrivent un fichier temporaire à côté de la base quand elles enregistrent. L'appareil le voit comme la racine de l'adresse WebDAV. Il ne peut atteindre ni
vos autres fichiers, ni les dossiers partagés avec vous. Si vous perdez le téléphone, cliquez sur **Révoquer** en face
de son mot de passe : les autres appareils continuent de fonctionner. Si vous supprimez le dossier ou le remplacez par
un autre, ses mots de passe cessent définitivement de fonctionner, même si vous recréez ensuite le dossier. Créez-en de
nouveaux pour le nouveau dossier.

## Réglages à indiquer aux applications

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav/`, telle que l'affiche la partie **Mots de passe d'application** |
| Adresse du fichier, si l'application la demande | `https://<votre domaine>/dav/Passwords.kdbx`, avec le nom de votre fichier |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché dans la même partie |
| Mot de passe | Le mot de passe d'application de cet appareil |

Avec un mot de passe limité à un dossier, la base est à la racine de l'adresse. N'y répétez pas le nom du dossier.

## Choisir une application

Ces applications sont développées par des tiers. Le projet Tidhold ne les développe pas et ne les recommande pas. Le
nom de leurs réglages change d'une application à l'autre et d'une version à l'autre.

- **KeePass 2 sur Windows** : choisissez **File**, **Open**, **Open URL**, puis indiquez l'adresse du fichier, votre nom
  d'utilisateur et le mot de passe d'application. Pour travailler aussi sans connexion, gardez une copie de la base sur
  l'ordinateur et utilisez **File**, **Synchronize**, **Synchronize with URL** avec la même adresse : KeePass fusionne
  alors les deux bases.
- **KeePassXC sur un ordinateur** : KeePassXC ouvre un fichier situé sur un lecteur, pas à une adresse WebDAV.
  Connectez l'adresse WebDAV comme lecteur réseau, de la façon décrite dans
  [Ouvrir et enregistrer des documents Office](office-documents.fr.md#connecter-lordinateur), avec le mot de passe
  d'application limité au dossier. Ouvrez ensuite le fichier `.kdbx` depuis ce lecteur.
- **Keepass2Android sur Android** : ouvrez un fichier depuis un emplacement HTTPS (WebDAV), puis indiquez l'adresse du
  fichier, votre nom d'utilisateur et le mot de passe d'application.
- **KeePassium sur iPhone et iPad** : ajoutez la base depuis un serveur WebDAV, avec la même adresse de fichier, le même
  nom d'utilisateur et le même mot de passe d'application.

## En cas de conflit

Il y a conflit quand deux appareils modifient la base avant d'avoir reçu les changements de l'autre. Par exemple, un
téléphone hors connexion et l'ordinateur la modifient en même temps. Tidhold ne fusionne jamais deux bases : un fichier
`.kdbx` est chiffré, donc le serveur ne peut pas le lire. Ce qui se passe dépend de ce que l'application envoie quand
elle enregistre :

- **Une application qui envoie l'étiquette de la version qu'elle a lue** (`If-Match`) est refusée avec `412` si le
  fichier a changé depuis. Le fichier le plus récent reste tel quel. L'application peut le recharger ou le fusionner
  avant d'enregistrer de nouveau.
- **Une application qui enregistre sans cette étiquette** remplace le fichier. Le contenu remplacé est gardé comme
  [version](../screens/05-versions.fr.md) du fichier, pendant 30 jours par défaut.
- **Un fichier verrouillé par une autre application** avec un verrou WebDAV ne peut pas être remplacé tant que le
  verrou n'est pas levé ou n'a pas expiré.

Pour retrouver des entrées perdues dans une version remplacée, cliquez sur **Versions** sur la ligne de la base et
téléchargez la version précédente. Ajoutez-la ensuite à la base actuelle avec **Merge from database** dans KeePassXC,
puis enregistrez le résultat.

Pour éviter les conflits, n'ouvrez la base sur un appareil qu'après l'enregistrement des modifications faites sur les
autres. Fermez-la, ou enregistrez-la, avant de la modifier ailleurs.

## À quoi s'attendre

- **Versions** : chaque enregistrement de la base garde le contenu remplacé comme version, jusqu'à 10 par fichier par
  défaut. Voir [Versions](../configuration.fr.md#versions) dans la référence de la configuration.
- **Un mauvais mot de passe d'application** compte comme un échec de connexion pour l'adresse de l'appareil. Après
  plusieurs échecs, cette adresse est mise de côté pendant un moment, comme pour un navigateur.
- **Espace de stockage** : la base et ses versions comptent dans votre espace de stockage.
