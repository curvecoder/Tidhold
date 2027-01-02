# Réglages de Tidhold Sync

[Documentation](README.fr.md) · [English version](sync-configuration.md)

Tidhold Sync fonctionne sans rien régler. Si vous voulez quand même changer un réglage, écrivez-le dans votre propre
fichier. Tidhold Sync lit ses réglages dans l'ordre suivant, et la dernière valeur trouvée l'emporte :

1. `tidhold-sync.json`, livré avec le programme. Il contient tous les réglages avec leur valeur par défaut. Ne le
   modifiez pas, car chaque mise à jour le remplace.
2. `settings.json`, le fichier à créer pour vos propres valeurs. Placez-le à côté des profils : dans
   `%APPDATA%\tidhold-sync` sous Windows, dans `~/.config/tidhold-sync` sous Linux.
3. Les variables d'environnement, par exemple `TidholdSync__RoundInterval`.

Votre fichier ne contient que ce que vous changez, par exemple :

```json
{
  "TidholdSync": {
    "RoundInterval": "00:15:00"
  }
}
```

Une durée s'écrit `heures:minutes:secondes`. S'il y a des jours, placez-les devant, suivis d'un point : `1.00:00:00`
vaut un jour.

Si une valeur est incorrecte ou si un réglage n'existe pas, le programme refuse de démarrer et nomme le réglage en
cause.

