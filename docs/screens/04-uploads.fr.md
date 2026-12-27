# Envois

[← Galerie et visionneuse](03-gallery-and-viewer.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Versions →](05-versions.fr.md) · [English version](04-uploads.md)

![Le panneau des envois avec ses repères numérotés](../images/screens/uploads-annotated.fr.png)

Ce panneau s'ouvre en bas de l'écran dès que vous envoyez des fichiers. Il montre ceux qui sont en cours d'envoi, ceux
qui n'ont pas pu partir et ceux dont le nom est déjà pris dans le dossier.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Résumé | Le nombre de fichiers envoyés sur le total, le volume déjà envoyé, et le nombre d'échecs ou de noms déjà pris. |
| <kbd>2</kbd> | Barre de progression | L'avancement de tous les envois réunis. |
| <kbd>3</kbd> | Un fichier dont le nom est déjà pris | Le dossier contient déjà un fichier de ce nom. Tidhold n'a rien remplacé et attend votre choix. |
| <kbd>4</kbd> | **Remplacer** | Envoie le fichier à la place de l'ancien, dont le contenu est gardé comme version. |
| <kbd>5</kbd> | **Effacer les envois terminés** | Retire du panneau les fichiers envoyés, ceux en échec et ceux dont le nom est déjà pris. |

## Autres boutons

- **Annuler**, à côté d'un fichier, arrête son envoi. **Tout annuler** arrête tous les envois.
- **Réessayer les échecs** renvoie les fichiers qui n'ont pas pu partir.
- **Tout remplacer** remplace d'un coup tous les fichiers dont le nom était déjà pris.

## Remarques

- Un fichier peut peser jusqu'à 10 Gio, sauf si votre administrateur a choisi une autre limite (voir
  [Fichiers](../configuration.fr.md#fichiers) dans la référence de la configuration).
- Un envoi s'arrête s'il dépasse votre limite de stockage, ou si le disque du serveur est presque plein.
- Quand le serveur reçoit trop de demandes, le panneau vous l'indique et les envois font une pause. Ils reprennent tout
  seuls quelques secondes plus tard.
- Sur un téléphone ou une tablette, touchez **Nouveau**, puis **Envoyer des photos**, pour choisir directement dans
  votre galerie. Voir [Téléphone et application installable](15-phone-app.fr.md).

---

[← Galerie et visionneuse](03-gallery-and-viewer.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Versions →](05-versions.fr.md)
