# Ouvrir et enregistrer des documents Office depuis un ordinateur

[Documentation](../README.fr.md) · [English version](office-documents.md)

Tidhold peut apparaître sur votre ordinateur comme un lecteur réseau, grâce à WebDAV. Vous ouvrez alors vos documents,
vos classeurs et vos présentations directement dans Microsoft Office ou LibreOffice. Quand vous enregistrez, le fichier
est à jour dans Tidhold : vous n'avez rien à télécharger ni à renvoyer.

## Avant de commencer

- Ouvrez **Mon compte** et vérifiez que la partie **Mots de passe d'application** apparaît. Sinon, demandez à
  l'administrateur d'activer WebDAV.
- Dans cette partie, créez un mot de passe d'application pour l'ordinateur. Copiez-le tout de suite : vous ne le
  reverrez pas. Si l'ordinateur ne doit voir qu'un seul dossier, par exemple `Documents`, choisissez ce dossier sous
  **Dossier ou fichier (facultatif)**. Voir [Votre compte](../screens/14-account.fr.md#mots-de-passe-dapplication).
- Utilisez l'adresse en `https://` affichée dans cette partie. C'est celle du reverse proxy placé devant Tidhold.

| Réglage | Valeur |
|---------|--------|
| Adresse | `https://<votre domaine>/dav/` |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché dans la partie **Mots de passe d'application** |
| Mot de passe | Le mot de passe d'application de cet ordinateur |

Les dossiers que l'on partage avec vous ont une autre adresse : `https://<votre domaine>/dav-shares/`. Connectez-la
comme un second lecteur. Si l'on partage avec vous un seul fichier, il s'y trouve dans un dossier qui porte son nom. Il faut pour cela un mot de passe d'application qui n'est pas limité à un dossier.

## Connecter l'ordinateur

### Windows

1. Ouvrez l'Explorateur de fichiers, puis **Ce PC**, et choisissez **Connecter un lecteur réseau**.
2. Choisissez une lettre de lecteur. Dans le champ du dossier, saisissez `https://<votre domaine>/dav/`.
3. Cochez **Se connecter à l'aide d'informations d'identification différentes**, puis cliquez sur **Terminer**.
4. Saisissez votre nom d'utilisateur et le mot de passe d'application. Si l'ordinateur est à vous, cochez la case qui
   les mémorise.

Sur un lecteur WebDAV, Windows refuse par défaut les fichiers de plus de 50 000 000 octets (valeur
`FileSizeLimitInBytes` de son service WebClient). Envoyez les plus gros depuis l'écran des fichiers de Tidhold.

### macOS

1. Dans le Finder, choisissez **Aller**, puis **Se connecter au serveur**.
2. Saisissez `https://<votre domaine>/dav/` et cliquez sur **Se connecter**.
3. Choisissez de vous connecter en tant qu'utilisateur enregistré, puis saisissez votre nom d'utilisateur et le mot de
   passe d'application.

Vous verrez peut-être apparaître de petits fichiers `.DS_Store`, ou dont le nom commence par `._`. Ils ne servent qu'au
Finder et vous pouvez les supprimer.

### Linux

- **Fichiers de GNOME** : choisissez **Autres emplacements**, en bas du panneau latéral. Saisissez
  `davs://<votre domaine>/dav/` dans le champ d'adresse du serveur, en bas de la fenêtre, puis connectez-vous.
- **Dolphin (KDE)** : saisissez `webdavs://<votre domaine>/dav/` dans la barre d'adresse.

Saisissez ensuite votre nom d'utilisateur et le mot de passe d'application. Vous pouvez demander à l'ordinateur de les
retenir.

## Ouvrir et enregistrer un document

Ouvrez le document depuis le lecteur réseau, modifiez-le et enregistrez-le comme d'habitude. Tidhold garde l'ancien
contenu comme [version](../screens/05-versions.fr.md).

LibreOffice peut aussi se passer du lecteur réseau :

1. Choisissez **Fichier**, puis **Ouvrir un document distant**, puis **Ajouter un service**.
2. Choisissez le type WebDAV. Saisissez votre domaine comme hôte, `443` comme port et `/dav/` comme racine, puis cochez
   la connexion sécurisée.
3. Saisissez votre nom d'utilisateur et le mot de passe d'application.

Vous ouvrez et enregistrez ensuite vos documents directement dans Tidhold.

## Quand deux personnes modifient le même document

- **Un document verrouillé** : certains programmes posent un verrou WebDAV sur le document qu'ils ouvrent. Aucun autre
  programme ne peut alors le modifier, pas même Tidhold dans le navigateur, tant que le verrou n'est pas levé. S'il ne
  l'est jamais, il expire au bout d'une heure par défaut. LibreOffice pose un verrou quand il ouvre le document par sa
  propre connexion WebDAV.
- **Un document modifié entre-temps** : si le programme indique de quelle version il est parti (`If-Match`), Tidhold
  refuse l'enregistrement et répond `412`. Sinon, le document est remplacé et l'ancien contenu est gardé comme version.

Vous ne pouvez pas écrire à plusieurs en même temps dans un document, comme avec la coédition d'Office. Tidhold garde
des fichiers, mais ne propose pas de suite bureautique en ligne.

## À quoi s'attendre

- **Rapidité** : le lecteur réseau va chercher chaque fichier sur le serveur quand vous l'ouvrez. Les gros fichiers et
  les grands dossiers s'ouvrent donc moins vite que sur le disque de l'ordinateur, surtout avec des données mobiles.
- **Suppressions** : un fichier supprimé depuis le lecteur va dans votre corbeille Tidhold.
- **Espace de stockage** : les documents et leurs versions occupent votre espace de stockage. Si vous dépassez votre
  limite, l'enregistrement est refusé.
- **Un mauvais mot de passe d'application** compte comme un échec de connexion. Après plusieurs échecs, Tidhold refuse
  pendant un moment les connexions depuis l'adresse de l'ordinateur, comme il le ferait pour un navigateur.
