# Administration : réseaux autorisés

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réglages →](22-settings.fr.md)

![L'onglet des réseaux autorisés avec ses repères numérotés](../images/screens/allowed-networks-annotated.fr.png)

Cet onglet vous permet de choisir les réseaux depuis lesquels Tidhold répond. Au départ, les deux listes sont vides et
tous les réseaux sont autorisés. Quel que soit le contenu des listes, les liens que vous envoyez restent accessibles à
tous.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Votre adresse | L'adresse que Tidhold voit pour vous. Toute liste non vide doit la contenir. |
| <kbd>2</kbd> | **Administration** | Si cette liste n'est pas vide, les écrans d'administration ne répondent qu'à ces réseaux. |
| <kbd>3</kbd> | **Espace connecté** | Si cette liste n'est pas vide, la connexion et toutes les pages des utilisateurs connectés ne répondent qu'à ces réseaux. |
| <kbd>4</kbd> | Un réseau autorisé | Un réseau, par exemple `192.168.68.0/24`, ou une adresse seule. |
| <kbd>5</kbd> | **Retirer** | Retire le réseau de la liste. |
| <kbd>6</kbd> | **Réseau ou adresse** | Le réseau à ajouter. |
| <kbd>7</kbd> | **Ajouter** | Ajoute le réseau à la liste. |
| <kbd>8</kbd> | **Ajouter mon adresse** | Ajoute l'adresse affichée en haut de l'onglet. |

## Remarques

- Chaque modification vous demande de nouveau votre mot de passe et votre second facteur. Elle apparaît ensuite dans
  l'activité des autres administrateurs.
- Tidhold refuse une liste qui ne contient pas votre propre adresse, pour que vous ne vous fermiez pas l'accès.
- Si le fichier de réglages définit les réseaux de l'administration, ce sont eux qui s'appliquent. L'onglet se contente
  alors de les afficher.
- Les liens partagés, les liens de dépôt et les contrôles d'état restent accessibles depuis n'importe quel réseau.
- Si vous perdez l'accès après un changement d'adresse, exécutez `tidholdctl allowed-networks clear` sur le serveur.
  Voir [Réseaux autorisés](../configuration.fr.md#réseaux-autorisés) dans la référence de la configuration.

---

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réglages →](22-settings.fr.md)
