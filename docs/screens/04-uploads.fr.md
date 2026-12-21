# Envois

[← Galerie et visionneuse](03-gallery-and-viewer.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Versions →](05-versions.fr.md)

![Le panneau des envois avec ses repères numérotés](../images/screens/uploads-annotated.fr.png)

Le panneau s'ouvre en bas de l'écran pendant l'envoi de fichiers. Il liste les fichiers en cours d'envoi, ceux qui ont
échoué et ceux dont le nom est déjà pris.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Résumé | Les fichiers envoyés sur le total, la quantité envoyée, et le nombre de fichiers en échec ou de noms pris. |
| <kbd>2</kbd> | Barre de progression | La progression de tous les envois ensemble. |
| <kbd>3</kbd> | Un fichier dont le nom est pris | Un fichier du même nom existe déjà dans le dossier. Rien n'a été remplacé. |
| <kbd>4</kbd> | **Remplacer** | Envoie de nouveau le fichier par-dessus l'existant. Le contenu précédent est gardé comme version. |
| <kbd>5</kbd> | **Effacer les envois terminés** | Retire du panneau les lignes terminées, en échec ou dont le nom est pris. |

## Autres boutons

- **Annuler** à côté d'un fichier, ou **Tout annuler**, arrête l'envoi.
- **Réessayer les échecs** renvoie les fichiers en échec.
- **Tout remplacer** remplace chaque fichier dont le nom était pris.

## Remarques

- Un fichier peut peser jusqu'à 10 Gio par défaut. Votre administrateur peut avoir fixé une autre limite (voir
  [Fichiers](../configuration.fr.md#fichiers) dans la référence de la configuration).
- Un envoi s'arrête quand votre limite de stockage serait dépassée, ou quand le disque du serveur serait presque plein.
- Quand le serveur demande au navigateur de ralentir, le panneau l'indique et les envois reprennent d'eux-mêmes
  quelques secondes plus tard.
- Sur un téléphone ou une tablette, un bouton **Envoyer des photos** ouvre directement la photothèque. Voir
  [Téléphone et application installable](15-phone-app.fr.md).

---

[← Galerie et visionneuse](03-gallery-and-viewer.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Versions →](05-versions.fr.md)
