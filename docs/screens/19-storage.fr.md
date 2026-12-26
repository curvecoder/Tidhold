# Administration : stockage

[← Administration : groupes](18-groups.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux bloqués →](20-blocked-networks.fr.md)

![L'onglet du stockage avec ses repères numérotés](../images/screens/storage-annotated.fr.png)

Un emplacement de stockage est un dossier du serveur, par exemple sur un second disque, qui accueille des dossiers
personnels. Le dossier personnel de chaque compte se trouve dans l'un de ces emplacements.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nom de l'emplacement** | Le nom sous lequel l'emplacement apparaît, par exemple `Disque USB`. |
| <kbd>2</kbd> | **Dossier sur le serveur** | Un dossier dans lequel le serveur peut écrire, par exemple un disque monté dans le conteneur. Il ne doit pas se trouver à l'intérieur d'un autre emplacement. |
| <kbd>3</kbd> | **Ajouter l'emplacement** | Ajoute l'emplacement. |
| <kbd>4</kbd> | **Emplacements de stockage** | Les emplacements, leur dossier et le nombre de dossiers personnels qu'ils contiennent. Un emplacement inaccessible est signalé, même quand son dossier existe mais que le disque n'est pas monté. |
| <kbd>5</kbd> | **Définir par défaut** | Les dossiers personnels des nouveaux comptes seront créés dans cet emplacement. |
| <kbd>6</kbd> | **Utilisateur** | Le compte dont vous voulez déplacer les fichiers. |
| <kbd>7</kbd> | **Déplacer vers** | L'emplacement de destination. |
| <kbd>8</kbd> | **Déplacer les fichiers** | Lance le déplacement, après confirmation. |
| <kbd>9</kbd> | **Déplacements** | Les déplacements demandés et leur état. |

## Remarques

- Le bouton **Supprimer** apparaît pour un emplacement qui ne contient aucun dossier personnel et qui n'est pas
  l'emplacement par défaut. Le dossier reste sur le disque.
- Lors d'un déplacement, les fichiers sont d'abord copiés et vérifiés. Le dossier personnel bascule ensuite vers le
  nouvel emplacement. Jusqu'à la fin du déplacement, les fichiers sont en lecture seule. **Annuler** interrompt un
  déplacement et supprime la copie déjà faite.
- Après le déplacement, l'ancien dossier est conservé. **Supprimer l'ancienne copie** l'efface, après confirmation.
  Cette action est irréversible.
- Voir [Déplacement des dossiers personnels](../configuration.fr.md#déplacement-des-dossiers-personnels) dans la
  référence de la configuration.

---

[← Administration : groupes](18-groups.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux bloqués →](20-blocked-networks.fr.md)
