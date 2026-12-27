# Administration : réseaux bloqués

[← Administration : stockage](19-storage.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux autorisés →](21-allowed-networks.fr.md) · [English version](20-blocked-networks.md)

![L'onglet des réseaux bloqués avec ses repères numérotés](../images/screens/blocked-networks-annotated.fr.png)

Tidhold refuse toutes les requêtes qui viennent d'un réseau bloqué. Vous pouvez ainsi arrêter une adresse qui essaie des
mots de passe sans relâche.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Réseau ou adresse** | Une adresse, par exemple `203.0.113.7`, ou un réseau, par exemple `203.0.113.0/24`. |
| <kbd>2</kbd> | **Motif** | Une note pour les autres administrateurs. |
| <kbd>3</kbd> | **Durée** | 1 heure, 1 jour, 7 jours, 30 jours ou sans fin. |
| <kbd>4</kbd> | **Bloquer** | Bloque le réseau immédiatement. |
| <kbd>5</kbd> | Un réseau bloqué | Le réseau, le motif, le début et la fin du blocage. |
| <kbd>6</kbd> | **Débloquer** | Met fin au blocage, après confirmation. Tidhold accepte de nouveau les requêtes de ce réseau. |
| <kbd>7</kbd> | **Automatique** | Un bannissement décidé par Tidhold, avec les verrouillages de connexion qui en sont la cause. |

## Remarques

- Vous ne pouvez bloquer ni votre propre adresse, ni celle du reverse proxy. Vous ne risquez donc pas de vous retrouver
  dehors.
- Tidhold bannit de lui-même, pendant 30 jours, une adresse verrouillée 3 fois en 24 heures après des échecs de
  connexion. Vous pouvez lever ce bannissement comme n'importe quel blocage. L'adresse de bouclage, le proxy et les
  [réseaux autorisés](21-allowed-networks.fr.md) ne sont jamais bannis. Voir
  [Bannissements automatiques](../configuration.fr.md#bannissements-automatiques).
- Derrière un reverse proxy, Tidhold ne connaît la vraie adresse des visiteurs que si vous avez déclaré ce proxy.
  L'onglet [Diagnostic](23-diagnostics.fr.md) vous dit si c'est fait.
- Les réglages sont décrits dans [Liste de blocage](../configuration.fr.md#liste-de-blocage), dans la référence de la
  configuration.

---

[← Administration : stockage](19-storage.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Administration : réseaux autorisés →](21-allowed-networks.fr.md)
