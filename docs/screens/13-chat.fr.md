# Discussion

[← Activité](12-activity.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Votre compte →](14-account.fr.md) · [English version](13-chat.md)

![L'écran de discussion avec ses repères numérotés](../images/screens/chat-annotated.fr.png)

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nouvelle discussion** | Affiche les personnes à qui vous pouvez écrire. Cochez-en une pour discuter en tête à tête. Pour créer une discussion de groupe, cochez plusieurs personnes ou des groupes. Vous pouvez lui donner un nom. |
| <kbd>2</kbd> | **Personnes** | Les personnes à qui vous pouvez écrire, avec leur présence. Pour trouver quelqu'un, saisissez son nom dans **Filtrer par nom**. |
| <kbd>3</kbd> | Une discussion | Cliquez dessus pour l'ouvrir. Le nombre de messages non lus s'affiche à côté. |
| <kbd>4</kbd> | **Membres** | Les autres membres de la discussion et leur présence. Si vous avez créé la discussion de groupe, un bouton à côté de chaque nom sert à retirer la personne. |
| <kbd>5</kbd> | **Inviter** | Ajoute des personnes, ou un groupe entier, à une discussion de groupe. Elles voient aussi les messages écrits avant leur arrivée. |
| <kbd>6</kbd> | **Masquer** | Range la discussion dans **Discussions masquées**, sans vous la faire quitter. Elle revient dans votre liste au prochain message, avec tout ce qui a été écrit avant. Pour la revoir tout de suite, cliquez sur **Réafficher**. |
| <kbd>7</kbd> | **Quitter** | Vous sort d'une discussion de groupe. Les autres membres le voient, et vous ne recevez plus les messages. |
| <kbd>8</kbd> | Un message d'information | Signale à tout le monde qu'une personne est partie, revenue, invitée ou retirée, et par qui. |
| <kbd>9</kbd> | **Message** | Saisissez votre message ici. <kbd>Entrée</kbd> l'envoie, <kbd>Maj</kbd>+<kbd>Entrée</kbd> passe à la ligne. |
| <kbd>10</kbd> | **Envoyer** | Envoie le message. |

## Discussions de groupe

- Avant de vous faire quitter une discussion, Tidhold vous demande de confirmer. Elle passe ensuite dans
  **Discussions quittées**, sous votre liste. Si vous avez cliqué sur **Quitter** par erreur, cliquez sur **Revenir**.
  Vous retrouvez tous les messages, même ceux écrits en votre absence.
- Seule la personne qui a créé une discussion de groupe peut en retirer quelqu'un, et elle seule peut ensuite le
  réinviter. Si vous invitez un groupe entier, ses membres déjà retirés de la discussion ne sont pas ajoutés.
- Il n'est pas possible de retirer la personne qui a créé la discussion. Une fois qu'elle est partie, plus personne ne
  peut retirer un membre, ni faire revenir quelqu'un qui a été retiré.
- **Revenir** ne marche que si vous pouvez encore écrire à au moins un membre. L'administrateur a pu changer, depuis
  votre départ, la liste des personnes à qui vous pouvez écrire.
- Dans une discussion en tête à tête, vous ne pouvez ni partir, ni inviter quelqu'un. Masquez-la, ou créez une
  discussion de groupe avec toutes les personnes concernées.

## Présence

À côté de chaque nom, un point et un mot donnent l'état de la personne : **en ligne**, **absent** ou **hors ligne**. Une
personne est en ligne tant qu'une page de Tidhold est ouverte et visible chez elle, puis absente pendant 15 minutes au
plus. Rien ne s'affiche si elle a choisi de masquer sa présence sur la [page de son compte](14-account.fr.md). Vous ne
voyez que la présence des personnes à qui vous pouvez écrire.

## Des programmes dans la discussion

Un nom suivi de **Service** est celui d'un programme, comme Home Assistant, ajouté par un administrateur. Vous ne voyez
pas s'il est en ligne. Pour recevoir ses messages, créez une discussion avec lui ou ajoutez-le à une discussion de
groupe. Il n'écrit que là où quelqu'un l'a ajouté. Il ne peut pas créer de discussion ni inviter quelqu'un. Dans une
discussion de groupe, la personne qui l'a créée peut le retirer comme n'importe quel membre. Voir
[Comptes de service](16-admin-users.fr.md#comptes-de-service).

## Remarques

- Les nouveaux messages arrivent tout seuls, sans recharger la page. Dans la barre latérale, un nombre à côté de
  **Discussion** indique combien vous n'en avez pas lus.
- C'est l'administrateur qui décide des personnes que vous voyez dans la liste : tous les comptes, ou seulement les
  membres de vos groupes. Les comptes désactivés n'y sont jamais.
- Un message compte au plus 4 000 caractères, et une discussion au plus 50 personnes. Voir
  [Discussion](../configuration.fr.md#discussion) dans la référence de la configuration.
- Personne ne peut supprimer un message ou une discussion, pas même son auteur. Tidhold garde les messages sans limite
  de temps, sauf si l'administrateur a fixé une durée de conservation. Les messages plus anciens sont alors supprimés.
  Voir `Tidhold:Chat:RetentionDays` dans [Discussion](../configuration.fr.md#discussion).
- L'administrateur peut désactiver la discussion. Elle n'apparaît alors plus dans Tidhold.

---

[← Activité](12-activity.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Votre compte →](14-account.fr.md)
