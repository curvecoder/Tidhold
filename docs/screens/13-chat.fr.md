# Discussion

[← Activité](12-activity.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Votre compte →](14-account.fr.md)

![L'écran de discussion avec ses repères numérotés](../images/screens/chat-annotated.fr.png)

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nouvelle discussion** | Affiche les personnes à qui vous pouvez écrire. Cochez-en une pour discuter à deux, ou plusieurs personnes et groupes pour une discussion de groupe. Le nom est facultatif. |
| <kbd>2</kbd> | **Personnes** | Les personnes à qui vous pouvez écrire, avec leur présence. Tapez un nom dans **Filtrer par nom** pour trouver quelqu'un rapidement. |
| <kbd>3</kbd> | Une conversation | L'ouvre. Le nombre de messages non lus s'affiche à côté. |
| <kbd>4</kbd> | **Membres** | Les autres participants et leur présence. Celui qui a lancé une discussion de groupe a un bouton pour retirer chacun d'eux. |
| <kbd>5</kbd> | **Inviter** | Ajoute des personnes, ou tout un groupe, à une discussion de groupe. Elles voient tout ce qui a été écrit avant leur arrivée. |
| <kbd>6</kbd> | **Masquer** | Retire la conversation de votre liste. Vous y restez : son prochain message la fait revenir, avec tout ce qui a été écrit avant. |
| <kbd>7</kbd> | **Quitter** | Vous fait sortir d'une discussion de groupe. Les autres en sont prévenus et vous ne recevez plus ses messages. |
| <kbd>8</kbd> | Un avis | Indique à tous qui est parti, revenu, invité ou retiré, et par qui. |
| <kbd>9</kbd> | **Message** | Tapez ici. <kbd>Entrée</kbd> envoie, <kbd>Maj</kbd>+<kbd>Entrée</kbd> passe à la ligne. |
| <kbd>10</kbd> | **Envoyer** | Envoie le message. |

## Discussions de groupe

- **Quitter** demande d'abord confirmation. La discussion passe ensuite dans **Discussions quittées**, sous votre liste.
  Si vous êtes parti par erreur, choisissez **Revenir** : vous retrouvez tous les messages, y compris ceux écrits pendant
  votre absence.
- Seule la personne qui a lancé une discussion de groupe peut en retirer quelqu'un, et elle seule peut l'y inviter de
  nouveau. Inviter tout un groupe n'y fait pas revenir ceux de ses membres qui ont été retirés. Personne ne peut
  retirer celui qui a lancé la discussion, et tant qu'il n'y est plus, personne ne peut en retirer un autre ni faire
  revenir quelqu'un qui a été retiré.
- **Revenir** n'est possible que si vous pouvez encore écrire à au moins un participant. L'administrateur a peut-être
  changé entre-temps les personnes qui apparaissent dans la liste.
- On ne quitte pas une discussion à deux, et on ne peut pas y inviter une troisième personne. Masquez-la, ou lancez une
  discussion de groupe avec tout le monde.

## Présence

Un point et un mot à côté de chaque nom donnent l'état de la personne : **en ligne**, **absent** ou **hors ligne**. Elle
est en ligne tant qu'une page de Tidhold est ouverte et visible chez elle, puis absente pendant quelques minutes. Quelqu'un
qui a choisi de masquer sa présence sur la [page de son compte](14-account.fr.md) n'affiche aucun état. Vous ne voyez la
présence que des personnes à qui vous pouvez écrire.

## Des programmes dans la discussion

Un nom marqué **Service** est un programme, comme Home Assistant, ajouté par un administrateur. Il n'affiche pas de
présence. Pour recevoir ses messages, commencez une conversation avec lui ou ajoutez-le à une conversation de groupe :
il n'écrit que là où quelqu'un l'a amené. Il ne peut ni commencer une conversation ni inviter quelqu'un, et la personne
qui a commencé une conversation de groupe peut le retirer comme n'importe quel membre. Voir
[Comptes de service](16-admin-users.fr.md#comptes-de-service).

## Remarques

- Les nouveaux messages arrivent sans recharger la page. L'entrée de menu **Discussion** indique combien sont non lus.
- L'administrateur choisit qui apparaît dans la liste : tous les comptes, ou seulement les personnes avec qui vous
  partagez un groupe. Un compte désactivé n'y apparaît jamais.
- Un message contient au plus 4 000 caractères, et une conversation au plus 50 personnes. Voir
  [Discussion](../configuration.fr.md#discussion) dans la référence de la configuration.
- Personne ne peut supprimer un message ou une conversation, pas même son auteur. Les messages sont gardés jusqu'à ce que
  l'administrateur fixe une durée de conservation, après laquelle le serveur supprime les plus anciens. Voir
  `Tidhold:Chat:RetentionDays` dans [Discussion](../configuration.fr.md#discussion).
- La discussion n'est affichée que tant que l'administrateur la laisse activée.

---

[← Activité](12-activity.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Votre compte →](14-account.fr.md)
