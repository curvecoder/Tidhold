# Partager un fichier ou un dossier

[← Recherche](07-search.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Partagés →](09-shared.fr.md) · [English version](08-share-panel.md)

![Le panneau de partage avec ses repères numérotés](../images/screens/share-panel-annotated.fr.png)

Pour ouvrir ce panneau, cliquez sur **Partager avec des personnes** à côté d'un fichier ou d'un dossier. La personne doit
avoir un compte ici. Pour les autres, créez un [lien public](10-public-links.fr.md).

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Personnes ayant accès** | Les personnes et les groupes avec qui vous partagez. |
| <kbd>2</kbd> | Droit d'une personne | Change ce que cette personne peut faire. C'est immédiat. |
| <kbd>3</kbd> | **Retirer** | Cette personne ou ce groupe n'a plus accès, après confirmation. |
| <kbd>4</kbd> | **Filtrer par nom** | Réduit la liste aux noms qui contiennent ce que vous saisissez. |
| <kbd>5</kbd> | **Personnes** et **Groupes** | Cochez une ou plusieurs personnes, un ou plusieurs groupes. |
| <kbd>6</kbd> | **Droit à accorder** | Choisissez l'un des droits décrits plus bas. |
| <kbd>7</kbd> | **Donner accès** | Donne ce droit à tous ceux que vous avez cochés. |
| <kbd>8</kbd> | **Arrêter le partage** | Retire l'accès à toutes ces personnes. Tidhold vous montre d'abord leurs noms. Vos fichiers restent en place. |

## Droits

| Droit | Ce que la personne peut faire |
|---|---|
| **Peut consulter** | Ouvrir et télécharger les fichiers. |
| **Peut modifier** | Faire la même chose, et aussi ajouter, renommer, déplacer et supprimer des fichiers et des dossiers. |
| **Peut modifier et partager** | Faire tout cela, et aussi donner accès à d'autres personnes et modifier leurs droits. |

## Partager un seul fichier

- La personne ne voit que ce fichier. Elle ne sait rien du reste du dossier, pas même le nom des autres fichiers.
- Avec **Peut modifier**, elle peut changer son contenu dans l'éditeur de texte, avec **Remplacer le fichier** ou depuis un
  lecteur WebDAV. L'ancien contenu reste dans les [versions](05-versions.fr.md) du fichier. Elle ne peut ni le renommer,
  ni le déplacer, ni le supprimer.
- Si vous le renommez ou le changez de dossier, elle y a toujours accès. Si vous le supprimez, le partage s'arrête.
- Sur un lecteur réseau, certains logiciels enregistrent dans un second fichier, qui prend ensuite la place du premier.
  Pour la personne avec qui vous partagez, cet enregistrement est refusé. Si c'est vous qui utilisez un tel logiciel, le
  partage s'arrête, car le fichier a été remplacé. Dans les deux cas, partagez plutôt le dossier.

## Trouver une personne

La liste montre les personnes que vous voyez déjà dans les discussions, et les groupes dont vous êtes membre. Ceux qui ont
déjà accès n'y figurent plus. Les comptes désactivés n'apparaissent pas.

L'administrateur peut limiter cette liste aux membres de vos groupes. Le champ **Autre personne, par son nom** apparaît
alors sous la liste. Saisissez le nom d'utilisateur en entier, ou le début du nom affiché, par exemple `Paul`, puis cliquez
sur **Rechercher**. La personne trouvée s'ajoute à la liste, et il ne reste qu'à la cocher. Il faut au moins 2 caractères.

## Remarques

- La personne trouve ce que vous partagez dans son écran **Partagés**. Son [activité](12-activity.fr.md) le lui signale aussi.
- Un fichier ou un dossier n'a qu'un seul partage, commun à toutes les personnes. Si vous l'arrêtez, tout le monde perd l'accès, y compris les personnes ajoutées récemment.
- Quand un partage prend fin, la personne et vous le voyez dans l'[activité](12-activity.fr.md), avec le nom de celui qui l'a arrêté.
- Si elle supprime un fichier du dossier, il arrive dans votre corbeille, pas dans la sienne.
- Quand vous partagez avec un groupe, tous ses membres y ont accès, même ceux qui le rejoindront plus tard.

---

[← Recherche](07-search.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Partagés →](09-shared.fr.md)
