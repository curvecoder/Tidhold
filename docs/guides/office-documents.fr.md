# Ouvrir et enregistrer des documents Office depuis un ordinateur

Un ordinateur peut se connecter à Tidhold par WebDAV, comme à un lecteur réseau. Vos documents, classeurs et
présentations s'ouvrent alors depuis ce lecteur dans Microsoft Office ou LibreOffice. Quand vous les enregistrez, ils
sont écrits directement dans Tidhold, sans téléchargement ni envoi manuel.

## Avant de commencer

- L'administrateur doit avoir activé WebDAV. Dans ce cas, la page de votre compte affiche une partie
  **Mots de passe d'application**.
- Créez-y un mot de passe d'application pour l'ordinateur et copiez-le aussitôt : il ne s'affichera plus. Pour ne
  montrer qu'un seul dossier à l'ordinateur, saisissez-le dans **Dossier (facultatif)**, par exemple `Documents`. Voir
  [Votre compte](../screens/14-account.fr.md#mots-de-passe-dapplication).
- Utilisez l'adresse en `https://` affichée dans cette partie. Tidhold est joint par le reverse proxy placé devant lui.

| Réglage | Valeur |
|---------|--------|
| Adresse | `https://<votre domaine>/dav/` |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché dans la partie **Mots de passe d'application** |
| Mot de passe | Le mot de passe d'application de cet ordinateur |

Les dossiers partagés avec vous se trouvent à l'adresse `https://<votre domaine>/dav-shares/`, à connecter comme un
second lecteur. Un mot de passe limité à un dossier n'y donne pas accès.

## Connecter l'ordinateur

### Windows

1. Ouvrez l'Explorateur de fichiers, puis **Ce PC**, et choisissez **Connecter un lecteur réseau**.
2. Choisissez une lettre de lecteur et saisissez l'adresse `https://<votre domaine>/dav/` comme dossier.
3. Cochez **Se connecter à l'aide d'informations d'identification différentes**, puis cliquez sur **Terminer**.
4. Saisissez votre nom d'utilisateur et le mot de passe d'application. Cochez la case qui les mémorise si l'ordinateur
   vous appartient.

Par défaut, Windows refuse sur un lecteur WebDAV tout fichier de plus de 50 000 000 octets (valeur
`FileSizeLimitInBytes` de son service WebClient). Pour un fichier plus gros, passez plutôt par l'écran des fichiers.

### macOS

1. Dans le Finder, choisissez **Aller**, puis **Se connecter au serveur**.
2. Saisissez `https://<votre domaine>/dav/` et cliquez sur **Se connecter**.
3. Choisissez de vous connecter en tant qu'utilisateur enregistré, puis saisissez votre nom d'utilisateur et le mot de
   passe d'application.

Le Finder peut écrire à côté de vos fichiers de petits fichiers dont le nom commence par `._`, ainsi que des fichiers
`.DS_Store`. Ils contiennent des informations propres au Finder et peuvent être supprimés.

### Linux

- **Fichiers de GNOME** : choisissez **Autres emplacements** en bas du panneau latéral, saisissez
  `davs://<votre domaine>/dav/` dans le champ d'adresse du serveur, en bas de la fenêtre, puis connectez-vous.
- **Dolphin (KDE)** : saisissez `webdavs://<votre domaine>/dav/` dans la barre d'adresse.

Les deux demandent le nom d'utilisateur et le mot de passe d'application, et peuvent les mémoriser.

## Ouvrir et enregistrer un document

Ouvrez le document depuis le lecteur réseau, modifiez-le et enregistrez-le comme d'habitude. Le fichier est remplacé
dans Tidhold et son contenu précédent est conservé comme [version](../screens/05-versions.fr.md).

LibreOffice peut aussi ouvrir un document de Tidhold sans lecteur réseau :

1. Choisissez **Fichier**, puis **Ouvrir un document distant**, puis **Ajouter un service**.
2. Choisissez le type WebDAV, puis saisissez votre domaine comme hôte, le port `443` et `/dav/` comme racine. Cochez
   la connexion sécurisée.
3. Saisissez votre nom d'utilisateur et le mot de passe d'application.

LibreOffice ouvre et enregistre ensuite les documents directement dans Tidhold.

## Quand deux personnes modifient le même document

- **Un document verrouillé** : un programme qui pose un verrou WebDAV sur un document empêche les autres programmes,
  et l'interface web, de le modifier jusqu'à ce que le verrou soit levé ou expire, au bout d'une heure par défaut.
  LibreOffice pose un tel verrou quand il ouvre un document par sa propre connexion WebDAV.
- **Un document modifié entre-temps** : un programme qui envoie l'étiquette de la version qu'il a lue (`If-Match`) est
  refusé avec `412` si le document a changé depuis. Un programme qui enregistre sans cette étiquette remplace le
  document, et le contenu remplacé est conservé comme version.

La coédition d'Office, où plusieurs personnes écrivent dans le même document en même temps, n'est pas disponible :
Tidhold stocke des fichiers et ne propose pas de suite bureautique en ligne.

## À quoi s'attendre

- **Rapidité** : un lecteur réseau lit chaque fichier sur le serveur à son ouverture. Les grands dossiers et les gros
  fichiers s'ouvrent plus lentement que sur un disque local, et plus lentement encore sur un réseau mobile.
- **Suppressions** : un fichier supprimé depuis le lecteur part dans votre corbeille Tidhold.
- **Espace de stockage** : les documents et leurs versions sont décomptés de votre espace de stockage. Un
  enregistrement qui dépasse votre limite est refusé.
- **Un mauvais mot de passe d'application** compte comme un échec de connexion pour l'adresse de l'ordinateur. Au-delà
  de quelques échecs, cette adresse est mise en attente pendant un moment, comme pour un navigateur.
