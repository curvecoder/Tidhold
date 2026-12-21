# Administration : réglages

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](22-diagnostics.fr.md)

![L'onglet des réglages avec ses repères numérotés](../images/screens/settings-annotated.fr.png)

L'onglet des réglages montre chaque réglage du serveur, avec sa valeur et l'origine de cette valeur. Le sens de chaque
réglage est dans la [référence de la configuration](../configuration.fr.md).

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Filtrer** | Montre seulement les réglages dont le nom ou la valeur contient le texte, ici `RetentionDays`. |
| <kbd>2</kbd> | Nom du réglage | Le nom, l'origine de sa valeur (**Par défaut**, **Fichier de réglages** ou **Modifié ici**), et si un changement s'applique après un redémarrage. |
| <kbd>3</kbd> | Valeur | La valeur utilisée. |
| <kbd>4</kbd> | Modification | Un champ pour changer la valeur, avec **Enregistrer** et **Rétablir**. **Fichier de réglages uniquement** signale un réglage qui ne peut pas être changé ici. |

## Remarques

- Une valeur changée ici l'emporte sur le fichier de réglages. **Rétablir** revient à la valeur du fichier de réglages.
- Les réglages qui décident qui atteint le serveur, où vivent les données et quels programmes s'exécutent ne peuvent
  être changés que dans le fichier de réglages. Voir
  [Réglages changés dans l'administration](../configuration.fr.md#réglages-changés-dans-ladministration).
- Certains changements s'appliquent après un redémarrage. L'onglet affiche alors **Redémarrer le serveur**. Un
  redémarrage coupe les envois et les téléchargements en cours, et le serveur revient en quelques secondes.

---

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](22-diagnostics.fr.md)
