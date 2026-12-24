# Discussion

[← Activité](12-activity.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Votre compte →](14-account.fr.md)

![L'écran de discussion avec ses repères numérotés](../images/screens/chat-annotated.fr.png)

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Nouvelle discussion** | Affiche les personnes à qui vous pouvez écrire. Cochez une personne pour discuter en tête à tête, ou plusieurs personnes et groupes pour créer une discussion de groupe. Le nom de la discussion est facultatif. |
| <kbd>2</kbd> | **Personnes** | Les personnes à qui vous pouvez écrire, avec leur présence. Pour trouver quelqu'un, saisissez son nom dans **Filtrer par nom**. |
| <kbd>3</kbd> | Une discussion | Ouvre la discussion. Le nombre de messages non lus s'affiche à côté. |
| <kbd>4</kbd> | **Membres** | Les autres membres de la discussion et leur présence. La personne qui a créé une discussion de groupe voit un bouton pour retirer chacun d'eux. |
| <kbd>5</kbd> | **Inviter** | Ajoute des personnes, ou un groupe entier, à une discussion de groupe. Elles voient tous les messages déjà écrits. |
| <kbd>6</kbd> | **Masquer** | Retire la discussion de votre liste et la range dans **Discussions masquées**. Vous en restez membre : elle réapparaît au message suivant, avec tout son historique. **Réafficher** la fait revenir tout de suite. |
| <kbd>7</kbd> | **Quitter** | Vous fait quitter une discussion de groupe. Les autres membres en sont informés, et vous ne recevez plus ses messages. |
| <kbd>8</kbd> | Un message d'information | Dit à tout le monde qu'une personne est partie, revenue, a été invitée ou retirée, et par qui. |
| <kbd>9</kbd> | **Message** | Saisissez votre message ici. <kbd>Entrée</kbd> l'envoie, <kbd>Maj</kbd>+<kbd>Entrée</kbd> passe à la ligne. |
| <kbd>10</kbd> | **Envoyer** | Envoie le message. |

## Discussions de groupe

- **Quitter** vous demande d'abord de confirmer. La discussion passe alors dans **Discussions quittées**, sous votre
  liste. Si vous l'avez quittée par erreur, cliquez sur **Revenir**. Vous retrouvez tous les messages, y compris ceux
  écrits pendant votre absence.
- Seule la personne qui a créé une discussion de groupe peut en retirer un membre, et elle seule peut l'inviter de
  nouveau. Quand vous invitez un groupe entier, les membres qui avaient été retirés ne sont pas ajoutés.
- Personne ne peut retirer la personne qui a créé la discussion. Si elle a quitté la discussion, plus personne ne peut
  retirer un membre ni faire revenir quelqu'un qui a été retiré.
- **Revenir** n'est possible que si vous pouvez encore écrire à au moins un membre. Depuis votre départ,
  l'administrateur a pu modifier la liste des personnes à qui vous pouvez écrire.
- On ne peut ni quitter une discussion en tête à tête, ni y inviter quelqu'un. Masquez-la plutôt, ou créez une
  discussion de groupe avec toutes les personnes concernées.

## Présence

À côté de chaque nom, un point et un mot indiquent si la personne est **en ligne**, **absent** ou **hors ligne**. Une
personne est en ligne tant qu'une page de Tidhold est ouverte et visible chez elle. Elle est ensuite considérée comme
absente pendant 15 minutes au plus. Si quelqu'un a choisi de masquer sa présence sur la
[page de son compte](14-account.fr.md), aucun état ne s'affiche. Vous ne voyez la présence que des personnes à qui
vous pouvez écrire.

## Des programmes dans la discussion

Un nom suivi de **Service** est un programme, comme Home Assistant, ajouté par un administrateur. Aucune présence ne
s'affiche pour lui. Pour recevoir ses messages, créez une discussion avec lui ou ajoutez-le à une discussion de
groupe : il n'écrit que là où quelqu'un l'a ajouté. Il ne peut ni créer une discussion,
ni inviter qui que ce soit. La personne qui a créé une discussion de groupe peut le retirer comme n'importe quel membre.
Voir [Comptes de service](16-admin-users.fr.md#comptes-de-service).

## Remarques

- Les nouveaux messages s'affichent sans que vous ayez à recharger la page. L'entrée **Discussion** de la barre latérale
  indique le nombre de messages non lus.
- L'administrateur décide qui apparaît dans la liste : tous les comptes, ou seulement les personnes qui font partie d'un
  même groupe que vous. Les comptes désactivés n'y apparaissent jamais.
- Un message compte au plus 4 000 caractères, et une discussion au plus 50 personnes. Voir
  [Discussion](../configuration.fr.md#discussion) dans la référence de la configuration.
- Personne ne peut supprimer un message ou une discussion, pas même son auteur. Les messages sont conservés tant que
  l'administrateur n'a pas fixé de durée de conservation. Une fois cette durée fixée, le serveur supprime les messages
  plus anciens. Voir `Tidhold:Chat:RetentionDays` dans [Discussion](../configuration.fr.md#discussion).
- La discussion n'apparaît que si l'administrateur la laisse activée.

---

[← Activité](12-activity.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Votre compte →](14-account.fr.md)
