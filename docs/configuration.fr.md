# Référence de la configuration

Toute valeur qu'un administrateur peut avoir à changer est un réglage. Tidhold les lit, par priorité croissante, dans :

1. `appsettings.json` à côté de l'exécutable, qui liste chaque réglage avec sa valeur par défaut ;
2. `appsettings.<Environnement>.json`, s'il existe ;
3. les variables d'environnement, avec `__` à la place de `:` (par exemple `Tidhold__Storage__DataDirectory=/var/lib/tidhold`) ;
4. les arguments de la ligne de commande (`--Tidhold:Storage:DataDirectory=/var/lib/tidhold`).

Tidhold vérifie les réglages au démarrage. Une valeur absente ou invalide arrête le démarrage avec un message qui nomme le réglage.

Les durées s'écrivent au format `[j.]hh:mm:ss` : `00:01:00` vaut une minute, `365.00:00:00` vaut 365 jours.

## Stockage

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Storage:DataDirectory` | aucun, obligatoire | Dossier où Tidhold garde ses données. Créé au démarrage s'il manque ; le démarrage s'arrête s'il n'est pas accessible en écriture. |
| `Tidhold:Storage:MinimumFreeSpaceMegabytes` | `1024` | Sous cet espace libre sur le disque du dossier de données, `/health/ready` indique `Degraded`. `0` désactive l'alerte. |

## Base de données

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Database:FileName` | `tidhold.db` | Fichier de la base SQLite dans le dossier de données. Un nom seul, sans dossier. Si le fichier disparaît pendant que le serveur tourne, `/health/ready` répond `Unhealthy` et aucune base vide n'est créée à sa place. |
| `Tidhold:Database:BackupDirectory` | `backups` dans le dossier de données | Dossier où la base est copiée avant qu'une mise à jour change son schéma. Le placer sur un autre disque permet de survivre à la perte du disque de données. |
| `Tidhold:Database:BackupsToKeep` | `10` | Nombre de copies gardées ; les plus anciennes sont supprimées après chaque nouvelle copie. Au moins `1`, puisque la copie est ce qui permet le retour arrière. |

## Reverse proxy

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:ReverseProxy:KnownProxies` | vide | Adresses IP des proxys autorisés à envoyer `X-Forwarded-For` et `X-Forwarded-Proto`, comme Nginx Proxy Manager. |
| `Tidhold:ReverseProxy:KnownNetworks` | vide | Idem, sous forme de plages CIDR (`172.18.0.0/16`). |
| `Tidhold:ReverseProxy:ForwardLimit` | `1` | Nombre de proxys devant Tidhold, comptés depuis le plus proche. Mettre `2` pour un CDN devant Nginx Proxy Manager, et déclarer les deux. |

Tant que les deux sont vides, les en-têtes transmis sont ignorés et chaque requête est comptée pour l'adresse de sa connexion TCP. Si une adresse non déclarée envoie `X-Forwarded-For`, Tidhold écrit un avertissement unique qui la nomme : derrière un proxy, cette adresse doit être déclarée, sinon tous les clients partagent une seule limite.

## Limitation de débit

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:RateLimiting:PermitLimit` | `300` | Requêtes qu'une adresse cliente peut envoyer par fenêtre. |
| `Tidhold:RateLimiting:Window` | `00:01:00` | Durée de la fenêtre. Un client refusé reçoit `429` avec `Retry-After` égal à cette durée en secondes. |
| `Tidhold:RateLimiting:ExemptPaths` | vide | Préfixes de chemins jamais limités, chacun commençant par `/`. Les contrôles de santé sont limités comme tout chemin par défaut, puisque le proxy les rend accessibles depuis Internet. Une entrée vide ou `/` seul arrête le démarrage. |
| `Tidhold:RateLimiting:Ipv6PrefixLength` | `64` | Les clients IPv6 sont comptés par réseau de cette longueur de préfixe, car une connexion domestique reçoit un /64 entier et pourrait changer d'adresse. |

## Journal de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Security:LogFile` | `logs/security.log` sous le dossier de données | Fichier lu par fail2ban ou CrowdSec. Voir [fail2ban](operations/fail2ban.fr.md). |
| `Tidhold:Security:MaximumPathLength` | `256` | Longueur maximale du chemin de requête gardé dans une ligne, comptée après encodage, pour qu'un client ne remplisse pas le disque avec des URL longues. |
| `Tidhold:Security:EventInterval` | `00:01:00` | Un seul événement d'un type est écrit par client et par intervalle. `00:00:00` écrit chaque événement. |
| `Tidhold:Security:TrackedClients` | `10000` | Clients mémorisés pendant l'intervalle. Quand tous sont récents, les événements des nouveaux clients sont tout de même écrits. |
| `Tidhold:Security:QueueCapacity` | `1000` | Lignes en attente d'écriture. Au-delà, les nouvelles lignes sont abandonnées, et le journal de l'application indique combien. |

## Contrôles de santé

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Health:CacheDuration` | `00:00:05` | Durée pendant laquelle une réponse de disponibilité saine est réutilisée, pour qu'une interrogation répétée ne refasse pas le travail sur le disque. `00:00:00` désactive le cache. |

## En-têtes de sécurité

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:SecurityHeaders` | voir `appsettings.json` | En-têtes ajoutés à chaque réponse, une entrée par nom d'en-tête. Une valeur remplace celle par défaut, une valeur vide retire l'en-tête, un nouveau nom ajoute un en-tête. |

La `Content-Security-Policy` par défaut n'autorise rien venant d'une autre origine. L'assouplir permet à un script injecté dans une page de joindre d'autres sites.

## HSTS

Envoyé sur les réponses HTTPS hors de l'environnement `Development`.

| Réglage | Défaut | Description |
|---------|--------|-------------|
| `Tidhold:Hsts:MaxAge` | `365.00:00:00` | Durée pendant laquelle les navigateurs refusent le HTTP simple pour le domaine. |
| `Tidhold:Hsts:IncludeSubDomains` | `false` | Étend la règle à tous les sous-domaines. À n'activer que si tous servent du HTTPS. |
| `Tidhold:Hsts:Preload` | `false` | Permet d'inscrire le domaine dans la liste de préchargement des navigateurs, difficile à annuler. |