| Réglage | Défaut | Effet |
|---|---|---|
| `StateFolder` | vide | Dossier où Tidhold Sync retient ce qu'il a déjà fait : les fichiers connus et les envois en cours. Il y garde aussi le mot de passe d'application quand l'ordinateur n'a pas de trousseau. Si vous laissez vide, c'est `%LOCALAPPDATA%\tidhold-sync` sous Windows et `~/.local/share/tidhold-sync` sous Linux. Le plus simple est de le changer dans les réglages de l'application, qui déplace aussi le contenu. Si vous le changez ici, arrêtez d'abord Tidhold Sync et déplacez le contenu vous-même. Ne choisissez pas un dossier synchronisé. |
| `IgnoredNames` | `~$*\|~*.tmp\|.~lock.*#\|*.part\|*.crdownload\|Thumbs.db\|desktop.ini\|.DS_Store\|._*\|.directory` | Noms à laisser sur l'ordinateur, que Tidhold Sync n'envoie jamais. Séparez-les par `\|`. `*` remplace n'importe quels caractères. Les majuscules ne comptent pas. |
| `SettleTime` | `00:00:02` | Temps pendant lequel un fichier ne doit plus changer avant d'être envoyé. Tidhold Sync évite ainsi d'envoyer un fichier que l'ordinateur est encore en train d'écrire. |
| `RoundInterval` | `00:05:00` | Temps entre deux comparaisons avec le serveur quand aucun changement n'est signalé. Minimum : 5 secondes. |
| `FullScanInterval` | `01:00:00` | Temps entre deux lectures complètes du dossier synchronisé. Entre les deux, Tidhold Sync ne relit que les endroits où l'ordinateur lui signale un changement. Minimum : 5 secondes. |
| `RestFactor` | `10` | Repos entre deux comparaisons, en nombre de fois la durée de la dernière. Après une comparaison de 3 secondes, Tidhold Sync attend 30 secondes avant la suivante. Un gros dossier n'occupe donc pas l'ordinateur sans arrêt. De 0 à 1000, 0 pour aucun repos. |
| `MaximumRest` | `00:01:00` | Repos le plus long entre deux comparaisons, et attente la plus longue d'un fichier qui change souvent. Quand un dossier change sans arrêt, le repos double à chaque comparaison, jusqu'à cette durée. Une synchronisation que vous demandez vous-même commence sans attendre. `00:00:00` pour aucun repos. |
| `MaximumDirectRest` | `00:00:10` | Repos le plus long entre deux passages qui ne font qu'envoyer ou recevoir les fichiers nouveaux ou modifiés. Ces fichiers n'attendent pas de comparaison. `00:00:00` pour aucun repos. |
| `FullListingInterval` | `1.00:00:00` | Temps entre deux lectures complètes du serveur. Elles servent à trouver ce qui a été modifié directement sur son disque. Ne peut pas être inférieur à `RoundInterval`. |
| `MaximumFolderListings` | `20` | Nombre maximal de dossiers modifiés que Tidhold Sync lit un par un. S'il y en a plus, il demande tout le contenu du serveur en une seule requête, car le serveur pourrait refuser des requêtes trop nombreuses. Minimum : 1. |
| `RetryDelay` | `00:00:30` | Temps d'attente avant de réessayer quand le serveur ou le dossier ne répond pas. Minimum : 5 secondes. |
| `ChoicesInterval` | `00:15:00` | Intervalle entre deux lectures des exclusions de vos autres ordinateurs pour les mêmes dossiers. Minimum : 5 secondes. Seule l'application les lit, pas la commande. |
| `RequestTimeout` | `00:02:00` | Temps pendant lequel le serveur peut rester silencieux avant que Tidhold Sync abandonne la requête. Un transfert qui avance n'est jamais coupé. Minimum : 5 secondes. |
| `ConnectionLifetime` | `00:05:00` | Temps après lequel Tidhold Sync refait sa connexion au serveur, pour s'apercevoir d'un éventuel changement d'adresse. Minimum : 5 secondes. |
| `PartsFromBytes` | `16777216` | Taille, en octets, à partir de laquelle un fichier est envoyé en plusieurs parties. Si l'envoi est interrompu, il reprend là où il s'était arrêté. Minimum : 65536. |
| `TransferBufferBytes` | `131072` | Mémoire utilisée pour lire et écrire les fichiers pendant un transfert, en octets. De 4096 à 16777216. |
| `MaximumDeletions` | `500` | Nombre de suppressions d'un coup au-delà duquel Tidhold Sync s'arrête et vous demande votre accord. Il vaut aussi pour les fichiers de dossiers protégés à remettre en place. Il se change aussi dans les réglages de l'application. |
| `MaximumDeletedPercent` | `50` | Même protection, en pourcentage des fichiers synchronisés. Si les suppressions dépassent cette part, Tidhold Sync demande aussi votre accord. Elle se change aussi dans les réglages de l'application. |
| `MinimumDeletionsForPercent` | `10` | Nombre de suppressions en dessous duquel `MaximumDeletedPercent` ne compte pas. Sans ce minimum, un petit dossier demanderait votre accord sans arrêt. |
| `MaximumPlacesLeftOut` | `100` | Nombre de fichiers et de dossiers que Tidhold Sync peut décocher d'un coup quand vous choisissez de garder des fichiers sans les synchroniser. Au-delà, ce choix n'est pas proposé. |
| `SpeedWindow` | `00:00:10` | Période sur laquelle Tidhold Sync mesure la vitesse des transferts et calcule le temps restant. Minimum : 5 secondes. |
| `ProgressInterval` | `00:00:30` | Temps entre deux lignes d'avancement affichées par `tidhold-sync` pendant un transfert. Minimum : 5 secondes. |
| `RefreshInterval` | `00:00:00.500` | Temps entre deux mises à jour de l'avancement dans la fenêtre de l'application. Doit dépasser zéro. |
| `Language` | vide | Langue de l'application, `en` ou `fr`. Si vous laissez vide, c'est celle du système. Elle se change aussi dans les réglages de l'application. |
| `UseGraphicsCard` | `false` | Affiche la fenêtre avec la carte graphique. Sans elle, l'application occupe environ deux fois moins de mémoire. À essayer si la fenêtre est lente. Lu au démarrage de l'application, dont les réglages permettent aussi de le changer. |
| `JournalBytes` | `1048576` | Taille, en octets, à partir de laquelle l'application commence un nouveau journal, `journal.log`. Elle garde le précédent sous le nom `journal.1.log`. Minimum : 65536. |
| `CheckUpdates` | `true` | L'application cherche elle-même ses mises à jour. Même si vous désactivez ce réglage, le bouton prévu dans l'application fonctionne toujours. |
| `UpdateAddress` | `https://github.com/curvecoder/Tidhold/releases/latest/download/` | Adresse du dossier où se trouvent les fichiers de la dernière version. Elle doit commencer par `https://`. Même si vous la changez, Tidhold Sync refuse un fichier que la clé de publication de Tidhold n'a pas signé. |
| `UpdateInterval` | `1.00:00:00` | Temps entre deux recherches de mise à jour. D'une heure à 24 jours. |
| `RecentChanges` | `50` | Nombre de changements récents affichés sur la première page de l'application. Minimum : 1. |
| `ShowRecentChanges` | `true` | Affiche les changements récents sur la première page de l'application. Le bouton de cette page change ce réglage. |
| `KeepComputerInTidhold` | `true` | Sauvegarde dans Tidhold les dossiers reliés, les exclusions et les réglages de cet ordinateur, sans le mot de passe. Si vous le désactivez, la sauvegarde existante est effacée. Une case des réglages change ce choix. Seule l'application fait cette sauvegarde, pas la commande. |
| `TrashDays` | `30` | Nombre de jours pendant lesquels un fichier remplacé ou supprimé reste dans la corbeille du dossier synchronisé. Minimum : 1. |

Si Tidhold Sync fonctionne comme un service, son utilisateur n'a peut-être pas de dossier personnel. Dans ce cas,
définissez la variable d'environnement `TIDHOLD_SYNC_HOME` : elle regroupe les réglages, les profils et l'état dans un
seul dossier.
