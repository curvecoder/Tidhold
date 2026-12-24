# Guide utilisateur

[Documentation](README.fr.md) · [English version](user-guide.md)

Tidhold range les fichiers d'une famille sur un serveur que vous hébergez chez vous ou que vous louez. Chacun a son
compte et son dossier personnel, peut partager un dossier avec les autres, envoyer un lien à quelqu'un qui n'a pas
de compte, et discuter avec eux.

Ce guide présente l'usage de Tidhold au quotidien. Pour installer et gérer le serveur, voir
[Installer, mettre à jour et revenir en arrière](operations/installation.fr.md).

Les captures d'écran montrent une famille fictive, les Martin, et des fichiers d'exemple. Vos écrans montrent vos
propres fichiers. Certaines valeurs, comme la durée de conservation de la corbeille, peuvent aussi différer si votre
administrateur les a changées.

## Se repérer

- **Barre latérale :** à gauche, les rubriques de Tidhold, regroupées. **Mes fichiers**, **Partagés**, **Liens publics** et
  **Corbeille** viennent en premier. Sous **Communication** se trouvent **Discussion**, **Activité** et **Agendas et contacts**,
  chacune avec le nombre d'éléments non lus quand il y en a. Les administrateurs voient en plus **Administration**,
  sous **Serveur**. En bas de la barre, la jauge indique l'espace que vous utilisez, et votre limite si vous en avez
  une.
- **Barre du haut :** le champ **Rechercher**, et le bouton rond à vos initiales. Il ouvre le menu du compte :
  **Mon compte**, **Agendas et contacts**, **Administration** pour les administrateurs, et **Se déconnecter**.
- **Nouveau :** dans un dossier, ce bouton ouvre un menu pour créer un dossier, ou pour envoyer des fichiers ou un
  dossier entier.
- **Sur un téléphone :** la barre latérale est masquée. Le bouton de menu, en haut à gauche, l'ouvre par-dessus la
  page. Elle se referme dès que vous choisissez une rubrique. La cloche, à côté du champ de recherche, ouvre
  l'[Activité](screens/12-activity.fr.md).

## Pour commencer

Comptez une dizaine de minutes. Il vous faut seulement le lien d'invitation que votre administrateur vous a envoyé.

1. **Choisissez votre mot de passe.** Ouvrez le lien d'invitation : votre nom d'utilisateur s'affiche. Saisissez deux
   fois un mot de passe d'au moins 12 caractères, puis cliquez sur **Enregistrer le mot de passe**. Une phrase facile
   à retenir fait un bon mot de passe. Tidhold refuse votre nom d'utilisateur et les mots de passe les plus courants
   dans les fuites de données, comme `qwertyuiop123`. Si le vôtre est refusé, choisissez-en un autre.
2. **Connectez-vous.** Sur la même page, cliquez sur **connecter**. Saisissez votre nom d'utilisateur et votre mot de
   passe, puis cliquez sur **Se connecter**. Voir [Connexion](screens/01-sign-in.fr.md).
3. **Protégez votre compte.** Cliquez sur vos initiales, en haut à droite, puis sur **Mon compte**, pour ouvrir
   [votre compte](screens/14-account.fr.md).
   Dans la partie **Clés d'accès**, donnez un nom à votre appareil, par exemple `Téléphone`. Saisissez votre mot de
   passe, puis cliquez sur **Ajouter une clé d'accès**. Votre téléphone ou votre ordinateur vous demande alors votre
   empreinte, votre visage ou votre code. Désormais, le bouton **Se connecter avec une clé d'accès** vous suffit pour
   vous connecter.
4. **Créez un dossier.** Dans la barre latérale, cliquez sur **Mes fichiers**, puis sur **Nouveau** et
   **Nouveau dossier**. Saisissez `Photos 2026` dans **Nom du dossier**, puis cliquez sur **Créer un dossier**.
   Cliquez sur le nouveau dossier pour l'ouvrir. Voir [Fichiers](screens/02-files.fr.md).
