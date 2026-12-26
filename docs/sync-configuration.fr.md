# Réglages de Tidhold Sync

Tidhold Sync fonctionne sans rien régler. Les réglages sont lus dans cet ordre, et la dernière valeur trouvée l'emporte :

1. `tidhold-sync.json`, livré avec le programme. Il contient tous les réglages avec leur valeur par défaut. Une mise à jour le remplace, donc ne le modifiez pas.
2. `settings.json`, à créer à côté des profils : `%APPDATA%\tidhold-sync` sous Windows, `~/.config/tidhold-sync` sous Linux.
3. Les variables d'environnement, par exemple `TidholdSync__RoundInterval`.

Pour changer un seul réglage, le fichier ressemble à ceci :

```json
{
  "TidholdSync": {
    "RoundInterval": "00:15:00"
  }
}
```

Une valeur incorrecte arrête le programme au démarrage, avec un message qui nomme le réglage. Un réglage qui n'existe pas aussi. Les durées s'écrivent `heures:minutes:secondes`, avec les jours avant un point : `1.00:00:00` vaut un jour.

| Réglage | Défaut | Effet |
|---|---|---|
| `StateFolder` | vide | Dossier où Tidhold Sync garde son état : les fichiers déjà connus, les envois en cours, et le mot de passe d’application quand l’ordinateur n’a pas de trousseau. Vide, il s’agit de `%LOCALAPPDATA%\tidhold-sync` sous Windows et de `~/.local/share/tidhold-sync` sous Linux. Changez-le dans les réglages de l’application, qui déplace aussi son contenu. Pour le changer ici, arrêtez Tidhold Sync et déplacez le contenu vous-même. Choisissez un dossier qui n’est pas synchronisé. |
| `IgnoredNames` | `~$*\|~*.tmp\|.~lock.*#\|*.part\|*.crdownload\|Thumbs.db\|desktop.ini\|.DS_Store\|._*\|.directory` | Noms qui restent sur l'ordinateur et ne sont jamais envoyés, séparés par `\|`, sans tenir compte des majuscules. `*` remplace n'importe quels caractères. |
| `SettleTime` | `00:00:02` | Durée pendant laquelle un fichier doit rester inchangé avant d'être envoyé, pour ne pas envoyer un fichier en cours d'écriture. |
| `RoundInterval` | `00:05:00` | Délai entre deux comparaisons quand aucun changement n'a été signalé. Au moins 5 secondes. |
| `FullListingInterval` | `1.00:00:00` | Délai entre deux lectures complètes du serveur, qui trouvent ce qui a été modifié directement sur son disque. Pas plus court que `RoundInterval`. |
| `MaximumFolderListings` | `20` | Nombre de dossiers modifiés lus un par un. Au-delà, tout le contenu du serveur est lu en une seule requête, pour éviter que le serveur refuse des requêtes trop nombreuses. Au moins 1. |
| `RetryDelay` | `00:00:30` | Attente avant un nouvel essai quand le serveur ou le dossier ne répond pas. Au moins 5 secondes. |
| `RequestTimeout` | `00:02:00` | Silence le plus long accepté du serveur pendant une requête. Un transfert qui avance n'est jamais coupé. Au moins 5 secondes. |
| `ConnectionLifetime` | `00:05:00` | Durée après laquelle une connexion est refaite, pour remarquer un changement d'adresse du serveur. Au moins 5 secondes. |
| `PartsFromBytes` | `16777216` | Taille à partir de laquelle un fichier est envoyé en plusieurs parties, ce qui permet de reprendre un envoi interrompu. Au moins 65536. |
| `TransferBufferBytes` | `131072` | Mémoire utilisée pour lire et écrire les fichiers pendant un transfert, entre 4096 et 16777216. |
| `MaximumDeletions` | `500` | Nombre de suppressions d'un coup au-delà duquel la synchronisation s'arrête et demande l'accord. |
| `MaximumDeletedPercent` | `50` | Part des fichiers synchronisés, en pour cent, au-delà de laquelle les suppressions demandent aussi un accord. |
| `MinimumDeletionsForPercent` | `10` | Nombre de suppressions en dessous duquel `MaximumDeletedPercent` n'est pas regardé, pour qu'un petit dossier ne demande pas sans arrêt. |
| `SpeedWindow` | `00:00:10` | Durée sur laquelle sont mesurés la vitesse des transferts et le temps restant. Au moins 5 secondes. |
| `ProgressInterval` | `00:00:30` | Délai entre deux lignes d’avancement écrites par `tidhold-sync` pendant l’envoi ou la réception de fichiers. Au moins 5 secondes. |
| `RefreshInterval` | `00:00:00.500` | Délai entre deux mises à jour de l’avancement dans la fenêtre de l’application. Plus long que zéro. |
| `Language` | vide | Langue de l’application, `en` ou `fr`. Vide, elle suit celle du système. Les réglages de l’application la changent. |
| `JournalBytes` | `1048576` | Taille en octets à partir de laquelle le journal de l'application, `journal.log`, passe à un nouveau fichier. Le précédent est gardé sous le nom `journal.1.log`. Au moins 65536. |
| `CheckUpdates` | `true` | L’application cherche elle-même ses mises à jour. Le bouton de ses réglages fonctionne dans tous les cas. |
| `UpdateAddress` | `https://github.com/curvecoder/Tidhold/releases/latest/download/` | Adresse du dossier qui contient les fichiers de la dernière version. Elle doit commencer par `https://`. Quelle que soit l’adresse, un fichier que la clé de publication de Tidhold n’a pas signé est refusé. |
| `UpdateInterval` | `1.00:00:00` | Durée entre deux recherches de mise à jour. Entre une heure et 24 jours. |
| `RecentChanges` | `50` | Nombre de changements récents gardés pour la première page de l’application. Au moins 1. |
| `TrashDays` | `30` | Nombre de jours pendant lesquels un fichier remplacé ou supprimé reste dans la corbeille du dossier synchronisé. Au moins 1. |

`TIDHOLD_SYNC_HOME` est une variable d'environnement à part. Elle regroupe les réglages, les profils et l'état dans un seul dossier, pour un service dont l'utilisateur n'a pas de dossier personnel.
