# Corbeille

[← Versions](05-versions.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Recherche →](07-search.fr.md) · [English version](06-trash.md)

![La corbeille avec ses repères numérotés](../images/screens/trash-annotated.fr.png)

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Vider la corbeille** | Supprime définitivement tout ce qu'elle contient, après confirmation. Vous ne pourrez plus rien récupérer. |
| <kbd>2</kbd> | Conservation | Combien de jours un élément supprimé reste dans la corbeille. |
| <kbd>3</kbd> | **Filtrer par nom** | Cherche dans toute la corbeille les éléments dont le nom contient ce que vous saisissez. |
| <kbd>4</kbd> | **Restaurer** | Remet l'élément là où il était. |
| <kbd>5</kbd> | **Supprimer définitivement** | Supprime cet élément pour de bon, après confirmation. Vous ne pourrez plus le récupérer. |
| <kbd>6</kbd> | Temps restant | Quand l'élément sera supprimé définitivement. |

## Remarques

- Par défaut, un élément reste 30 jours dans la corbeille avant d'être supprimé définitivement. Voir
  [Corbeille](../configuration.fr.md#corbeille) dans la référence de la configuration.
- **Filtrer par nom** ne tient compte ni des majuscules ni des accents. Ajoutez `/` pour chercher aussi dans l'emplacement
  d'origine : `photos/` trouve ce qui se trouvait dans le dossier `Photos`. Un dossier supprimé en une fois compte pour un
  seul élément. Le filtre ne regarde pas les fichiers qu'il contient, cherchez donc le nom du dossier.
- Quand la corbeille contient plus de 1 000 éléments, seuls les plus récents s'affichent. Le filtre trouve aussi les autres.
- La liste se met à jour toute seule. Si Tidhold Sync ou un autre appareil supprime encore des fichiers, ils apparaissent ici après quelques secondes, même si vous venez de vider la corbeille.
- Pendant que vous filtrez, **Vider la corbeille** disparaît, car ce bouton supprime tout, même ce que le filtre cache.
- Quand vous partagez un dossier, ce que les autres y suppriment arrive dans votre corbeille, car le dossier est à vous.
  La colonne **Supprimé** indique qui l'a fait.
- **Restaurer** recrée les dossiers qui n'existent plus. Si un autre élément a pris le même nom entre-temps, le vôtre
  revient avec un numéro, par exemple `Ancien devis (2).pdf`. La ligne vous dit alors où le trouver.
- La corbeille accueille aussi les agendas et les carnets d'adresses, avec le nombre d'événements ou de contacts qu'ils
  contiennent. **Restaurer** les remet dans **Agendas et contacts**, avec tout leur contenu et leurs partages. Si vous
  en avez créé un autre du même nom entre-temps, celui que vous restaurez revient avec un numéro, par exemple
  `Famille (2)`. Les applications qui le synchronisent le téléchargent de nouveau en entier.
- Ce qui se trouve dans la corbeille occupe votre espace de stockage. Videz-la pour libérer de la place.
- Supprimer définitivement des milliers de fichiers prend du temps. La ligne affiche **Suppression en cours…** jusqu'à la
  fin. Vous pouvez continuer à utiliser Tidhold en attendant.

---

[← Versions](05-versions.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Recherche →](07-search.fr.md)
