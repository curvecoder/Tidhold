# Administration : réseaux autorisés

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réglages →](22-settings.fr.md) · [English version](21-allowed-networks.md)

![L'onglet des réseaux autorisés avec ses repères numérotés](../images/screens/allowed-networks-annotated.fr.png)

Vous choisissez ici les réseaux auxquels Tidhold répond. Au départ, les deux listes sont vides et tous les réseaux sont
autorisés. Les liens que vous envoyez restent ouverts à tous, même si vous remplissez ces listes.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Votre adresse | L'adresse avec laquelle Tidhold vous voit. Une liste qui n'est pas vide doit la contenir, seule ou dans un réseau. |
| <kbd>2</kbd> | **Administration** | Les seuls réseaux qui peuvent ouvrir les écrans d'administration. Si la liste est vide, tous le peuvent. |
| <kbd>3</kbd> | **Espace connecté** | Les seuls réseaux d'où l'on peut se connecter et utiliser son compte. Si la liste est vide, tous le peuvent. |
| <kbd>4</kbd> | Un réseau autorisé | Un réseau, par exemple `192.168.1.0/24`, ou une adresse seule. |
| <kbd>5</kbd> | **Retirer** | Retire le réseau de la liste. |
| <kbd>6</kbd> | **Réseau ou adresse** | Le réseau à ajouter. |
| <kbd>7</kbd> | **Ajouter** | Ajoute le réseau à la liste. |
| <kbd>8</kbd> | **Ajouter mon adresse** | Ajoute l'adresse affichée en haut de l'onglet. |

## Remarques

- À chaque modification, Tidhold vous redemande votre mot de passe et votre second facteur. Les autres administrateurs
  voient ensuite le changement dans leur activité.
- Une liste où votre propre adresse ne figure pas est refusée. Vous ne risquez donc pas de vous retrouver dehors.
- Si les réseaux de l'administration sont définis dans le fichier de réglages, ce sont eux qui comptent. L'onglet les
  affiche, mais vous ne pouvez pas les modifier ici.
- Les liens partagés, les liens de dépôt et les contrôles d'état répondent toujours à tous les réseaux.
- Si votre adresse change et que vous n'avez plus accès à Tidhold, lancez `tidholdctl allowed-networks clear` sur le
  serveur. Voir [Réseaux autorisés](../configuration.fr.md#réseaux-autorisés) dans la référence de la configuration.

---

[← Administration : réseaux bloqués](20-blocked-networks.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réglages →](22-settings.fr.md)
