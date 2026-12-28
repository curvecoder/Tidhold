# Synchroniser agendas et contacts avec Tidhold

[Documentation](../README.fr.md) · [English version](calendars-and-contacts.md)

Tidhold garde vos agendas, avec leurs événements et leurs tâches, et vos carnets d'adresses. Vous les retrouvez dans les
applications habituelles de votre téléphone, de votre tablette et de votre ordinateur. La plupart comprennent en effet
les deux normes que Tidhold utilise : CalDAV pour les agendas et CardDAV pour les contacts.

Chaque appareil se connecte avec son propre mot de passe d'application. Ce mot de passe ouvre vos agendas et vos
contacts, mais aucun de vos fichiers.

## Avant de commencer

- Vérifiez que l'écran **Agendas et contacts** apparaît dans la barre latérale. Sinon, demandez à l'administrateur
  d'activer WebDAV, ainsi que les agendas et les contacts.
- Vous n'avez rien à créer pour commencer. Tidhold prépare un agenda et un carnet d'adresses la première fois que vous
  ouvrez cet écran, ou qu'un appareil se connecte. Vous pouvez ensuite en ajouter d'autres.

## Créer un mot de passe d'application par appareil

1. Cliquez sur vos initiales, en haut de l'écran, puis sur **Mon compte**. Allez à la partie
   **Mots de passe d'application**.
2. Donnez un nom qui rappelle l'appareil, par exemple `Agenda téléphone`.
3. Dans **Ce qu'il ouvre**, choisissez **Mes agendas et contacts**.
4. Cliquez sur **Créer un mot de passe d'application** et copiez-le tout de suite : vous ne le reverrez pas.

Ce mot de passe ouvre vos agendas et vos carnets d'adresses, ainsi que ceux que l'on partage avec vous. Un mot de passe
créé pour les fichiers, lui, n'ouvre aucun agenda. Si vous perdez l'appareil, cliquez sur **Révoquer** en face de son
mot de passe. Vos autres appareils continuent de fonctionner.

## Réglages à indiquer aux applications

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav-principal/`, affichée sur l'écran **Agendas et contacts** |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, affiché au même endroit |
| Mot de passe | Le mot de passe d'application de cet appareil |

Souvent, l'adresse `https://<votre domaine>/` suffit et l'application trouve le reste toute seule. Si elle ne trouve
aucun agenda, donnez-lui l'adresse complète du tableau.

## Choisir une application

Ces applications ne viennent pas du projet Tidhold, qui n'en recommande aucune en particulier. Le nom de leurs réglages
peut changer d'une version à l'autre.

### DAVx5 sur Android

Avec DAVx5, vos agendas, vos tâches et vos contacts apparaissent dans les applications du téléphone.

1. Dans DAVx5, ajoutez un compte et choisissez la connexion par URL et nom d'utilisateur.
2. Saisissez l'adresse du serveur, votre nom d'utilisateur et le mot de passe d'application.
3. Choisissez les agendas et les carnets d'adresses à synchroniser.

Pour les tâches, il vous faut aussi une application qui fonctionne avec DAVx5, comme jtx Board, Tasks.org ou OpenTasks.

### iPhone, iPad et Mac

L'emplacement des réglages change selon la version d'iOS et de macOS. Voici où les chercher :

- Pour les agendas, sur un iPhone ou un iPad, ouvrez les réglages de l'app Calendrier et ajoutez un compte. Touchez
  **Autre**, puis **Ajouter un compte CalDAV**.
- Pour les contacts, faites de même dans les réglages de l'app Contacts, et touchez **Ajouter un compte CardDAV**.
- Sur un Mac, ouvrez **Comptes Internet** dans les Réglages Système. Cliquez sur **Ajouter un autre compte**, puis sur
  **Compte CalDAV** ou **Compte CardDAV**.

Saisissez ensuite l'adresse du serveur, votre nom d'utilisateur et le mot de passe d'application. Si l'appareil vous
demande un type de compte, choisissez le type manuel et donnez l'adresse complète du serveur.

### Thunderbird

- **Agendas** : créez un nouvel agenda et choisissez **Sur le réseau**. Saisissez votre nom d'utilisateur et l'adresse
  du serveur, puis choisissez les agendas à ajouter.
- **Contacts** : dans le carnet d'adresses, ajoutez un **carnet d'adresses CardDAV**. Saisissez votre nom d'utilisateur
  et l'adresse du serveur.

Dans les deux cas, quand Thunderbird demande un mot de passe, donnez le mot de passe d'application.

## Reprendre vos agendas et contacts d'un autre service

Google, Nextcloud et la plupart des services savent exporter vos données dans un fichier. Il vous faut un fichier `.ics`
pour remplir un agenda, et un fichier `.vcf` pour remplir un carnet d'adresses. Le nom des menus peut changer d'une
version à l'autre.

### Exporter depuis Google

- **Google Agenda** : sur un ordinateur, ouvrez les paramètres de Google Agenda, puis **Importer et exporter** et
  **Exporter**. Vous recevez un fichier `.zip`. Décompressez-le avant l'import : il contient un fichier `.ics` par
  agenda.