5. **Ajoutez des fichiers.** Cliquez sur **Nouveau**, puis sur **Envoyer des fichiers**, et choisissez quelques
   photos. Vous pouvez aussi les faire glisser sur la liste. Le [panneau des envois](screens/04-uploads.fr.md) affiche
   la progression. Cliquez ensuite sur **Galerie** pour voir vos photos en miniatures.
6. **Partagez le dossier.** Revenez à **Accueil**, dans le chemin affiché en haut de la liste. Sur la ligne
   `Photos 2026`, cliquez sur le bouton **Partager avec des personnes**. Saisissez le prénom d'un proche, cliquez sur
   **Rechercher**, puis choisissez-le. Laissez **Peut consulter** et cliquez sur **Donner accès**. Voir
   [Partager un dossier](screens/08-share-panel.fr.md).
7. **Installez l'application sur votre téléphone.** Ouvrez Tidhold dans le navigateur du téléphone et
   connectez-vous. Ouvrez la page de votre compte et suivez les indications de la partie
   **Application sur cet appareil**. Voir [Téléphone et application installable](screens/15-phone-app.fr.md).

## Comment faire

### Fichiers

- **Envoyer des photos depuis un téléphone :** ouvrez un dossier, touchez **Nouveau**, puis **Envoyer des photos**.
  Votre galerie de photos s'ouvre. Voir [Téléphone et application installable](screens/15-phone-app.fr.md).
- **Sauvegarder automatiquement les photos d'un téléphone :** il vous faut une application WebDAV et un mot de passe
  d'application. La marche à suivre est dans
  [Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md).
