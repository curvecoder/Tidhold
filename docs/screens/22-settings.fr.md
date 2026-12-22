# Administration : réglages

[← Administration : réseaux autorisés](21-allowed-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](23-diagnostics.fr.md)

![L'onglet des réglages avec ses repères numérotés](../images/screens/settings-annotated.fr.png)

L'onglet des réglages présente tous les réglages du serveur, avec une courte description, leur valeur et l'origine de
cette valeur. Chaque réglage est décrit en détail dans la [référence de la configuration](../configuration.fr.md).

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Filtrer** | N'affiche que les réglages dont le nom, la description ou la valeur contient le texte saisi, ici `RetentionDays`. |
| <kbd>2</kbd> | Nom du réglage | Le nom et le rôle du réglage, l'origine de sa valeur (**Par défaut**, **Fichier de réglages** ou **Modifié ici**), et si une modification ne prend effet qu'après un redémarrage. **Mot de passe requis** signale un réglage sensible. |
| <kbd>3</kbd> | Valeur | La valeur en vigueur. |
| <kbd>4</kbd> | Modification | Un champ pour modifier la valeur, avec **Enregistrer** et **Rétablir**. **Fichier de réglages uniquement** signale un réglage qui ne se modifie pas ici, suivi de la raison. |

## Remarques

- Une valeur modifiée ici prime sur le fichier de réglages. **Rétablir** revient à la valeur du fichier de réglages.
- Certains réglages ne se modifient que dans le fichier de réglages, avec la raison affichée à côté. Ce sont ceux qui
  déterminent l'emplacement des données, qui peut joindre le serveur, quels programmes sont lancés et où partent les
  alertes.
- Modifier un réglage sensible affaiblit une protection ou supprime des données des utilisateurs. C'est le cas du
  verrouillage après des échecs de connexion, de la limite de requêtes ou de la durée de conservation de la corbeille,
  visibles ici. La première fois que vous enregistrez ou rétablissez l'un d'eux, une fenêtre vous demande votre mot de
  passe et le code de votre application d'authentification, ou votre clé d'accès. Par défaut, cette confirmation reste
  valable cinq minutes. Les autres administrateurs voient chaque modification dans leur fil d'activité. Voir
  [Réglages changés dans l'administration](../configuration.fr.md#réglages-changés-dans-ladministration).
- Certaines modifications ne prennent effet qu'après un redémarrage. L'onglet affiche alors **Redémarrer le serveur**.
  Un redémarrage interrompt les envois et les téléchargements en cours. Le serveur est de nouveau disponible au bout de
  quelques secondes.

---

[← Administration : réseaux autorisés](21-allowed-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : diagnostic →](23-diagnostics.fr.md)
