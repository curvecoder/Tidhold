# Synchroniser agendas et contacts avec Tidhold

Tidhold conserve vos agendas, avec leurs événements et leurs tâches, ainsi que vos carnets d'adresses. Téléphones,
tablettes et ordinateurs les synchronisent en CalDAV pour les agendas et en CardDAV pour les contacts : ce sont les deux
normes que parlent la plupart des applications d'agenda et de contacts. Chaque appareil se connecte avec son propre mot
de passe d'application, créé pour les agendas et contacts, qui n'ouvre aucun de vos fichiers.

## Avant de commencer

- L'administrateur doit avoir activé WebDAV ainsi que les agendas et contacts. Dans ce cas, la barre latérale affiche un
  écran **Agendas et contacts**.
- Votre compte démarre avec un agenda et un carnet d'adresses, créés la première fois que vous ouvrez cet écran ou
  qu'un appareil se connecte. Vous pouvez en ajouter d'autres au même endroit.

## Créer un mot de passe d'application par appareil

1. Ouvrez la page de votre compte, en cliquant sur vos initiales en haut de l'écran puis sur **Mon compte**, et allez
   à la partie
   **Mots de passe d'application**.
2. Saisissez un nom qui désigne l'appareil, par exemple `Agenda téléphone`.
3. Dans **Ce qu'il ouvre**, choisissez **Mes agendas et contacts**.
4. Cliquez sur **Créer un mot de passe d'application** et copiez-le aussitôt : il ne s'affichera plus.

Ce mot de passe ouvre vos agendas et carnets d'adresses, ainsi que ceux partagés avec vous, mais aucun de vos fichiers.
À l'inverse, un mot de passe créé pour les fichiers n'ouvre aucun agenda. En cas de perte de l'appareil, cliquez sur
**Révoquer** en face de son mot de passe : les autres appareils continuent de fonctionner.

## Réglages à indiquer aux applications

| Réglage dans l'application | Valeur |
|----------------------------|--------|
| Adresse du serveur | `https://<votre domaine>/dav-principal/`, indiquée sur l'écran **Agendas et contacts** |
| Nom d'utilisateur | Votre nom d'utilisateur Tidhold, indiqué dans la même partie |
| Mot de passe | Le mot de passe d'application de cet appareil |

La plupart des applications acceptent aussi l'adresse seule du serveur, `https://<votre domaine>/`, et trouvent le
reste d'elles-mêmes. Si une application ne trouve aucun agenda de cette façon, donnez-lui l'adresse complète ci-dessus.

## Choisir une application

Ces applications sont développées par des tiers. Le projet Tidhold ne les développe pas et ne les recommande pas
officiellement. Le nom de leurs réglages varie selon l'application et sa version.

### DAVx5 sur Android

DAVx5 synchronise agendas, tâches et contacts avec les applications d'agenda et de contacts du téléphone.

1. Dans DAVx5, ajoutez un compte et choisissez la connexion avec une URL et un nom d'utilisateur.
2. Indiquez l'adresse du serveur, votre nom d'utilisateur et le mot de passe d'application.
3. Choisissez les agendas et carnets d'adresses à synchroniser.

Pour les tâches, il vous faut une application de tâches compatible avec DAVx5, par exemple jtx Board, Tasks.org ou
OpenTasks.

### iPhone, iPad et Mac

Sur iPhone et iPad, ajoutez un compte dans les réglages de l'app Calendrier, touchez **Autre**, puis
**Ajouter un compte CalDAV**. Pour les contacts, faites de même dans les réglages de l'app Contacts et touchez
**Ajouter un compte CardDAV**. Sur Mac, ouvrez **Comptes Internet** dans les Réglages Système, cliquez sur
**Ajouter un autre compte**, puis sur **Compte CalDAV** ou **Compte CardDAV**. L'emplacement de ces réglages change
selon la version d'iOS et de macOS.

Dans chaque cas, indiquez l'adresse du serveur, votre nom d'utilisateur et le mot de passe d'application. Si l'appareil
demande un type de compte, choisissez le type manuel et donnez l'adresse complète du serveur.

### Thunderbird

- **Agendas** : dans l'agenda, créez un nouvel agenda **Sur le réseau**. Indiquez votre nom d'utilisateur et l'adresse
  du serveur, puis choisissez les agendas à ajouter. Quand Thunderbird demande le mot de passe, donnez le mot de passe
  d'application.
- **Contacts** : dans le carnet d'adresses, ajoutez un **carnet d'adresses CardDAV** avec votre nom d'utilisateur et
  l'adresse du serveur, puis le mot de passe d'application quand Thunderbird le demande.

## Partager un agenda ou un carnet d'adresses

Sur l'écran **Agendas et contacts**, cliquez sur **Partager** sur la ligne d'un agenda ou d'un carnet d'adresses,
cherchez une personne ou un groupe, et accordez-lui **Peut consulter** ou **Peut modifier**. L'agenda apparaît avec les
autres dans ses applications, suivi de votre nom, ainsi que dans sa liste **Partagés avec vous**. Une personne qui peut
seulement consulter ne peut rien y modifier depuis un appareil. Pour arrêter le partage, cliquez sur **Retirer** en
face de son nom.

## À quoi s'attendre

- **Supprimer** un agenda ou un carnet d'adresses le retire de tous les appareils qui le synchronisent, et le place
  avec tout son contenu dans votre [corbeille](../screens/06-trash.fr.md). **Restaurer** le fait revenir avec ses
  événements ou ses contacts et ses partages. Les applications le téléchargent alors en entier à leur prochaine
  synchronisation. Il disparaît définitivement quand vous videz la corbeille ou à la fin de la durée de conservation,
  30 jours par défaut.
- **Deux appareils modifient le même événement** avant de se synchroniser : le premier enregistré l'emporte. Le serveur
  refuse la seconde modification quand l'application envoie l'étiquette de la version qu'elle a lue. L'application
  recharge alors l'événement.
- **Les événements répétés** sont envoyés en entier aux applications, qui calculent elles-mêmes chaque occurrence.
- **Un mauvais mot de passe d'application** compte comme une connexion ratée pour l'adresse de l'appareil, comme pour
  les fichiers.
- **Stockage** : les agendas et contacts comptent dans votre espace de stockage, y compris ceux que vous partagez.
  Quand votre espace est plein, un appareil ne peut plus enregistrer de nouvel événement ni de nouvelle fiche tant que
  vous n'avez pas libéré de la place.