- **Écouter de la musique :** cliquez sur un morceau, ou sur **Écouter le dossier à partir d'ici** sur la ligne d'un
  fichier. La musique continue pendant que vous naviguez dans Tidhold. Voir
  [Lecteur de musique](screens/03-gallery-and-viewer.fr.md#lecteur-de-musique).
- **Télécharger un dossier entier :** dans le dossier, cliquez sur **Télécharger ce dossier**. Depuis le dossier
  parent, vous pouvez aussi cliquer sur **Télécharger en .zip** sur sa ligne.
- **Retrouver un fichier :** saisissez une partie de son nom dans le champ **Rechercher**, en haut de l'écran. Voir
  [Recherche](screens/07-search.fr.md).
- **Récupérer un fichier supprimé :** ouvrez la **Corbeille** et cliquez sur **Restaurer**. Voir
  [Corbeille](screens/06-trash.fr.md).
- **Revenir à une version précédente d'un fichier :** cliquez sur **Versions** sur la ligne du fichier, puis sur
  **Restaurer**. Voir [Versions](screens/05-versions.fr.md).
- **Accéder à vos fichiers depuis l'explorateur de votre ordinateur :** créez un mot de passe d'application sur la page
  de votre compte. Ajoutez ensuite un lecteur réseau sur votre ordinateur avec l'adresse WebDAV indiquée. Voir
  [Ouvrir et enregistrer des documents Office](guides/office-documents.fr.md).
- **Modifier un fichier texte ou Markdown dans le navigateur :** cliquez sur **Modifier** sur la ligne du fichier. Voir
  [Modifier un fichier texte](screens/02-files.fr.md#modifier-un-fichier-texte).
- **Garder une base KeePass sur tous vos appareils :** créez un mot de passe d'application par appareil, limité au
  dossier de la base. Voir [Synchroniser une base KeePass](guides/keepass.fr.md).
- **Synchroniser vos agendas et contacts avec un téléphone ou un ordinateur :** créez un mot de passe d'application pour
  les agendas et contacts, puis indiquez l'adresse affichée sur l'écran **Agendas et contacts** de la barre latérale.
  Voir [Synchroniser agendas et contacts](guides/calendars-and-contacts.fr.md).
- **Reprendre vos agendas et contacts de Google ou de Nextcloud :** exportez-les depuis ce service, puis cliquez sur
  **Importer** sur l'écran **Agendas et contacts**. Voir
  [Reprendre vos agendas et contacts d'un autre service](guides/calendars-and-contacts.fr.md#reprendre-vos-agendas-et-contacts-dun-autre-service).

### Partage

- **Partager un dossier avec toute la famille :** partagez-le avec un groupe, par exemple `Famille Martin`. Les
  personnes ajoutées plus tard au groupe y auront accès elles aussi. Voir
  [Partager un dossier](screens/08-share-panel.fr.md).
- **Envoyer des fichiers à une personne sans compte :** créez un [lien public](screens/10-public-links.fr.md). Il
  expire à la date choisie, et vous pouvez le protéger par un mot de passe.
- **Recevoir des fichiers d'invités :** créez un [lien de dépôt](screens/11-drop-links.fr.md) sur un dossier. Vos
  invités peuvent y déposer des fichiers, sans voir ceux qui s'y trouvent déjà.
- **Voir tout ce que vous partagez :** ouvrez **Partagés**. Voir [Partagés](screens/09-shared.fr.md).
- **Voir, prolonger ou désactiver vos liens :** ouvrez **Liens publics** dans la barre latérale. **Prolonger** donne une
  nouvelle date d'expiration à un lien, **Supprimer** le désactive aussitôt. Le bouton **Révoquer** du panneau du lien le
  désactive aussi. Voir [Page des liens publics](screens/24-public-links-page.fr.md).
- **Être prévenu quand quelqu'un ajoute des fichiers :** consultez **Activité**. Vous pouvez aussi recevoir un résumé
  par e-mail ou par ntfy, à activer sur la page de votre compte. Voir [Activité](screens/12-activity.fr.md).
- **Discuter en famille :** ouvrez **Discussion**, cliquez sur **Nouvelle discussion** et cochez les personnes à qui
  vous voulez écrire. Voir [Discussion](screens/13-chat.fr.md).
- **Inviter quelqu'un dans une discussion de groupe, ou la quitter :** utilisez les boutons **Inviter** et
  **Quitter**, au-dessus des messages. Si vous quittez une discussion par erreur, elle reste disponible dans
  **Discussions quittées** : cliquez sur **Revenir** pour la rejoindre.

### Compte

- **Changer de langue :** choisissez-la dans la partie **Langue** de votre compte. Le changement vaut pour tous vos
  appareils.
- **Changer de mot de passe :** sur la page de votre compte, dans la partie **Mot de passe**. Vos autres appareils
  seront déconnectés, et vos mots de passe d'application et jetons d'API cesseront de fonctionner. Recréez-en pour les
  appareils et les scripts que vous utilisez encore.
- **Déconnecter un téléphone perdu :** cliquez sur **Se déconnecter partout** sur la page de votre compte. Vos mots de
  passe d'application et jetons d'API sont supprimés eux aussi : recréez-en pour vos autres appareils.
- **Mot de passe oublié :** demandez à votre administrateur de vous envoyer un lien de réinitialisation.
- **Ne pas montrer que vous êtes en ligne :** cochez **Masquer ma présence** sur la page de votre compte.
- **Recevoir des notifications sur votre téléphone :** sur la page de votre compte, dans **Notifications sur cet
  appareil**, cliquez sur **Activer les notifications**, puis acceptez quand le navigateur vous le demande. Faites-le sur
  chaque téléphone ou ordinateur qui doit les recevoir, et décochez ce dont vous ne voulez pas être prévenu. Sur iPhone
  ou iPad, ajoutez d'abord Tidhold à l'écran d'accueil et ouvrez-le depuis l'icône. Cette partie n'apparaît que si votre
  administrateur a activé les notifications. Se déconnecter les désactive sur cet appareil. **Se déconnecter partout** ou
  un nouveau mot de passe les désactive sur tous vos appareils.

### Administration

Cette partie concerne les administrateurs. Pour ouvrir l'administration, connectez-vous avec une clé d'accès ou une
application d'authentification.

- **Ajouter un membre de la famille :** dans **Administration** > **Utilisateurs**, saisissez un nom d'utilisateur et
  cliquez sur **Créer et obtenir un lien d'invitation**. Envoyez ensuite ce lien à la personne. Voir
  [Administration : utilisateurs](screens/16-admin-users.fr.md).
- **Réinitialiser un mot de passe, limiter l'espace de stockage, désactiver ou supprimer un compte :** cliquez sur
  l'utilisateur pour ouvrir le [panneau de détails](screens/17-user-details.fr.md). Il doit toujours rester un
  administrateur actif : le dernier ne peut être ni désactivé ni supprimé, et il garde son rôle.
- **Créer un groupe :** dans **Administration** > **Groupes**. Voir
  [Administration : groupes](screens/18-groups.fr.md).
- **Ajouter un disque :** dans **Administration** > **Stockage**. Vous pouvez ensuite y déplacer des dossiers
  personnels. Voir [Administration : stockage](screens/19-storage.fr.md).
- **Bloquer une adresse :** dans **Administration** > **Réseaux bloqués**. Voir
  [Administration : réseaux bloqués](screens/20-blocked-networks.fr.md).
- **N'accepter que certains réseaux :** dans **Administration** > **Réseaux autorisés**. Voir
  [Administration : réseaux autorisés](screens/21-allowed-networks.fr.md).
- **Choisir qui apparaît dans la discussion :** dans **Administration** > **Réglages**, réglez
  `Tidhold:Chat:Directory` sur `Everyone` pour lister tous les comptes, ou sur `SharedGroups` pour ne lister que les
  personnes qui partagent un groupe avec le lecteur.
- **Modifier un réglage :** dans **Administration** > **Réglages**. Voir
  [Administration : réglages](screens/22-settings.fr.md) et la [référence de la configuration](configuration.fr.md).
- **Vérifier l'état du serveur :** dans **Administration** > **Diagnostic**. Voir
  [Administration : diagnostic](screens/23-diagnostics.fr.md).

## Écrans

| Écran | À quoi il sert |
|---|---|
| [Connexion](screens/01-sign-in.fr.md) | Ouvrir une session, premier mot de passe, seconde étape. |
| [Fichiers](screens/02-files.fr.md) | Parcourir, créer, envoyer, renommer, déplacer et supprimer. |
| [Galerie et visionneuse](screens/03-gallery-and-viewer.fr.md) | Miniatures, photos, vidéos et lecteur de musique. |
| [Envois](screens/04-uploads.fr.md) | Suivre les fichiers en cours d'envoi, remplacer un fichier. |
| [Versions](screens/05-versions.fr.md) | Contenus antérieurs d'un fichier. |
| [Corbeille](screens/06-trash.fr.md) | Restaurer ou supprimer définitivement. |
| [Recherche](screens/07-search.fr.md) | Trouver des fichiers et des dossiers par leur nom. |
| [Partager un dossier](screens/08-share-panel.fr.md) | Donner à d'autres comptes l'accès à un dossier. |
| [Partagés](screens/09-shared.fr.md) | Ce que vous partagez et ce qui est partagé avec vous. |
| [Liens publics](screens/10-public-links.fr.md) | Liens pour les personnes sans compte. |
| [Liens de dépôt](screens/11-drop-links.fr.md) | Recevoir des fichiers de personnes sans compte. |
| [Page des liens publics](screens/24-public-links-page.fr.md) | Tous les liens de votre compte, à prolonger ou à supprimer depuis un même endroit. |
| [Activité](screens/12-activity.fr.md) | Ce qui s'est passé dans vos dossiers et liens partagés. |
| [Discussion](screens/13-chat.fr.md) | Conversations entre comptes. |
| [Votre compte](screens/14-account.fr.md) | Langue, mot de passe, seconds facteurs, notifications, mots de passe d'application. |
| [Téléphone et application installable](screens/15-phone-app.fr.md) | Tidhold sur un téléphone, sur l'écran d'accueil. |
| [Administration : utilisateurs](screens/16-admin-users.fr.md) | Créer des comptes et suivre leur statut. |
| [Administration : détails d'un utilisateur](screens/17-user-details.fr.md) | Rôle, lien de réinitialisation, limites, seconds facteurs, désactivation, suppression. |
| [Administration : groupes](screens/18-groups.fr.md) | Groupes et leurs membres. |
| [Administration : stockage](screens/19-storage.fr.md) | Disques et déplacement des dossiers personnels. |
| [Administration : réseaux bloqués](screens/20-blocked-networks.fr.md) | Refuser les requêtes d'une adresse. |
| [Administration : réseaux autorisés](screens/21-allowed-networks.fr.md) | Choisir les réseaux depuis lesquels Tidhold répond. |
| [Administration : réglages](screens/22-settings.fr.md) | Changer les réglages sans modifier le fichier de réglages. |
| [Administration : diagnostic](screens/23-diagnostics.fr.md) | État du serveur et alertes. |

## Limites par défaut

Voici les valeurs appliquées tant que votre administrateur ne les a pas modifiées. Chacune correspond à un réglage,
décrit dans la [référence de la configuration](configuration.fr.md).

| Quoi | Défaut | Réglage |
|---|---|---|
| Mot de passe le plus court | 12 caractères | [`Tidhold:Accounts:PasswordMinimumLength`](configuration.fr.md#comptes) |
| Session sans aucune requête | 14 jours | [`Tidhold:Accounts:SessionLifetime`](configuration.fr.md#comptes) |
| Lien d'invitation | 7 jours | [`Tidhold:Accounts:InvitationLifetime`](configuration.fr.md#comptes) |
| Lien de réinitialisation du mot de passe | 1 jour | [`Tidhold:Accounts:ResetLinkLifetime`](configuration.fr.md#comptes) |
| Refus des mots de passe divulgués | oui | [`Tidhold:Passwords:RefuseLeakedPasswords`](configuration.fr.md#mots-de-passe) |
| Plus gros fichier envoyé | 10 Gio | [`Tidhold:Files:MaximumUploadBytes`](configuration.fr.md#fichiers) |
| Jours dans la corbeille | 30 | [`Tidhold:Trash:RetentionDays`](configuration.fr.md#corbeille) |
| Jours de conservation d'une version | 30 | [`Tidhold:Versions:RetentionDays`](configuration.fr.md#versions) |
| Versions par fichier | 10 | [`Tidhold:Versions:MaximumPerFile`](configuration.fr.md#versions) |
| Limite de stockage d'un compte | aucune | [`Tidhold:Quotas:DefaultBytes`](configuration.fr.md#quotas) |
| Expiration proposée pour un lien | 7 jours | [`Tidhold:PublicLinks:DefaultLifetime`](configuration.fr.md#liens-publics) |
| Durée de vie maximale d'un lien | 90 jours | [`Tidhold:PublicLinks:MaximumLifetime`](configuration.fr.md#liens-publics) |
| Total que reçoit un lien de dépôt | 10 240 Mo | [`Tidhold:PublicLinks:MaximumDropMegabytes`](configuration.fr.md#liens-publics) |
| Résultats de recherche | 200 | [`Tidhold:Search:MaximumResults`](configuration.fr.md#recherche) |
| Jours de conservation d'une entrée d'activité | 90 | [`Tidhold:Activity:RetentionDays`](configuration.fr.md#activité) |
| Caractères d'un message de discussion | 4 000 | [`Tidhold:Chat:MessageMaximumLength`](configuration.fr.md#discussion) |
| Jours de conservation d'un message de discussion | sans limite | [`Tidhold:Chat:RetentionDays`](configuration.fr.md#discussion) |
| Mots de passe d'application par compte | 20 | [`Tidhold:Dav:MaximumAppPasswords`](configuration.fr.md#webdav) |

## Captures d'écran

Les captures sont produites par le test `DocumentationScreenshotTests`. Il démarre un serveur, y installe la famille
Martin, puis photographie chaque écran en anglais et en français. Comme il remplace les images du dépôt, il ne fait pas
partie des contrôles habituels. Lancez-le après chaque modification de l'interface :

```powershell
dotnet test --project tests/Tidhold.Tests.E2E --filter-class Tidhold.Tests.E2E.DocumentationScreenshotTests
```

Les images sont enregistrées dans `docs/images/screens`. Les copies dont le nom finit par `-annotated` portent les
numéros de repère.
