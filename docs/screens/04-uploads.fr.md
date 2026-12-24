# Envois

[← Galerie et visionneuse](03-gallery-and-viewer.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Versions →](05-versions.fr.md)

![Le panneau des envois avec ses repères numérotés](../images/screens/uploads-annotated.fr.png)

Ce panneau s'ouvre en bas de l'écran pendant l'envoi de fichiers. Il affiche les fichiers en cours d'envoi, ceux dont
l'envoi a échoué et ceux dont le nom existe déjà.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Résumé | Le nombre de fichiers envoyés sur le total, le volume déjà envoyé, et le nombre d'échecs ou de noms déjà pris. |
| <kbd>2</kbd> | Barre de progression | L'avancement de l'ensemble des envois. |
| <kbd>3</kbd> | Un fichier dont le nom est déjà pris | Le dossier contient déjà un fichier de ce nom. Rien n'a été remplacé. |
| <kbd>4</kbd> | **Remplacer** | Envoie le fichier à la place de celui qui existe. L'ancien contenu est conservé sous forme de version. |
| <kbd>5</kbd> | **Effacer les envois terminés** | Retire du panneau les lignes terminées, en échec ou dont le nom est déjà pris. |

## Autres boutons

- **Annuler**, à côté d'un fichier, ou **Tout annuler** interrompt l'envoi.
- **Réessayer les échecs** envoie de nouveau les fichiers en échec.
- **Tout remplacer** remplace tous les fichiers dont le nom était déjà pris.

## Remarques

- Par défaut, un fichier peut peser jusqu'à 10 Gio. Votre administrateur a pu fixer une autre limite (voir
  [Fichiers](../configuration.fr.md#fichiers) dans la référence de la configuration).
- Un envoi s'arrête quand il ferait dépasser votre limite de stockage, ou quand le disque du serveur est presque plein.
- Si le serveur demande au navigateur de ralentir, le panneau vous l'indique. Les envois reprennent d'eux-mêmes quelques
  secondes plus tard.
- Sur un téléphone ou une tablette, l'entrée **Envoyer des photos** du menu **Nouveau** ouvre directement votre galerie
  de photos. Voir
  [Téléphone et application installable](15-phone-app.fr.md).

---

[← Galerie et visionneuse](03-gallery-and-viewer.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Versions →](05-versions.fr.md)
