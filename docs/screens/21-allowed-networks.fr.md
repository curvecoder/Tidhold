# Administration : réseaux autorisés

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réglages →](22-settings.fr.md)

![L'onglet des réseaux autorisés avec ses repères numérotés](../images/screens/allowed-networks-annotated.fr.png)

Cet onglet fixe les réseaux depuis lesquels Tidhold répond. Au départ, les deux listes sont vides et tous les réseaux
passent. Les liens que vous envoyez restent ouverts à tous, quoi que disent les listes.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Votre adresse | L'adresse sous laquelle Tidhold vous voit. Une liste non vide doit la contenir. |
| <kbd>2</kbd> | **Administration** | Si la liste n'est pas vide, l'administration ne répond qu'à ces réseaux. |
| <kbd>3</kbd> | **Espace connecté** | Si la liste n'est pas vide, la connexion et toutes les pages des utilisateurs connectés ne répondent qu'à ces réseaux. |
| <kbd>4</kbd> | Un réseau autorisé | Un réseau comme `192.168.68.0/24`, ou une adresse seule. |
| <kbd>5</kbd> | **Retirer** | Enlève le réseau de la liste. |
| <kbd>6</kbd> | **Réseau ou adresse** | Le réseau à ajouter. |
| <kbd>7</kbd> | **Ajouter** | Ajoute le réseau à la liste. |
| <kbd>8</kbd> | **Ajouter mon adresse** | Ajoute l'adresse affichée en haut. |

## Remarques

- Chaque modification redemande votre mot de passe et votre second facteur. Elle apparaît ensuite dans l'activité des
  autres administrateurs.
- Une liste qui ne contient pas votre adresse est refusée, pour que vous ne vous fermiez pas la porte.
- Si le fichier de réglages indique les réseaux de l'administration, ce sont eux qui s'appliquent, et l'onglet se
  contente de les afficher.
- Les liens partagés, les liens de dépôt et les contrôles de santé restent accessibles de partout.
- Si vous perdez l'accès après un changement d'adresse, lancez `tidholdctl allowed-networks clear` sur le serveur. Voir
  [Réseaux autorisés](../configuration.fr.md#réseaux-autorisés) dans la référence de la configuration.

---

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réglages →](22-settings.fr.md)
