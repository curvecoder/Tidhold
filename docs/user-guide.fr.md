# Guide utilisateur

[Documentation](README.fr.md) · [English version](user-guide.md)

Tidhold garde les fichiers d'une famille sur un serveur que vous faites tourner chez vous ou que vous louez. Chacun a
un compte et un dossier personnel, peut partager des dossiers avec les autres, envoyer des liens à des personnes sans
compte et discuter. Ce guide explique comment s'en servir. L'installation et l'exploitation du serveur sont décrites
dans [Installer, mettre à jour et revenir en arrière](operations/installation.fr.md).

Les captures montrent une famille, les Martin, avec des fichiers d'exemple. Vos écrans montrent vos propres fichiers,
et certaines valeurs, comme la durée de conservation de la corbeille, peuvent différer si votre administrateur les a
changées.

## Pour commencer

Ce parcours court prend une dizaine de minutes. Il vous faut le lien d'invitation qu'un administrateur vous a envoyé.

1. **Choisissez votre mot de passe.** Ouvrez le lien d'invitation. La page affiche votre nom d'utilisateur. Tapez deux
   fois un mot de passe d'au moins 12 caractères, puis sélectionnez **Enregistrer le mot de passe**. Une phrase dont
   vous vous souvenez fait un bon mot de passe. Tidhold refuse votre nom d'utilisateur et les mots de passe qu'on
   retrouve le plus souvent dans les fuites, comme `qwertyuiop123`. Dans ce cas, choisissez-en un autre.
2. **Connectez-vous.** Sur la même page, sélectionnez **connecter**, tapez votre nom d'utilisateur et votre mot de
   passe, puis **Se connecter**. Voir [Connexion](screens/01-sign-in.fr.md).
3. **Protégez votre compte.** Sélectionnez votre nom en haut à droite pour ouvrir
   [votre compte](screens/14-account.fr.md). Sous **Clés d'accès**, donnez un nom tel que `Téléphone`, tapez votre
   mot de passe et sélectionnez **Ajouter une clé d'accès**. Votre téléphone ou votre ordinateur demande votre
   empreinte, votre visage ou votre code PIN. Ensuite, **Se connecter avec une clé d'accès** suffit.
4. **Créez un dossier.** Sélectionnez **Fichiers** dans le menu. Tapez `Photos 2026` dans **Nom du dossier** et
   sélectionnez **Créer un dossier**. Sélectionnez le nouveau dossier pour l'ouvrir. Voir
   [Fichiers](screens/02-files.fr.md).
5. **Ajoutez des fichiers.** Sélectionnez **Envoyer des fichiers** et choisissez quelques photos, ou glissez-les sur la
   liste. Le [panneau des envois](screens/04-uploads.fr.md) montre la progression. Sélectionnez **Galerie** pour les
   voir en miniatures.
6. **Partagez le dossier.** Revenez à **Accueil** dans le chemin du dossier. Sur la ligne de `Photos 2026`,
   sélectionnez le bouton **Partager avec des personnes**. Tapez le prénom d'un membre de la famille, sélectionnez
   **Rechercher**, choisissez-le, gardez **Peut consulter** et sélectionnez **Donner accès**. Voir
   [Partager un dossier](screens/08-share-panel.fr.md).
7. **Installez l'application sur votre téléphone.** Ouvrez Tidhold dans le navigateur du téléphone, connectez-vous,
   ouvrez la page de votre compte et suivez **Application sur cet appareil**. Voir
   [Téléphone et application installable](screens/15-phone-app.fr.md).

## Comment faire

### Fichiers

- **Envoyer des photos depuis un téléphone :** dans un dossier, sélectionnez **Envoyer des photos**. Cela ouvre la
  photothèque. Voir [Téléphone et application installable](screens/15-phone-app.fr.md).
