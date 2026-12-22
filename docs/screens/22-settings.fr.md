# Administration : réglages

[← Administration : réseaux autorisés](21-allowed-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](23-diagnostics.fr.md)

![L'onglet des réglages avec ses repères numérotés](../images/screens/settings-annotated.fr.png)

L'onglet des réglages montre chaque réglage du serveur, avec une courte description, sa valeur et l'origine de cette
valeur. Le détail de chaque réglage est dans la [référence de la configuration](../configuration.fr.md).

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Filtrer** | Montre seulement les réglages dont le nom, la description ou la valeur contient le texte, ici `RetentionDays`. |
| <kbd>2</kbd> | Nom du réglage | Le nom, le rôle du réglage, l'origine de sa valeur (**Par défaut**, **Fichier de réglages** ou **Modifié ici**), et si un changement s'applique après un redémarrage. **Mot de passe requis** signale un réglage sensible. |
| <kbd>3</kbd> | Valeur | La valeur utilisée. |
| <kbd>4</kbd> | Modification | Un champ pour changer la valeur, avec **Enregistrer** et **Rétablir**. **Fichier de réglages uniquement** signale un réglage qui ne se change pas ici, avec la raison. |

## Remarques

- Une valeur changée ici l'emporte sur le fichier de réglages. **Rétablir** revient à la valeur du fichier de réglages.
- Les réglages qui fixent l'emplacement des données, l'accès au serveur, les programmes lancés et la destination des
  alertes ne se changent que dans le fichier de réglages. La raison est affichée à côté.
- Un réglage sensible affaiblit une protection ou efface des données quand on le modifie, comme le blocage des
  connexions, la limite de requêtes ou la durée de conservation de la corbeille montrée ici. La première fois que vous en enregistrez ou en rétablissez un, une fenêtre demande votre mot de passe et
  le code de votre application d'authentification, ou votre clé d'accès. Cette confirmation vaut cinq minutes par
  défaut. Les autres administrateurs voient chaque changement dans leur fil d'activité. Voir
  [Réglages changés dans l'administration](../configuration.fr.md#réglages-changés-dans-ladministration).
- Certains changements s'appliquent après un redémarrage. L'onglet affiche alors **Redémarrer le serveur**. Un
  redémarrage coupe les envois et les téléchargements en cours, et le serveur revient en quelques secondes.

---

[← Administration : réseaux autorisés](21-allowed-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](23-diagnostics.fr.md)
