# Administration : réglages

[← Administration : réseaux autorisés](21-allowed-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](23-diagnostics.fr.md) · [English version](22-settings.md)

![L'onglet des réglages avec ses repères numérotés](../images/screens/settings-annotated.fr.png)

Cet onglet montre tous les réglages du serveur. Pour chacun, vous voyez une courte description, sa valeur et d'où elle
vient. Les explications détaillées se trouvent dans la [référence de la configuration](../configuration.fr.md).

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Filtrer** | Saisissez un mot pour ne garder que les réglages qui le contiennent dans leur nom, leur description ou leur valeur, ici `RetentionDays`. |
| <kbd>2</kbd> | Nom du réglage | Le nom du réglage et son rôle. Vous voyez aussi d'où vient sa valeur (**Par défaut**, **Fichier de réglages** ou **Modifié ici**), et s'il faut redémarrer pour qu'un changement s'applique. **Mot de passe requis** signale un réglage sensible. |
| <kbd>3</kbd> | Valeur | La valeur utilisée en ce moment. |
| <kbd>4</kbd> | Modification | Saisissez une nouvelle valeur, puis cliquez sur **Enregistrer**. **Rétablir** revient à la valeur du fichier de réglages. La mention **Fichier de réglages uniquement** signale un réglage que vous ne pouvez pas modifier ici, et vous dit pourquoi. |

## Remarques

- La valeur que vous saisissez ici l'emporte sur celle du fichier de réglages. Pour revenir à cette dernière, cliquez
  sur **Rétablir**.
- Quelques réglages ne se changent que dans le fichier de réglages : ceux qui décident où sont les données, qui peut
  joindre le serveur, quels programmes se lancent et où partent les alertes. La raison est affichée à côté de chacun.
- Un réglage est dit sensible quand le modifier peut affaiblir une protection ou supprimer des données d'utilisateurs.
  C'est le cas, par exemple, du verrouillage après des échecs de connexion, de la limite de requêtes et de la durée de
  conservation de la corbeille. Quand vous modifiez ou rétablissez un tel réglage, une fenêtre vous demande votre mot de
  passe et le code de votre application d'authentification, ou votre clé d'accès. Par défaut, Tidhold ne vous les
  redemande pas pendant cinq minutes. Les autres administrateurs voient chaque changement dans leur activité. Voir
  [Réglages changés dans l'administration](../configuration.fr.md#réglages-changés-dans-ladministration).
- Certains changements ne s'appliquent qu'après un redémarrage. L'onglet affiche alors **Redémarrer le serveur**. Le
  redémarrage dure quelques secondes et coupe les envois et les téléchargements en cours.

---

[← Administration : réseaux autorisés](21-allowed-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](23-diagnostics.fr.md)
