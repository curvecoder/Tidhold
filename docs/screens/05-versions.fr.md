# Versions

[← Envois](04-uploads.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Corbeille →](06-trash.fr.md)

![Le panneau des versions avec ses repères numérotés](../images/screens/versions-annotated.fr.png)

Quand un fichier est remplacé, son contenu précédent est gardé comme version. Cela arrive avec **Remplacer** dans le
panneau des envois, quand un client WebDAV enregistre le fichier, et quand vous restaurez une version. Ouvrez le panneau
avec le bouton **Versions** d'un fichier dans la liste.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Conservation | Combien de temps une version est gardée après le remplacement du fichier. |
| <kbd>2</kbd> | Une version | Quand le fichier a été remplacé, par qui, et la taille du contenu gardé. La plus récente vient en premier. |
| <kbd>3</kbd> | **Télécharger** | Télécharge ce contenu antérieur sans modifier le fichier. |
| <kbd>4</kbd> | **Restaurer** | Remet ce contenu dans le fichier, après une confirmation. Le contenu actuel est gardé comme version. |
| <kbd>5</kbd> | **Supprimer** | Supprime cette version, après une confirmation. Elle ne peut plus être restaurée ensuite. |
| <kbd>6</kbd> | **Fermer** | Ferme le panneau. |

## Remarques

- Par défaut, une version est gardée 30 jours et un fichier garde au plus 10 versions. La plus ancienne part quand une
  nouvelle est gardée. Voir [Versions](../configuration.fr.md#versions) dans la référence de la configuration.
- Quand l'administrateur désactive les versions, le panneau l'indique et remplacer un fichier ne garde plus son contenu
  précédent. Les versions déjà gardées restent jusqu'à leur expiration.

---

[← Envois](04-uploads.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Corbeille →](06-trash.fr.md)
