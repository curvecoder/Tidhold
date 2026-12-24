# Synchroniser agendas et contacts avec Tidhold

Tidhold garde vos agendas, avec leurs événements et leurs tâches, ainsi que vos carnets d'adresses. Les téléphones, les
tablettes et les ordinateurs les synchronisent en CalDAV pour les agendas et en CardDAV pour les contacts. Ce sont les
deux normes que comprennent la plupart des applications d'agenda et de contacts. Chaque appareil se connecte avec son
propre mot de passe d'application, créé pour les agendas et les contacts, qui n'ouvre aucun de vos fichiers.

## Avant de commencer

- L'administrateur doit avoir activé WebDAV, ainsi que les agendas et les contacts. Quand les deux sont activés, la
  barre latérale affiche un écran **Agendas et contacts**.
- Votre compte démarre avec un agenda et un carnet d'adresses. Tidhold les crée la première fois que vous ouvrez cet
  écran, ou qu'un appareil se connecte. Vous pouvez en ajouter d'autres sur le même écran.

## Créer un mot de passe d'application par appareil

1. Ouvrez la page de votre compte, avec vos initiales en haut de l'écran puis **Mon compte**, et allez à la partie
   **Mots de passe d'application**.
2. Saisissez un nom qui désigne l'appareil, par exemple `Agenda téléphone`.
3. Dans **Ce qu'il ouvre**, choisissez **Mes agendas et contacts**.
4. Cliquez sur **Créer un mot de passe d'application** et copiez-le aussitôt : il ne s'affichera plus.

Ce mot de passe ouvre vos agendas et vos carnets d'adresses, ainsi que ceux qu'on a partagés avec vous, mais aucun de
vos fichiers. À l'inverse, un mot de passe créé pour les fichiers n'ouvre aucun agenda. Si vous perdez l'appareil,
cliquez sur **Révoquer** en face de son mot de passe : les autres appareils continuent de fonctionner.

## Réglages à indiquer aux applications

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav-principal/`, telle que l'affiche l'écran **Agendas et contacts** |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché dans la même partie |
| Mot de passe | Le mot de passe d'application de cet appareil |

La plupart des applications acceptent aussi l'adresse du serveur seule, `https://<votre domaine>/`, et trouvent le
reste d'elles-mêmes. Si une application ne trouve aucun agenda de cette façon, donnez-lui l'adresse complète ci-dessus.

## Choisir une application

Ces applications sont développées par des tiers. Le projet Tidhold ne les développe pas et ne les recommande pas. Le
nom de leurs réglages change d'une application à l'autre et d'une version à l'autre.

### DAVx5 sur Android

DAVx5 synchronise les agendas, les tâches et les contacts avec les applications d'agenda et de contacts du téléphone.

1. Dans DAVx5, ajoutez un compte et choisissez la connexion par URL et nom d'utilisateur.
2. Indiquez l'adresse du serveur, votre nom d'utilisateur et le mot de passe d'application.
3. Choisissez les agendas et les carnets d'adresses à synchroniser.

Pour les tâches, il vous faut une application de tâches qui fonctionne avec DAVx5, comme jtx Board, Tasks.org ou
OpenTasks.

### iPhone, iPad et Mac

Sur un iPhone ou un iPad, ajoutez un compte dans les réglages de l'app Calendrier, touchez **Autre**, puis
**Ajouter un compte CalDAV**. Pour les contacts, faites de même dans les réglages de l'app Contacts et touchez
**Ajouter un compte CardDAV**. Sur un Mac, ouvrez **Comptes Internet** dans les Réglages Système, cliquez sur
**Ajouter un autre compte**, puis sur **Compte CalDAV** ou **Compte CardDAV**. L'emplacement de ces réglages change
selon la version d'iOS et de macOS.

Dans tous les cas, indiquez l'adresse du serveur, votre nom d'utilisateur et le mot de passe d'application. Si l'appareil
demande un type de compte, choisissez le type manuel et donnez l'adresse complète du serveur.

### Thunderbird

- **Agendas** : dans l'agenda, créez un nouvel agenda **Sur le réseau**. Indiquez votre nom d'utilisateur et l'adresse
  du serveur, puis choisissez les agendas à ajouter. Quand Thunderbird demande le mot de passe, donnez le mot de passe
  d'application.
- **Contacts** : dans le carnet d'adresses, ajoutez un **carnet d'adresses CardDAV** avec votre nom d'utilisateur et
  l'adresse du serveur. Quand Thunderbird demande le mot de passe, donnez le mot de passe d'application.

## Reprendre vos agendas et contacts d'un autre service

Un fichier d'agenda (`.ics`) remplit un agenda, et un fichier de contacts (`.vcf`) remplit un carnet d'adresses. Google,
Nextcloud et la plupart des services savent exporter ces fichiers. Le nom de leurs menus change d'une version à l'autre.

### Exporter depuis Google

- **Google Agenda** : sur un ordinateur, ouvrez les paramètres de Google Agenda, puis **Importer et exporter** et
  **Exporter**. Google télécharge un fichier `.zip` qui contient un fichier `.ics` par agenda. Décompressez-le avant
  l'import.
