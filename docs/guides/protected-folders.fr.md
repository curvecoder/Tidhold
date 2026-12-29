# Protéger un dossier

[Documentation](../README.fr.md) · [English version](protected-folders.md)

Certains fichiers ne devraient plus jamais changer : photos, papiers numérisés, archives. Quand vous protégez leur dossier,
Tidhold refuse qu'on les modifie, qu'on les renomme ou qu'on les supprime. Une fausse manœuvre ou un logiciel malveillant
sur un de vos ordinateurs ne peut donc plus les abîmer. Vous pouvez toujours ajouter des fichiers dans le dossier.

La protection vaut pour tous les accès : le site, WebDAV, Tidhold Sync, les applications du téléphone et les personnes avec
qui vous partagez le dossier.

## Protéger le dossier

1. Sur le site, ouvrez **Mes fichiers** et repérez le dossier.
2. Sur sa ligne, cliquez sur **Protéger**, puis confirmez.

Un bouclier apparaît à côté de son nom. Tout ce qu'il contient est protégé, y compris les sous-dossiers.

Seuls vos propres dossiers peuvent être protégés, pas ceux qu'on partage avec vous. Un dossier qui contient un dossier
protégé ne peut plus être déplacé ni supprimé non plus.

## Modifier ou supprimer quelque chose

1. Ouvrez le dossier protégé et cliquez sur **Déverrouiller**.
2. Saisissez votre mot de passe, puis le code de votre application d'authentification ou votre clé d'accès si vous en
   utilisez.
3. Faites vos changements, depuis le site ou depuis un ordinateur.
4. Cliquez sur **Verrouiller maintenant**. Si vous oubliez, le dossier se verrouille de lui-même au bout de 30 minutes. Votre
   administrateur peut avoir choisi une autre durée.

Tant que le dossier est déverrouillé, rien ne le protège. Pour retirer la protection pour de bon, déverrouillez-le puis
cliquez sur **Ne plus protéger**.

## Ce que fait Tidhold Sync

Quand un fichier protégé change sur l'ordinateur, Tidhold Sync défait le changement :

- **Fichier modifié :** la version de Tidhold reprend sa place. Celle de l'ordinateur va dans la corbeille de Tidhold Sync,
  où vous pouvez la [récupérer](tidhold-sync.fr.md#retrouver-un-fichier-supprimé-ou-remplacé).
- **Fichier supprimé :** il est téléchargé de nouveau.
- **Fichier ou dossier renommé ou déplacé :** il reprend son nom et sa place.

Si beaucoup de fichiers ont changé d'un coup, un programme est peut-être en train de les abîmer. Tidhold Sync arrête alors de
synchroniser ce dossier et vous pose la question dans **À vérifier**. Cherchez d'abord quel programme les modifie, puis
choisissez **Remettre les versions de Tidhold**. Les limites sont les mêmes que pour les
[suppressions en attente](tidhold-sync.fr.md#répondre-à-des-suppressions-en-attente).

![De nombreux fichiers protégés modifiés sur l'ordinateur](../images/sync/protected.fr.png)

Si vous avez des changements à garder, déverrouillez le dossier avant de les faire. Ceux qui ont été faits quand il était
verrouillé sont défaits, même si vous le déverrouillez ensuite.

## Être prévenu

Quand un appareil, un programme ou une autre personne essaie de modifier un dossier protégé, Tidhold le refuse et vous le dit
dans **Activité**. Tidhold Sync ne fait pas de telle demande : ce qu'il a remis en place se lit dans ses changements récents.

## Les limites

- **Ce n'est pas une sauvegarde.** Si le disque du serveur tombe en panne, les fichiers protégés sont perdus comme les
  autres. Gardez une [sauvegarde](../operations/backups.fr.md).
- **Un administrateur garde ses pouvoirs.** Celui de la machine peut modifier les fichiers sur le disque. Celui de Tidhold
  peut réinitialiser votre mot de passe ou supprimer votre compte.
- **Les anciennes versions des fichiers** continuent d'expirer au bout de la durée prévue. Le fichier lui-même reste.
- **Enregistrez un fichier terminé.** Un programme qui écrit un fichier en plusieurs fois, par exemple pendant un montage
  vidéo, risque de voir sa première version envoyée puis remise à la place de la suivante. Travaillez dans un autre dossier,
  puis déplacez le résultat dans le dossier protégé.
- **Un logiciel malveillant peut encore ajouter des fichiers** dans le dossier. Déverrouillez-le pour les supprimer.
