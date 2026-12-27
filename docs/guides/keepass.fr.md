# Synchroniser une base KeePass avec Tidhold

[Documentation](../README.fr.md) · [English version](keepass.md)

KeePass range vos mots de passe dans un seul fichier chiffré, au format `.kdbx`. Mettez ce fichier dans Tidhold, et
votre ordinateur et vos téléphones utilisent tous la même base. Tidhold ne peut pas lire les mots de passe qu'elle
contient : il garde le fichier tel qu'il le reçoit.

Chaque appareil ouvre la base par WebDAV, avec un mot de passe d'application à lui, qui n'ouvre que le dossier de la
base.

## Avant de commencer

- Ouvrez **Mon compte** et vérifiez que la partie **Mots de passe d'application** apparaît. Sinon, demandez à
  l'administrateur d'activer WebDAV.
- Mettez la base dans un dossier à elle, par exemple `KeePass`. Créez ce dossier dans l'écran des fichiers et envoyez-y
  le fichier `.kdbx`, ou laissez le premier appareil l'y enregistrer.

## Créer un mot de passe d'application par appareil

1. Cliquez sur vos initiales, en haut de l'écran, puis sur **Mon compte**. Allez à la partie
   **Mots de passe d'application**.
2. Donnez un nom qui rappelle l'appareil, par exemple `KeePass téléphone`.
3. Sous **Dossier ou fichier (facultatif)**, cliquez sur **Choisir un dossier ou un fichier**. Ouvrez le dossier de la
   base et cliquez sur le fichier `.kdbx`.
4. Saisissez le mot de passe de votre compte, puis cliquez sur **Créer un mot de passe d'application**. Copiez-le tout
   de suite : vous ne le reverrez pas. L'adresse du fichier, à donner à l'application, s'affiche juste en dessous.

Ce mot de passe ouvre le dossier où se trouve le fichier, et rien d'autre : ni vos autres fichiers, ni les dossiers
partagés avec vous. Il ne peut pas se limiter au seul fichier, car beaucoup d'applications écrivent un fichier
temporaire à côté de la base quand elles l'enregistrent. Pour l'appareil, ce dossier est la racine de l'adresse WebDAV.

Si vous perdez le téléphone, cliquez sur **Révoquer** en face de son mot de passe. Vos autres appareils continuent de
fonctionner.

Ne supprimez pas le dossier et ne le remplacez pas par un autre : ses mots de passe cesseraient définitivement de
fonctionner, même si vous le recréez ensuite. Il faudrait en créer de nouveaux.

## Réglages à indiquer aux applications

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav/`, affichée dans la partie **Mots de passe d'application** |
| Adresse du fichier, si l'application la demande | `https://<votre domaine>/dav/Passwords.kdbx`, avec le nom de votre fichier |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché au même endroit |
| Mot de passe | Le mot de passe d'application de cet appareil |

N'ajoutez pas le nom du dossier à l'adresse. Le mot de passe étant limité à ce dossier, la base se trouve directement à
la racine.

## Choisir une application

Ces applications ne viennent pas du projet Tidhold, qui n'en recommande aucune en particulier. Le nom de leurs réglages
peut changer d'une version à l'autre.

- **KeePass 2 sur Windows** : choisissez **File**, **Open**, **Open URL**. Saisissez l'adresse du fichier, votre nom
  d'utilisateur et le mot de passe d'application. Pour travailler aussi sans connexion, gardez une copie de la base sur
  l'ordinateur. Choisissez ensuite **File**, **Synchronize**, **Synchronize with URL** et donnez la même adresse :
  KeePass fusionne les deux bases.
- **KeePassXC sur un ordinateur** : KeePassXC ne sait pas ouvrir une adresse WebDAV. Connectez d'abord cette adresse
  comme un lecteur réseau, avec le mot de passe d'application limité au dossier. La marche à suivre est dans
  [Ouvrir et enregistrer des documents Office](office-documents.fr.md#connecter-lordinateur). Ouvrez ensuite le fichier
  `.kdbx` depuis ce lecteur.
- **Keepass2Android sur Android** : ouvrez un fichier depuis un emplacement HTTPS (WebDAV). Saisissez l'adresse du
  fichier, votre nom d'utilisateur et le mot de passe d'application.
- **KeePassium sur iPhone et iPad** : ajoutez la base depuis un serveur WebDAV, avec la même adresse de fichier, le même
  nom d'utilisateur et le même mot de passe d'application.

## En cas de conflit

Il y a conflit quand deux appareils modifient la base chacun de leur côté, par exemple l'ordinateur et un téléphone hors
connexion. Tidhold ne peut pas fusionner les deux bases, puisqu'elles sont chiffrées et qu'il ne sait pas les lire. La
suite dépend de l'application :

- **Une application qui indique de quelle version elle est partie** (`If-Match`) ne peut pas enregistrer si le fichier a
  changé depuis. Tidhold répond `412` et garde le fichier le plus récent. L'application peut alors le recharger, ou le
  fusionner, puis enregistrer de nouveau.
- **Une application qui ne l'indique pas** remplace le fichier. L'ancien contenu est gardé comme
  [version](../screens/05-versions.fr.md), pendant 30 jours par défaut.
- **Un fichier verrouillé par une autre application** avec un verrou WebDAV ne peut pas être remplacé. Il faut attendre
  que le verrou soit levé ou qu'il expire.

Si des entrées ont disparu après un remplacement, cliquez sur **Versions** à côté de la base et téléchargez la version
précédente. Dans KeePassXC, ajoutez-la à la base actuelle avec **Merge from database**, puis enregistrez.

Pour éviter les conflits, travaillez sur un appareil à la fois. Enregistrez ou fermez la base sur le premier avant de
l'ouvrir sur un autre.

## À quoi s'attendre

- **Versions** : à chaque enregistrement de la base, Tidhold garde l'ancien contenu comme version. Il en garde jusqu'à
  10 par fichier par défaut. Voir [Versions](../configuration.fr.md#versions) dans la référence de la configuration.
- **Un mauvais mot de passe d'application** compte comme un échec de connexion. Après plusieurs échecs, Tidhold refuse
  pendant un moment les connexions depuis l'adresse de l'appareil, comme il le ferait pour un navigateur.
- **Espace de stockage** : la base et ses versions occupent votre espace de stockage.
