# Administration : stockage

[← Administration : groupes](18-groups.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux bloqués →](20-blocked-networks.fr.md)

![L'onglet du stockage avec ses repères numérotés](../images/screens/storage-annotated.fr.png)

Un emplacement de stockage est un dossier du serveur qui contient des dossiers personnels, par exemple un second disque.
Chaque compte a son dossier personnel dans un emplacement.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nom de l'emplacement** | Le nom affiché pour l'emplacement, tel que `Disque USB`. |
| <kbd>2</kbd> | **Dossier sur le serveur** | Un dossier où le serveur peut écrire, par exemple un disque monté dans le conteneur. Il ne doit pas se trouver dans un autre emplacement. |
| <kbd>3</kbd> | **Ajouter l'emplacement** | Ajoute l'emplacement. |
| <kbd>4</kbd> | **Emplacements de stockage** | Les emplacements, leur dossier et le nombre de dossiers personnels dans chacun. Un emplacement inaccessible est signalé. |
| <kbd>5</kbd> | **Définir par défaut** | Les nouveaux comptes reçoivent leur dossier personnel dans cet emplacement. |
| <kbd>6</kbd> | **Utilisateur** | Le compte dont vous voulez déplacer les fichiers. |
| <kbd>7</kbd> | **Déplacer vers** | L'emplacement où les déplacer. |
| <kbd>8</kbd> | **Déplacer les fichiers** | Démarre le déplacement, après une confirmation. |
| <kbd>9</kbd> | **Déplacements** | Les déplacements demandés et leur statut. |

## Remarques

- **Supprimer** est affiché pour un emplacement qui ne contient aucun dossier personnel et n'est pas l'emplacement par
  défaut. Le dossier reste sur le disque.
- Pendant un déplacement, les fichiers sont copiés et vérifiés, puis le dossier personnel bascule vers le nouvel
  emplacement. Les fichiers restent en lecture seule jusqu'à la fin du déplacement. **Annuler** arrête un déplacement
  et supprime la copie faite jusque-là.
- L'ancien dossier est gardé après le déplacement. **Supprimer l'ancienne copie** le supprime, après une confirmation.
  Cela ne peut pas être annulé.
- Voir [Déplacement des dossiers personnels](../configuration.fr.md#déplacement-des-dossiers-personnels) dans la
  référence de la configuration.

---

[← Administration : groupes](18-groups.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux bloqués →](20-blocked-networks.fr.md)
