# Synchroniser une base KeePass avec Tidhold

Une base KeePass tient dans un seul fichier chiffré, au format `.kdbx`. Rangée dans Tidhold, elle reste la même sur
votre ordinateur et sur vos téléphones. Tidhold ne voit jamais les mots de passe qu'elle contient : il stocke le fichier
tel qu'il le reçoit. Chaque appareil ouvre la base par WebDAV, avec son propre mot de passe d'application, limité au
dossier de la base.

## Avant de commencer

- L'administrateur doit avoir activé WebDAV. Dans ce cas, la page de votre compte affiche une partie
  **Mots de passe d'application**.
- Rangez la base dans un dossier réservé, par exemple `KeePass`. Créez ce dossier dans l'écran des fichiers et
  envoyez-y le fichier `.kdbx`, ou laissez le premier appareil l'y enregistrer.

## Créer un mot de passe d'application par appareil

1. Ouvrez la page de votre compte, en cliquant sur vos initiales en haut de l'écran puis sur **Mon compte**, et allez à la partie **Mots de passe d'application**.
2. Saisissez un nom qui désigne l'appareil, par exemple `KeePass téléphone`.
3. Dans **Dossier (facultatif)**, saisissez le dossier de la base, par exemple `KeePass`.
4. Cliquez sur **Créer un mot de passe d'application** et copiez-le aussitôt : il ne s'affichera plus.

Ce mot de passe n'ouvre que ce dossier. L'appareil le voit comme la racine de l'adresse WebDAV et n'a accès ni à vos
autres fichiers, ni aux dossiers partagés avec vous. En cas de perte du téléphone, cliquez sur **Révoquer** en face de
son mot de passe : les autres appareils continuent de fonctionner. Si vous supprimez le dossier, ou le remplacez par un
autre, ses mots de passe cessent définitivement de fonctionner, même si vous recréez le dossier. Créez-en de nouveaux
pour le nouveau dossier.

## Réglages à indiquer aux applications

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav/`, telle qu'affichée dans la partie **Mots de passe d'application** |
| Adresse du fichier, si l'application la demande | `https://<votre domaine>/dav/Passwords.kdbx`, avec le nom de votre fichier |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché dans la même partie |
| Mot de passe | Le mot de passe d'application de cet appareil |

Avec un mot de passe limité à un dossier, la base se trouve à la racine de l'adresse : n'y ajoutez pas le nom du
dossier.

## Choisir une application

Ces applications sont développées par des tiers. Le projet Tidhold ne les développe pas et ne les cautionne pas. Le nom
de leurs réglages varie d'une application et d'une version à l'autre.

- **KeePassXC sur un ordinateur** : KeePassXC ouvre un fichier sur un lecteur, pas à une adresse WebDAV. Connectez
  l'adresse WebDAV comme lecteur réseau, comme l'explique
  [Ouvrir et enregistrer des documents Office](office-documents.fr.md#connecter-lordinateur), avec le mot de passe
  d'application limité au dossier. Ouvrez ensuite le fichier `.kdbx` depuis ce lecteur.
- **Keepass2Android sur Android** : ouvrez un fichier depuis un emplacement HTTPS (WebDAV), puis indiquez l'adresse du
  fichier, votre nom d'utilisateur et le mot de passe d'application.
- **KeePassium sur iPhone et iPad** : ajoutez la base depuis un serveur WebDAV, avec la même adresse de fichier, le même
  nom d'utilisateur et le même mot de passe d'application.

## En cas de conflit

Il y a conflit quand deux appareils modifient la base avant d'avoir reçu les modifications de l'autre. C'est le cas, par exemple, d'un téléphone hors connexion et de l'ordinateur qui modifient la base en même temps. Tidhold ne fusionne jamais deux bases : le fichier `.kdbx` est chiffré et le serveur ne peut pas le lire. Ce qui se passe dépend de ce que l'application envoie à l'enregistrement :

- **L'application envoie l'étiquette de la version qu'elle a lue** (`If-Match`) : si le fichier a changé depuis, le
  serveur refuse l'enregistrement avec `412`. Le fichier le plus récent reste intact, et l'application peut le recharger
  ou le fusionner avant d'enregistrer à nouveau.
- **L'application enregistre sans cette étiquette** : elle remplace le fichier. Le contenu remplacé est conservé comme
  [version](../screens/05-versions.fr.md) du fichier, pendant 30 jours par défaut.
- **Une autre application a verrouillé le fichier** avec un verrou WebDAV : il ne peut pas être remplacé tant que le
  verrou n'est pas levé ou n'a pas expiré.

Pour récupérer des entrées perdues dans une version remplacée, cliquez sur **Versions** sur la ligne de la base et
téléchargez la version précédente. Ajoutez-la ensuite à la base actuelle avec **Merge from database** dans KeePassXC,
puis enregistrez le résultat.

Pour éviter les conflits, n'ouvrez la base sur un appareil qu'une fois les modifications des autres enregistrées.
Fermez-la, ou enregistrez-la, avant de la modifier ailleurs.

## À quoi s'attendre

- **Versions** : chaque enregistrement de la base conserve le contenu remplacé comme version, jusqu'à 10 par fichier
  par défaut. Voir [Versions](../configuration.fr.md#versions) dans la référence de configuration.
- **Un mauvais mot de passe d'application** compte comme un échec de connexion pour l'adresse de l'appareil. Au-delà
  de quelques échecs, cette adresse est mise en attente pendant un moment, comme pour un navigateur.
- **Espace de stockage** : la base et ses versions sont décomptées de votre espace de stockage.
