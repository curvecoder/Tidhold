# Installer, mettre à jour et revenir en arrière

Ce guide installe Tidhold sur un serveur Debian ou Ubuntu, par exemple un conteneur LXC Proxmox, puis montre comment le mettre à jour et revenir à la version précédente. La conception est décrite dans les ADR 0004 et 0012.

## Contenu d'une archive de version

`tidhold-<version>-<runtime>.tar.gz` (`linux-x64` ou `linux-arm64`) contient :

- `server/` : le serveur, autonome, sans environnement .NET à installer ;
- `ctl/tidholdctl` : l'outil de gestion des versions ;
- `deploy/` : le script d'installation, l'unité systemd, les scripts de lancement, des exemples de réglages, le filtre fail2ban et l'enveloppe LibreOffice ;
- `release.json` : la version, à laquelle l'outil se fie plutôt qu'au nom du fichier.

`SHA256SUMS.txt` et sa signature `SHA256SUMS.txt.sig` sont publiés à côté des archives. Gardez-les tous deux à côté de l'archive téléchargée : l'outil refuse une archive dont l'empreinte ne correspond pas, et un fichier d'empreintes que la clé de publication n'a pas signé.

L'archive contient aussi `deploy/release-signing.pub`, la clé publique de la clé de publication. La première installation la copie dans `/etc/tidhold/release-signing.pub` et les mises à jour suivantes sont vérifiées avec cette copie, jamais avec la clé contenue dans la nouvelle archive. Avant la première installation, assurez-vous que l'archive vient bien de votre dépôt : comparez `sha256sum deploy/release-signing.pub` avec l'empreinte donnée dans les notes de version.

## Première installation

En root :

```sh
mkdir /tmp/tidhold && cd /tmp/tidhold
# Copier ici tidhold-<version>-linux-x64.tar.gz, SHA256SUMS.txt et SHA256SUMS.txt.sig, puis vérifier le téléchargement :
sha256sum --check --ignore-missing SHA256SUMS.txt
tar -xzf tidhold-<version>-linux-x64.tar.gz
sh deploy/install.sh "$PWD/tidhold-<version>-linux-x64.tar.gz"
```

`deploy/install.sh` :

1. crée le compte système `tidhold` ;
2. crée `/opt/tidhold` (versions), `/var/lib/tidhold` (données, lisibles par `tidhold` seul) et `/etc/tidhold` (réglages) ;
3. copie les exemples de réglages dans `/etc/tidhold/tidhold.json` et `/etc/tidhold/tidholdctl.json`, seulement s'ils n'existent pas encore ;
4. installe la clé publique de publication dans `/etc/tidhold/release-signing.pub`, seulement si elle n'existe pas encore ;
5. installe et active le service systemd `tidhold` ;
6. lance `tidholdctl update`, qui installe la version, démarre le service et le vérifie.

Modifiez ensuite `/etc/tidhold/tidhold.json` (voir la [référence de la configuration](../configuration.fr.md)) :

- `Urls` : par défaut, le serveur écoute sur `http://127.0.0.1:5000`, joignable depuis cette machine seulement. Si Nginx Proxy Manager tourne sur une autre machine ou un autre conteneur, mettez l'adresse de ce conteneur sur le réseau qu'ils partagent (par exemple `http://192.168.1.20:5000`), et ne laissez que le proxy joindre ce port (pare-feu Proxmox ou `nftables`) : c'est le proxy qui apporte HTTPS et les filtres de sécurité. Mettez aussi cette adresse dans `Tidhold:Releases:ServerAddress` de `/etc/tidhold/tidholdctl.json`.
- `Tidhold:ReverseProxy:KnownProxies` : l'adresse de Nginx Proxy Manager ([guide](nginx-proxy-manager.fr.md)). Redémarrez avec `systemctl restart tidhold`.

Une mise à jour ne touche jamais aux réglages de l'administrateur dans `/etc/tidhold`.

## Mettre à jour

```sh
sha256sum --check --ignore-missing SHA256SUMS.txt
/opt/tidhold/bin/tidholdctl update /chemin/vers/tidhold-<version>-linux-x64.tar.gz
```

L'outil :

1. vérifie que `SHA256SUMS.txt.sig` est la signature de `SHA256SUMS.txt` par la clé de `/etc/tidhold/release-signing.pub`, puis vérifie l'archive avec `SHA256SUMS.txt` ;
2. l'extrait dans `/opt/tidhold/releases/<version>/`, en refusant une version déjà installée ;
3. écrit la nouvelle version dans `current-release` et l'ancienne dans `previous-release` ;
4. redémarre le service ; le serveur sauvegarde la base avant de la migrer ;
5. attend `/health/ready`, puis vérifie que l'interface répond, que l'API refuse un appel anonyme et qu'un lien public inconnu donne 404.

Si une étape échoue après la bascule, l'outil revient à l'ancienne version, la redémarre et sort avec le code 1. La sortie indique le contrôle en échec.

## Revenir en arrière

```sh
/opt/tidhold/bin/tidholdctl rollback
```

Bascule sur la version précédente et la vérifie. La base est conservée : une version ne fait qu'ajouter au schéma et la suppression n'arrive qu'à la suivante (ADR 0004), donc la version précédente fonctionne avec.

Si la version précédente ne fonctionne pas avec la base migrée :

```sh
/opt/tidhold/bin/tidholdctl rollback --restore-database
```

Cette commande arrête le service, met la base actuelle de côté (`tidhold.db.replaced-<date>`), remet la sauvegarde écrite par le serveur au premier démarrage de la version actuelle, puis démarre la version précédente. Les modifications faites depuis cette sauvegarde sont perdues ; la copie mise de côté les conserve. L'outil refuse si aucune sauvegarde n'a été écrite depuis la bascule.

## Autres commandes

| Commande | Effet |
|----------|-------|
| `tidholdctl status` | Affiche les versions courante, précédente et installées, et si le serveur répond à `/health/ready`. |
| `tidholdctl prune` | Supprime les anciennes versions au-delà de `Tidhold:Releases:ReleasesToKeep`, jamais la courante ni la précédente. |

Codes de sortie : `0` succès, `1` échec de l'opération, `2` ligne de commande erronée ou réglages invalides.

## Où trouver quoi

| Chemin | Contenu |
|--------|---------|
| `/opt/tidhold/releases/<version>/` | Un dossier par version installée. |
| `/opt/tidhold/current-release`, `previous-release` | Version active et version précédente. |
| `/opt/tidhold/bin/` | `tidhold-start` (lancé par le service) et `tidholdctl`. |
| `/etc/tidhold/` | Réglages de l'administrateur. |
| `/var/lib/tidhold/` | Base, sauvegardes, fichiers et cache des aperçus. |
| `journalctl -u tidhold` | Journal du serveur. |

## Stockage sur un autre disque

Le service ne peut écrire que dans `/var/lib/tidhold`. Pour ajouter un emplacement de stockage sur un autre disque, montez-le dans le conteneur (`mpN` de Proxmox), donnez-le au compte `tidhold`, puis autorisez-le :

```sh
systemctl edit tidhold
# [Service]
# ReadWritePaths=/mnt/disk2/tidhold
systemctl restart tidhold
```
