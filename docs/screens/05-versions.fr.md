# Versions

[← Envois](04-uploads.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Corbeille →](06-trash.fr.md)

![Le panneau des versions avec ses repères numérotés](../images/screens/versions-annotated.fr.png)

Quand un fichier est remplacé, Tidhold conserve son contenu précédent sous forme de version. C'est le cas dans trois
situations :

- Vous cliquez sur **Remplacer** dans le panneau des envois.
- Un client WebDAV enregistre le fichier.
- Vous restaurez une version.

Pour ouvrir ce panneau, cliquez sur le bouton **Versions** d'un fichier dans la liste.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Conservation | La durée pendant laquelle une version est conservée après le remplacement du fichier. |
| <kbd>2</kbd> | Une version | La date du remplacement, son auteur et la taille du contenu conservé. Les versions sont classées de la plus récente à la plus ancienne. |
| <kbd>3</kbd> | **Télécharger** | Télécharge ce contenu antérieur sans toucher au fichier. |
| <kbd>4</kbd> | **Restaurer** | Remet ce contenu dans le fichier, après confirmation. Le contenu actuel est alors conservé sous forme de version. |
| <kbd>5</kbd> | **Supprimer** | Supprime cette version, après confirmation. Elle ne pourra plus être restaurée. |
| <kbd>6</kbd> | **Fermer** | Ferme le panneau. |

## Remarques

- Par défaut, une version est conservée 30 jours, et un fichier compte au plus 10 versions. Quand une nouvelle version
  arrive, la plus ancienne disparaît. Voir [Versions](../configuration.fr.md#versions) dans la référence de la
  configuration.
- Si l'administrateur désactive les versions, le panneau vous le signale. Remplacer un fichier ne conserve alors plus
  son contenu précédent. Les versions existantes restent disponibles jusqu'à leur expiration.

---

[← Envois](04-uploads.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Corbeille →](06-trash.fr.md)
