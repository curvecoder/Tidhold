# Versions

[← Envois](04-uploads.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Corbeille →](06-trash.fr.md) · [English version](05-versions.md)

![Le panneau des versions avec ses repères numérotés](../images/screens/versions-annotated.fr.png)

Quand un fichier est remplacé, Tidhold garde son ancien contenu : c'est une version. Vous en obtenez une par exemple
dans ces situations :

- Vous cliquez sur **Remplacer** dans le panneau des envois.
- Une application enregistre le fichier par WebDAV.
- Vous restaurez une version plus ancienne.

Pour ouvrir ce panneau, cliquez sur **Versions** à côté d'un fichier dans la liste.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Conservation | Combien de temps une version est gardée après le remplacement du fichier. |
| <kbd>2</kbd> | Une version | La date du remplacement, son auteur et la taille du contenu gardé. La version la plus récente est en haut. |
| <kbd>3</kbd> | **Télécharger** | Télécharge cet ancien contenu, sans toucher au fichier. |
| <kbd>4</kbd> | **Restaurer** | Remet cet ancien contenu dans le fichier, après confirmation. Le contenu actuel devient à son tour une version. |
| <kbd>5</kbd> | **Supprimer** | Supprime cette version, après confirmation. Vous ne pourrez plus la restaurer. |
| <kbd>6</kbd> | **Fermer** | Ferme le panneau. |

## Remarques

- Par défaut, Tidhold garde une version pendant 30 jours, et 10 versions au plus par fichier. Au-delà, la plus ancienne
  disparaît. Voir [Versions](../configuration.fr.md#versions) dans la référence de la configuration.
- L'administrateur peut désactiver les versions. Le panneau vous le signale, et l'ancien contenu d'un fichier remplacé
  n'est alors plus gardé. Les versions déjà là restent disponibles jusqu'à leur expiration.

---

[← Envois](04-uploads.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Corbeille →](06-trash.fr.md)
