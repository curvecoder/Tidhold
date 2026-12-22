# Administration : diagnostic

[← Administration : réglages](22-settings.fr.md) · [Guide utilisateur](../user-guide.fr.md)

![L'onglet du diagnostic avec ses repères numérotés](../images/screens/diagnostics-annotated.fr.png)

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | Faits | Version, heure de démarrage, mémoire, environnement d'exécution, dossier de données, façon dont les requêtes atteignent le serveur à travers le proxy, aperçus et erreurs récentes. |
| <kbd>2</kbd> | **Contrôles** | Les contrôles d'état du serveur : dossier de données, base de données, espace libre et emplacements de stockage. |
| <kbd>3</kbd> | **Télécharger le rapport** | Télécharge ces faits sous forme de fichier. Le rapport ne contient aucun mot de passe ni jeton : vous pouvez le joindre à une question. |
| <kbd>4</kbd> | **Actualiser** | Relance les contrôles. |
| <kbd>5</kbd> | **Notifications** | Où vont les alertes. **Envoyer une notification de test** vérifie chaque canal. |

## Remarques

- La ligne **Proxy** indique si le serveur fait confiance au reverse proxy placé devant lui. Quand elle dit qu'un proxy
  n'est pas approuvé, tous les clients partagent une même adresse, ce qui affaiblit la protection contre les essais de
  mots de passe. Voir [Reverse proxy](../configuration.fr.md#reverse-proxy) dans la référence de la configuration.
- Quand une mise à jour a échoué et que le serveur est revenu à la version précédente, une ligne **Dernière mise à
  jour** l'indique.
- Les alertes et leurs canaux sont décrits dans [Diagnostic et notifications](../operations/notifications.fr.md).

---

[← Administration : réglages](22-settings.fr.md) · [Guide utilisateur](../user-guide.fr.md)
