# Administration : stockage

[← Administration : groupes](18-groups.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux bloqués →](20-blocked-networks.fr.md) · [English version](19-storage.md)

![L'onglet du stockage avec ses repères numérotés](../images/screens/storage-annotated.fr.png)

Un emplacement de stockage est un dossier du serveur, par exemple sur un second disque. Il accueille les dossiers
personnels des comptes. Chaque compte a le sien dans un seul emplacement.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nom de l'emplacement** | Le nom que vous verrez dans la liste, par exemple `Disque USB`. |
| <kbd>2</kbd> | **Dossier sur le serveur** | Un dossier où le serveur a le droit d'écrire, par exemple un disque monté dans le conteneur. Ne choisissez pas un dossier situé dans un autre emplacement. |
| <kbd>3</kbd> | **Ajouter l'emplacement** | Ajoute l'emplacement. |
| <kbd>4</kbd> | **Emplacements de stockage** | Les emplacements, avec leur dossier et le nombre de dossiers personnels qu'ils contiennent. Tidhold signale ceux qu'il ne peut pas atteindre, même quand le dossier existe mais que le disque n'est pas monté. |
| <kbd>5</kbd> | **Définir par défaut** | Les prochains comptes auront leur dossier personnel dans cet emplacement. |
| <kbd>6</kbd> | **Utilisateur** | Le compte dont vous voulez déplacer les fichiers. |
| <kbd>7</kbd> | **Déplacer vers** | L'emplacement où vous voulez les mettre. |
| <kbd>8</kbd> | **Déplacer les fichiers** | Lance le déplacement, après confirmation. |
| <kbd>9</kbd> | **Déplacements** | Les déplacements demandés, et où en est chacun. |

## Remarques

- Vous ne pouvez supprimer un emplacement que s'il ne contient aucun dossier personnel et n'est pas l'emplacement par
  défaut. Sinon, le bouton **Supprimer** n'apparaît pas. Après la suppression, le dossier reste sur le disque.
- Pendant un déplacement, Tidhold copie les fichiers et vérifie la copie, puis il utilise le nouvel emplacement. En
  attendant, la personne peut lire ses fichiers, mais pas les modifier. Si vous cliquez sur **Annuler**, le déplacement
  s'arrête et la copie déjà faite est supprimée.
- L'ancien dossier reste en place après le déplacement. Quand vous n'en avez plus besoin, cliquez sur
  **Supprimer l'ancienne copie** et confirmez. Vous ne pourrez plus la récupérer.
- Les réglages sont décrits dans
  [Déplacement des dossiers personnels](../configuration.fr.md#déplacement-des-dossiers-personnels), dans la référence
  de la configuration.

---

[← Administration : groupes](18-groups.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux bloqués →](20-blocked-networks.fr.md)