- **Google Contacts** : cochez les contacts à exporter, ou n'en cochez aucun pour les prendre tous. Cliquez sur
  **Exporter**, puis choisissez **vCard (pour Contacts iOS)**. Vous recevez un fichier `.vcf`.

### Exporter depuis Nextcloud

- **Agenda** : dans l'application Agenda, ouvrez le menu de l'agenda dans la liste de gauche et choisissez **Exporter**.
  Vous recevez un fichier `.ics`.
- **Contacts** : dans l'application Contacts, ouvrez les paramètres en bas de la liste, puis le menu du carnet
  d'adresses. Choisissez **Exporter** ou **Télécharger**. Vous recevez un fichier `.vcf`.

### Importer le fichier ici

1. Ouvrez l'écran **Agendas et contacts**.
2. Cliquez sur **Importer** à côté de l'agenda ou du carnet d'adresses à remplir. Vous pouvez aussi remplir un agenda
   que l'on partage avec vous, si vous avez le droit de le modifier. Il se trouve dans la liste **Partagés avec vous**.
3. Choisissez le fichier.

Tidhold affiche le résultat sous la ligne : combien d'éléments il a ajoutés, combien il en a remplacés, et combien
étaient déjà là à l'identique. Il vous dit aussi pourquoi il en a refusé certains, en détaillant les 20 premiers.

Quelques précisions :

- **Un élément déjà présent** est remplacé par celui du fichier. Tidhold le reconnaît à son identifiant (`UID`). Si les
  deux sont identiques, il ne change rien, et vos appareils n'ont rien à télécharger de nouveau. Vous pouvez donc
  importer deux fois le même agenda sans créer de doublons.
- **Les fiches sans identifiant**, comme celles de Google Contacts, en reçoivent un, calculé à partir de leur contenu.
  Importer de nouveau le même fichier ne crée donc pas de doublons non plus, et une fiche présente deux fois dans le
  fichier n'est ajoutée qu'une fois. Mais si une fiche a changé dans le nouveau fichier, elle s'ajoute à côté de
  l'ancienne, que vous devez supprimer vous-même. Quant aux événements sans identifiant, Tidhold les refuse, comme il
  les refuserait d'un appareil.
- **Les éléments refusés** n'empêchent pas l'import des autres. Tidhold n'accepte pas les fiches au format vCard 2.1,
  celui des anciens téléphones et de certains exports d'Outlook. Exportez-les de nouveau en vCard 3.0 ou 4.0. Il refuse
  aussi les entrées de journal, car un agenda ne les garde pas.
- **Limites** : un fichier peut contenir jusqu'à 10 Mio et 10 000 éléments, sauf si l'administrateur a choisi d'autres
  valeurs. Ce que vous importez occupe l'espace de stockage du propriétaire de l'agenda. Si cet espace ou l'agenda est
  plein, l'import s'arrête. Ce qui est déjà importé reste, et Tidhold vous dit combien d'éléments manquent.
- **Les appareils** reçoivent les éléments importés à leur prochaine synchronisation.

## Partager un agenda ou un carnet d'adresses

1. Sur l'écran **Agendas et contacts**, cliquez sur **Partager** à côté d'un agenda ou d'un carnet d'adresses.
2. Cochez les personnes ou les groupes, choisissez **Peut consulter** ou **Peut modifier**, puis cliquez sur
   **Donner accès**.

La personne le trouve dans ses applications, avec votre nom, et sur son écran **Agendas et contacts**, dans la liste
**Partagés avec vous**. Si elle peut seulement le consulter, elle ne peut rien y changer depuis ses appareils. Pour
arrêter le partage, cliquez sur **Retirer** à côté de son nom.

## À quoi s'attendre

- **Supprimer** un agenda ou un carnet d'adresses le fait disparaître de tous les appareils qui le synchronisent. Il va
  dans votre [corbeille](../screens/06-trash.fr.md) avec tout son contenu. Il y reste 30 jours par défaut, sauf si vous
  videz la corbeille avant. D'ici là, cliquez sur **Restaurer** pour le faire revenir avec ses événements ou ses
  contacts, et ses partages. Vos applications le téléchargent alors de nouveau en entier.
- **Deux appareils qui modifient le même événement** avant de se synchroniser : c'est la première modification
  enregistrée qui compte. Le serveur refuse l'autre, si l'application lui indique de quelle version elle est partie.
  Elle recharge alors l'événement.
- **Les événements répétés** sont envoyés en entier aux applications, qui calculent elles-mêmes chaque date.
- **Un mauvais mot de passe d'application** compte comme un échec de connexion pour l'adresse de l'appareil, comme pour
  les fichiers.
- **Stockage** : vos agendas et vos contacts occupent votre espace de stockage, même ceux que vous partagez. Quand il
  est plein, vos appareils ne peuvent plus ajouter d'événement ni de fiche tant que vous n'avez pas fait de la place.
