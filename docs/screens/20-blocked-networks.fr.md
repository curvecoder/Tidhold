# Administration : réseaux bloqués

[← Administration : stockage](19-storage.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux autorisés →](21-allowed-networks.fr.md)

![L'onglet des réseaux bloqués avec ses repères numérotés](../images/screens/blocked-networks-annotated.fr.png)

Tidhold refuse d'emblée les requêtes d'un réseau bloqué. Vous pouvez par exemple bloquer une adresse qui essaie sans
relâche des mots de passe.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Réseau ou adresse** | Une adresse, par exemple `203.0.113.7`, ou un réseau, par exemple `203.0.113.0/24`. |
| <kbd>2</kbd> | **Motif** | Une note à l'intention des autres administrateurs. |
| <kbd>3</kbd> | **Durée** | 1 heure, 1 jour, 7 jours, 30 jours ou sans fin. |
| <kbd>4</kbd> | **Bloquer** | Bloque le réseau immédiatement. |
| <kbd>5</kbd> | Un réseau bloqué | Le réseau, le motif, ainsi que le début et la fin du blocage. |
| <kbd>6</kbd> | **Débloquer** | Lève le blocage, après confirmation. Les requêtes de ce réseau sont de nouveau acceptées. |
| <kbd>7</kbd> | **Automatique** | Un bannissement posé par Tidhold lui-même, avec les verrouillages de connexion qui l'ont déclenché. |

## Remarques

- Vous ne pouvez bloquer ni votre propre adresse, ni celle du reverse proxy. Ainsi, vous ne risquez pas de vous fermer
  l'accès.
- Une adresse verrouillée 3 fois en 24 heures à cause d'échecs de connexion est bannie pendant 30 jours, sans
  intervention de votre part. Un bannissement automatique se lève comme n'importe quel blocage. L'adresse de bouclage, le
  proxy et les [réseaux autorisés](21-allowed-networks.fr.md) ne sont jamais bannis. Voir
  [Bannissements automatiques](../configuration.fr.md#bannissements-automatiques).
- Derrière un reverse proxy, Tidhold ne voit la véritable adresse du client qu'une fois le proxy déclaré. L'onglet
  [Diagnostic](23-diagnostics.fr.md) vous indique si c'est le cas.
- Voir [Liste de blocage](../configuration.fr.md#liste-de-blocage) dans la référence de la configuration.

---

[← Administration : stockage](19-storage.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux autorisés →](21-allowed-networks.fr.md)
