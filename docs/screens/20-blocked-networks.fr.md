# Administration : réseaux bloqués

[← Administration : stockage](19-storage.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux autorisés →](21-allowed-networks.fr.md)

![L'onglet des réseaux bloqués avec ses repères numérotés](../images/screens/blocked-networks-annotated.fr.png)

Les requêtes d'un réseau bloqué sont refusées avant toute autre chose. Servez-vous-en par exemple contre une adresse qui
essaie des mots de passe sans cesse.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Réseau ou adresse** | Une adresse telle que `203.0.113.7`, ou un réseau tel que `203.0.113.0/24`. |
| <kbd>2</kbd> | **Motif** | Une note pour les autres administrateurs. |
| <kbd>3</kbd> | **Durée** | 1 heure, 1 jour, 7 jours, 30 jours, ou sans fin. |
| <kbd>4</kbd> | **Bloquer** | Bloque le réseau aussitôt. |
| <kbd>5</kbd> | Un réseau bloqué | Le réseau, le motif, le début et la fin du blocage. |
| <kbd>6</kbd> | **Débloquer** | Retire le blocage, après une confirmation. Les requêtes de ce réseau sont de nouveau acceptées. |
| <kbd>7</kbd> | **Automatique** | Un bannissement ajouté par Tidhold lui-même, avec les blocages de connexion qui l'ont provoqué. |

## Remarques

- Votre propre adresse et l'adresse du reverse proxy ne peuvent pas être bloquées, pour que vous ne puissiez pas vous
  enfermer dehors.
- Une adresse bloquée 3 fois en 24 heures pour des connexions ratées est bannie pour 30 jours, sans intervention de
  personne. Un bannissement automatique se lève comme les autres. L'adresse de bouclage, le proxy et les
  [réseaux autorisés](21-allowed-networks.fr.md) ne sont jamais bannis. Voir
  [Bannissements automatiques](../configuration.fr.md#bannissements-automatiques).
- Derrière un reverse proxy, l'adresse contrôlée n'est la vraie adresse du client qu'une fois le proxy déclaré. L'onglet
  [Diagnostic](23-diagnostics.fr.md) indique si c'est le cas.
- Voir [Liste de blocage](../configuration.fr.md#liste-de-blocage) dans la référence de la configuration.

---

[← Administration : stockage](19-storage.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux autorisés →](21-allowed-networks.fr.md)
