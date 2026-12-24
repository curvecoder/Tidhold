# Page des liens publics

[← Liens de dépôt](11-drop-links.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Activité →](12-activity.fr.md)

La page **Liens publics** rassemble tous les liens que vous avez créés, liens de partage comme liens de dépôt. Vous
l'ouvrez depuis l'entrée **Liens publics** de la barre latérale.

![La page des liens publics avec ses repères numérotés](../images/screens/links-page-annotated.fr.png)

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Liens publics** | Ouvre cette page depuis la barre latérale. |
| <kbd>2</kbd> | **Afficher** | Montre tous les liens, seulement ceux qui sont encore valides ou seulement ceux qui ont expiré. Les liens valides viennent en tête, à commencer par celui qui expire le plus tôt. |
| <kbd>3</kbd> | Fichier ou dossier | Ce que le lien permet d'atteindre. Un clic ouvre le dossier qui contient le fichier, ou le dossier lui-même pour un lien vers un dossier. |
| <kbd>4</kbd> | **Type** | **Lien de partage** quand les visiteurs peuvent télécharger, **Lien de dépôt** quand ils peuvent envoyer des fichiers. |
| <kbd>5</kbd> | **Expire le** | Le moment où le lien cesse de fonctionner. Les colonnes voisines **Créé le**, **Mot de passe** et **Utilisation** indiquent la date de création, la présence d'un mot de passe, et le nombre de téléchargements ou ce que le lien a déjà reçu. |
| <kbd>6</kbd> | **État** | **Actif**, **Limite atteinte** quand les téléchargements ou le volume autorisé sont épuisés, ou **Expiré**. |
| <kbd>7</kbd> | **Prolonger** | Affiche un champ de date pour choisir une nouvelle date d'expiration, entre demain et la durée maximale permise par le serveur. **Enregistrer** l'applique. Un lien expiré se remet alors à fonctionner. |
| <kbd>8</kbd> | **Supprimer** | Supprime le lien après confirmation. Son adresse cesse aussitôt de fonctionner. |

## Sur un téléphone

![La page des liens publics sur un téléphone avec ses repères numérotés](../images/screens/phone-links-annotated.fr.png)

Chaque lien devient une carte où chaque valeur figure sous son intitulé : le fichier ou le dossier <kbd>1</kbd>, la date
d'expiration <kbd>2</kbd> et les boutons <kbd>3</kbd>.

## Remarques

- L'adresse d'un lien ne s'affiche qu'une fois, au moment de sa création. La page ne peut donc pas la copier de nouveau.
  Pour renvoyer un lien, créez-en un nouveau depuis le fichier ou le dossier. Voir [Liens publics](10-public-links.fr.md).
- Un lien expiré reste affiché 30 jours, sauf si l'administrateur a choisi un autre délai, pour que vous puissiez le
  prolonger. Le serveur supprime ensuite le lien. Le fichier ou le dossier qu'il ouvrait reste en place, tout comme
  les fichiers reçus par un lien de dépôt.
- Une nouvelle date d'expiration obéit à la même règle qu'un nouveau lien : 90 jours au plus par défaut, à compter
  d'aujourd'hui. Voir [Liens publics](../configuration.fr.md#liens-publics) dans la référence de la configuration.
- Un lien vers un fichier ou un dossier supprimé en dehors de Tidhold ne peut pas être prolongé. Supprimez-le et créez-en
  un nouveau.
- La page affiche au plus 1000 liens, ceux qui expirent le plus tard. Un message le signale quand certains n'y
  figurent pas.
- Seuls vos propres liens apparaissent, et personne d'autre ne les voit.

---

[← Liens de dépôt](11-drop-links.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Activité →](12-activity.fr.md)