- **Google Contacts** : cochez les contacts à exporter, ou aucun pour les exporter tous, cliquez sur **Exporter**, puis
  choisissez **vCard (pour Contacts iOS)**. Google télécharge un fichier `.vcf`.

### Exporter depuis Nextcloud

- **Agenda** : dans l'application Agenda, ouvrez le menu de l'agenda dans la liste de gauche et choisissez **Exporter**.
  Nextcloud télécharge un fichier `.ics`.
- **Contacts** : dans l'application Contacts, ouvrez les paramètres en bas de la liste, puis le menu du carnet
  d'adresses, et choisissez **Exporter** ou **Télécharger**. Nextcloud télécharge un fichier `.vcf`.

### Importer le fichier ici

1. Ouvrez l'écran **Agendas et contacts**.
2. Cliquez sur **Importer** sur la ligne de l'agenda ou du carnet d'adresses à remplir. Si quelqu'un partage avec vous un
   agenda et vous laisse le modifier, le bouton se trouve dans la liste **Partagés avec vous**.
3. Choisissez le fichier. Sous la ligne, Tidhold indique combien d'éléments il a ajoutés, combien il a remplacés et
   combien étaient déjà là à l'identique. Il liste aussi les éléments refusés, avec le motif de chaque refus, dans la
   limite des 20 premiers.

À quoi s'attendre :

- **Un élément déjà présent**, c'est-à-dire un événement ou une fiche de même identifiant (`UID`), est remplacé par la
  version du fichier et compté parmi les éléments remplacés. Si les deux versions sont identiques, rien n'est écrit et
  l'élément est compté comme inchangé : les appareils n'ont rien à récupérer de nouveau. Importer deux fois le même
  agenda n'ajoute donc rien en double.
- **Les fiches sans identifiant**, comme Google Contacts les exporte, en reçoivent un que Tidhold calcule à partir de
  leur contenu. Si vous importez de nouveau le même fichier, Tidhold les retrouve et n'ajoute rien en double. Une fiche
  modifiée entre-temps reçoit un autre identifiant. Elle s'ajoute alors à côté de l'ancienne, que vous supprimez vous-même.
  Une fiche qui apparaît deux fois dans le fichier n'est importée qu'une fois. Les événements sans identifiant sont
  refusés, comme le serait l'écriture d'un appareil.
- **Les éléments refusés** n'empêchent pas l'import des autres. Les fiches au format vCard 2.1, celui des anciens
  téléphones et de certains exports d'Outlook, sont refusées : exportez-les de nouveau en vCard 3.0 ou 4.0. Les entrées
  de journal sont refusées elles aussi, car un agenda ne les garde pas.
- **Limites** : par défaut, un fichier contient au plus 10 Mio et 10 000 éléments. L'administrateur peut changer ces deux
  valeurs. Chaque élément compte dans l'espace de stockage du propriétaire de l'agenda. Si cet espace ou l'agenda est
  plein, l'import s'arrête là. Les éléments déjà importés restent, et le compte rendu indique combien n'ont pas été
  importés.
- **Les appareils** reçoivent les éléments importés à leur prochaine synchronisation.

## Partager un agenda ou un carnet d'adresses

Sur l'écran **Agendas et contacts**, cliquez sur **Partager** sur la ligne d'un agenda ou d'un carnet d'adresses,
cherchez une personne ou un groupe, et donnez-lui **Peut consulter** ou **Peut modifier**. L'agenda apparaît avec les
autres dans ses applications, avec votre nom, et dans sa liste **Partagés avec vous**. Une personne qui ne peut que le
consulter ne peut rien y changer depuis un appareil. Pour arrêter le partage, cliquez sur **Retirer** à côté de son nom.

## À quoi s'attendre

- **Supprimer** un agenda ou un carnet d'adresses le retire de tous les appareils qui le synchronisent, et le place avec
  tout son contenu dans votre [corbeille](../screens/06-trash.fr.md). **Restaurer** le fait revenir avec ses
  événements ou ses contacts et ses partages. Les applications le téléchargent alors en entier à leur prochaine
  synchronisation. Il est supprimé définitivement quand la corbeille est vidée ou quand la durée de conservation
  s'achève, 30 jours par défaut.
- **Deux appareils qui modifient le même événement** avant de se synchroniser : le premier enregistré l'emporte. Si
  l'application envoie l'étiquette de la version qu'elle a lue, le serveur refuse la seconde modification, et
  l'application recharge alors l'événement.
- **Les événements répétés** sont envoyés en entier aux applications, qui calculent elles-mêmes chaque occurrence.
- **Un mauvais mot de passe d'application** compte comme un échec de connexion pour l'adresse de l'appareil, comme pour
  les fichiers.
- **Stockage** : les agendas et les contacts comptent dans votre espace de stockage, y compris ceux que vous partagez
  avec d'autres. Quand votre espace est plein, un appareil ne peut plus enregistrer de nouvel événement ni de nouvelle
  fiche tant que vous n'avez pas libéré de la place.