- **Sauvegarder seul les photos d'un téléphone :** utilisez une application WebDAV et un mot de passe d'application,
  comme décrit dans [Sauvegarder les photos d'un téléphone](guides/photo-backup.fr.md).
- **Écouter de la musique :** sélectionnez un fichier de musique, ou **Écouter le dossier à partir d'ici** sur sa ligne.
  La musique continue quand vous changez de page. Voir [Lecteur de musique](screens/03-gallery-and-viewer.fr.md#lecteur-de-musique).
- **Télécharger un dossier entier :** sélectionnez **Télécharger ce dossier** à l'intérieur du dossier, ou
  **Télécharger en .zip** sur sa ligne.
- **Retrouver un fichier :** tapez une partie de son nom dans **Rechercher** en haut de l'écran. Voir
  [Recherche](screens/07-search.fr.md).
- **Récupérer un fichier supprimé :** ouvrez **Corbeille** et sélectionnez **Restaurer**. Voir
  [Corbeille](screens/06-trash.fr.md).
- **Récupérer un contenu antérieur d'un fichier :** sélectionnez **Versions** sur sa ligne, puis **Restaurer**. Voir
  [Versions](screens/05-versions.fr.md).
- **Ouvrir vos fichiers depuis un ordinateur comme un lecteur réseau :** créez un mot de passe d'application sur la page
  de votre compte et donnez à votre ordinateur l'adresse WebDAV qu'elle affiche. Voir
  [Votre compte](screens/14-account.fr.md).

### Partage

- **Partager un dossier avec la famille :** partagez-le avec un groupe, tel que `Famille Martin`, pour que les nouveaux
  membres l'aient aussi. Voir [Partager un dossier](screens/08-share-panel.fr.md).
- **Envoyer des fichiers à quelqu'un sans compte :** créez un [lien public](screens/10-public-links.fr.md), avec une
  expiration et, si vous le souhaitez, un mot de passe.
- **Recueillir les fichiers d'invités :** créez un [lien de dépôt](screens/11-drop-links.fr.md) sur un dossier. Les
  invités envoient des fichiers sans voir ceux des autres.
- **Voir tout ce que vous partagez :** ouvrez **Partagés**. Voir [Partagés](screens/09-shared.fr.md).
- **Arrêter un lien :** sélectionnez **Révoquer** sur l'écran **Partagés** ou dans le panneau du lien. Il s'arrête
  aussitôt.
- **Savoir quand quelqu'un ajoute des fichiers :** ouvrez **Activité**, ou demandez des résumés par e-mail ou ntfy sur
  la page de votre compte. Voir [Activité](screens/12-activity.fr.md).
- **Discuter avec la famille :** ouvrez **Discussion**, sélectionnez **Nouvelle discussion** et cochez les personnes à
  qui écrire. Voir [Discussion](screens/13-chat.fr.md).
- **Ajouter quelqu'un à une discussion de groupe, ou la quitter :** utilisez **Inviter** ou **Quitter** au-dessus des
  messages. Une discussion quittée reste sous **Discussions quittées**, avec un bouton **Revenir**.

### Compte

- **Changer la langue :** choisissez-la sous **Langue** sur la page de votre compte. Elle s'applique sur tous vos
  appareils.
- **Changer votre mot de passe :** sur la page de votre compte, sous **Mot de passe**. Vos autres appareils sont
  déconnectés.
- **Déconnecter un téléphone perdu :** sélectionnez **Se déconnecter partout** sur la page de votre compte, et
  **Révoquer** son mot de passe d'application s'il en avait un.
- **Mot de passe oublié :** demandez un lien de réinitialisation à un administrateur.
- **Ne pas montrer que vous êtes en ligne :** cochez **Masquer ma présence** sur la page de votre compte.

### Administration

Ces tâches sont réservées aux administrateurs. L'administration demande une session ouverte avec une passkey ou une
application d'authentification.

- **Ajouter un membre de la famille :** **Administration** > **Utilisateurs**, tapez un nom d'utilisateur, sélectionnez
  **Créer et obtenir un lien d'invitation**, et envoyez le lien. Voir
  [Administration : utilisateurs](screens/16-admin-users.fr.md).
- **Réinitialiser un mot de passe, fixer une limite de stockage, désactiver ou supprimer un compte :** sélectionnez
  l'utilisateur pour ouvrir le [panneau de détails](screens/17-user-details.fr.md). Le dernier administrateur actif ne
  peut être ni désactivé, ni supprimé, ni privé du rôle.
- **Créer un groupe :** **Administration** > **Groupes**. Voir [Administration : groupes](screens/18-groups.fr.md).
- **Ajouter un disque :** **Administration** > **Stockage**, puis déplacez-y des dossiers personnels si besoin. Voir
  [Administration : stockage](screens/19-storage.fr.md).
- **Bloquer une adresse :** **Administration** > **Réseaux bloqués**. Voir
  [Administration : réseaux bloqués](screens/20-blocked-networks.fr.md).
- **Limiter les réseaux depuis lesquels Tidhold répond :** **Administration** > **Réseaux autorisés**. Voir
  [Administration : réseaux autorisés](screens/21-allowed-networks.fr.md).
- **Choisir qui apparaît dans la discussion :** dans **Administration** > **Réglages**, mettez
  `Tidhold:Chat:Directory` à `Everyone` (tous les comptes) ou à `SharedGroups` (les personnes d'un même groupe).
- **Changer un réglage :** **Administration** > **Réglages**. Voir
  [Administration : réglages](screens/22-settings.fr.md) et la
  [référence de la configuration](configuration.fr.md).
- **Contrôler le serveur :** **Administration** > **Diagnostic**. Voir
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

Les valeurs ci-dessous sont les valeurs par défaut. Chacune est un réglage qu'un administrateur peut changer, listé dans
la [référence de la configuration](configuration.fr.md).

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

Les captures sont faites par le test `DocumentationScreenshotTests`, qui démarre un serveur, le remplit avec la famille
Martin et capture chaque écran en anglais et en français. Il est exclu des contrôles habituels, car il réécrit les
images du dépôt. Lancez-le après un changement de l'interface :

```powershell
dotnet test --project tests/Tidhold.Tests.E2E --filter-class Tidhold.Tests.E2E.DocumentationScreenshotTests
```

Les images vont dans `docs/images/screens`, avec les numéros de repère dessinés sur les copies `-annotated`.
