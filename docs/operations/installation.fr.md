# Installer, mettre à jour et revenir en arrière

Ce guide installe Tidhold sur un serveur Debian ou Ubuntu, par exemple un conteneur LXC Proxmox, puis montre comment le mettre à jour et revenir à la version précédente. La conception est décrite dans les ADR 0004 et 0012.

## Contenu d'une archive de version

`tidhold-<version>-<runtime>.tar.gz` (`linux-x64` ou `linux-arm64`) contient :

- `server/` : le serveur, autonome, sans environnement .NET à installer ;
- `ctl/tidholdctl` : l'outil de gestion des versions ;
- `deploy/` : le script d'installation, l'unité systemd, les scripts de lancement, des exemples de réglages, le filtre fail2ban et l'enveloppe LibreOffice ;
- `release.json` : la version, à laquelle l'outil se fie plutôt qu'au nom du fichier ;
- `LICENSE` : la licence publique générale GNU Affero v3.0.

`SHA256SUMS.txt` et sa signature `SHA256SUMS.txt.sig` sont publiés à côté des archives. Gardez-les tous deux à côté de l'archive téléchargée : l'outil refuse une archive dont l'empreinte ne correspond pas, et un fichier d'empreintes que la clé de publication n'a pas signé.

L'archive contient aussi `deploy/release-signing.pub`, la clé publique de la clé de publication. La première installation la copie dans `/etc/tidhold/release-signing.pub` et les mises à jour suivantes sont vérifiées avec cette copie, jamais avec la clé contenue dans la nouvelle archive. La clé de la première installation doit donc venir d'ailleurs que de l'archive : `get-tidhold.sh` la porte, et l'installation manuelle ci-dessous la vérifie par son empreinte :

```text
26ae8788feb0765aed6a17096e3b84ea40e4642737bda65eb6b84eb04d3f6699
```

## Matériel

Un processeur et 512 Mo de mémoire suffisent pour une famille, par exemple dans un conteneur LXC Proxmox. Le disque et la
mémoire laissée au cache de fichiers comptent plus que le processeur. Avec un disque lent, donnez 1 Go au conteneur si
beaucoup de monde parcourt les photos en même temps. Avec 256 Mo, le système arrête Tidhold sous une forte charge. La page [Capacité et dimensionnement](capacity.fr.md) donne les
mesures et les commandes pour mesurer votre propre disque et votre processeur.

## Installation en une commande

En root, sur Debian ou Ubuntu :

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

Le script :

1. installe les paquets dont Tidhold a besoin (`ca-certificates`, `curl`, `openssl`) ;
2. télécharge la dernière version pour ce processeur, avec `SHA256SUMS.txt` et `SHA256SUMS.txt.sig` ;
3. vérifie la signature avec la clé de publication écrite dans le script lui-même, puis l'archive avec son empreinte, avant de lancer quoi que ce soit venant de l'archive ;
4. demande s'il faut afficher l'aperçu des documents Office et, si oui, installe LibreOffice (environ 400 Mo) et bubblewrap, et règle `Tidhold:Previews:LibreOfficePath` sur l'enveloppe isolée ([aperçus](previews.fr.md)) ;
5. lance `deploy/install.sh` (première installation) ou `tidholdctl update` (Tidhold déjà installé) ;
6. affiche l'adresse du serveur et, à la première installation, le code de création du premier administrateur.

Relancez-le pour mettre à jour. Options et réglages :

| Option | Variable d'environnement | Défaut | Effet |
|--------|-------------------------|--------|-------|
| `--version <x.y.z>` | `TIDHOLD_VERSION` | `latest` | Version à installer. |
| `--with-office`, `--without-office` | `TIDHOLD_OFFICE` (`ask`, `yes`, `no`) | `ask` | Aperçu des documents Office. Sans terminal pour poser la question, `ask` vaut non. |
| | `TIDHOLD_REPOSITORY` | `curvecoder/Tidhold` | Dépôt GitHub des versions. |
| | `TIDHOLD_RELEASES_URL` | `https://github.com/<dépôt>/releases/download` | Adresse de téléchargement des fichiers de version (`<adresse>/v<version>/<fichier>`). |
| | `TIDHOLD_API_URL` | `https://api.github.com` | API GitHub qui donne la dernière version. |

## Installation manuelle

En root :

```sh
mkdir /tmp/tidhold && cd /tmp/tidhold
# Copier ici tidhold-<version>-linux-x64.tar.gz, SHA256SUMS.txt et SHA256SUMS.txt.sig, et release-signing.pub
# depuis le dépôt ; comparer son empreinte avec celle donnée plus haut :
sha256sum release-signing.pub
base64 -d SHA256SUMS.txt.sig > SHA256SUMS.txt.der
openssl dgst -sha256 -verify release-signing.pub -signature SHA256SUMS.txt.der SHA256SUMS.txt
sha256sum --check --ignore-missing SHA256SUMS.txt
tar -xzf tidhold-<version>-linux-x64.tar.gz
sh deploy/install.sh "$PWD/tidhold-<version>-linux-x64.tar.gz"
```

`openssl` doit afficher `Verified OK`. `deploy/install.sh` vient de l'archive : il ne peut donc pas prouver lui-même qu'elle est authentique, ce sont ces vérifications qui le font.

`deploy/install.sh` :

1. crée le compte système `tidhold` ;
2. crée `/opt/tidhold` (versions), `/var/lib/tidhold` (données, lisibles par `tidhold` seul) et `/etc/tidhold` (réglages) ;
3. copie les exemples de réglages dans `/etc/tidhold/tidhold.json` et `/etc/tidhold/tidholdctl.json`, seulement s'ils n'existent pas encore ;
4. installe la clé publique de publication dans `/etc/tidhold/release-signing.pub`, seulement si elle n'existe pas encore ;
5. installe et active le service systemd `tidhold` ;
6. lance `tidholdctl update`, qui installe la version, démarre le service et le vérifie.

Modifiez ensuite `/etc/tidhold/tidhold.json` (voir la [référence de la configuration](../configuration.fr.md)) :

- `Urls` : par défaut, le serveur écoute sur `http://127.0.0.1:5000`, joignable depuis cette machine seulement. Si Nginx Proxy Manager tourne sur une autre machine ou un autre conteneur, mettez l'adresse de ce conteneur sur le réseau qu'ils partagent (par exemple `http://192.168.1.20:5000`), et ne laissez que le proxy joindre ce port (pare-feu Proxmox ou `nftables`) : c'est le proxy qui apporte HTTPS et les filtres de sécurité. `tidholdctl` lit cette adresse dans le même fichier pour ses contrôles : rien à recopier dans `tidholdctl.json`.
- `Tidhold:ReverseProxy:KnownProxies` : l'adresse de Nginx Proxy Manager ([guide](nginx-proxy-manager.fr.md)). Redémarrez avec `systemctl restart tidhold`.

Une mise à jour ne touche jamais aux réglages de l'administrateur dans `/etc/tidhold`.

## Mettre à jour

`sh get-tidhold.sh` met à jour vers la dernière version. À la main, avec l'archive et les deux fichiers à côté :

```sh
/opt/tidhold/bin/tidholdctl update /chemin/vers/tidhold-<version>-linux-x64.tar.gz
```

L'outil :

1. copie l'archive, `SHA256SUMS.txt` et `SHA256SUMS.txt.sig` dans un dossier que seul root peut ouvrir, puis ne travaille que sur cette copie : un fichier remplacé entre-temps dans le dossier de téléchargement n'est jamais installé. Il refuse les liens, les périphériques et les archives plus grandes que `Tidhold:Releases:MaximumArchiveSize` ;
2. vérifie que `SHA256SUMS.txt.sig` est la signature de `SHA256SUMS.txt` par la clé de `/etc/tidhold/release-signing.pub`, puis vérifie l'archive avec `SHA256SUMS.txt` ;
3. l'extrait dans `/opt/tidhold/releases/<version>/`, en refusant la version en service, la précédente (utiliser `rollback`), et une version plus ancienne que celle en service sauf avec `--allow-downgrade`. Une version laissée par une mise à jour dont les contrôles ont échoué est remplacée : la même mise à jour peut être relancée une fois la cause corrigée ;
4. écrit la nouvelle version dans `current-release` et l'ancienne dans `previous-release` ;
5. redémarre le service. Le serveur sauvegarde la base avant de la migrer ;
6. attend `/health/ready`, puis vérifie que l'interface répond, que l'API refuse un appel anonyme et qu'un lien public inconnu donne 404.

Si une étape échoue après la bascule, l'outil revient à l'ancienne version, la redémarre et sort avec le code 1. La sortie indique le contrôle en échec. Quand la version en échec est la première installée, il n'y a rien vers quoi revenir : l'outil la retire, pour qu'on puisse relancer l'installation une fois la cause corrigée.

## Revenir en arrière

```sh
/opt/tidhold/bin/tidholdctl rollback
```

Bascule sur la version précédente et la vérifie. La base est conservée : une version ne fait qu'ajouter au schéma et la suppression n'arrive qu'à la suivante (ADR 0004), donc la version précédente fonctionne avec.

Si la version précédente ne fonctionne pas avec la base migrée :

```sh
/opt/tidhold/bin/tidholdctl rollback --restore-database
```

Cette commande arrête le service, met la base actuelle de côté (`tidhold.db.replaced-<date>`), remet la sauvegarde écrite par le serveur au premier démarrage de la version actuelle, puis démarre la version précédente. Les modifications faites depuis cette sauvegarde sont perdues. La copie mise de côté les conserve. L'outil refuse si aucune sauvegarde n'a été écrite depuis la bascule.

## Autres commandes

| Commande | Effet |
|----------|-------|
| `tidholdctl status` | Affiche les versions courante, précédente et installées, et si le serveur répond à `/health/ready`. |
| `tidholdctl prune` | Supprime les anciennes versions au-delà de `Tidhold:Releases:ReleasesToKeep`, jamais la courante ni la précédente. |
| `tidholdctl allowed-networks clear [--administration \| --signed-in-area \| --all]` | Vide les listes de **Administration > Réseaux autorisés**, les deux par défaut, puis redémarre le serveur. Sert à l'administrateur qui n'a plus accès depuis une nouvelle adresse. Les réseaux indiqués dans le fichier de réglages ne sont pas touchés. |
| `tidholdctl lockdown` | Redémarre le serveur verrouillé. Tout le monde est déconnecté, les mots de passe d'application sont révoqués, les liens publics sont suspendus et seuls les administrateurs peuvent se connecter. Voir [Si le serveur a été compromis](emergency.fr.md). |
| `tidholdctl lockdown --lift` | Redémarre le serveur et lève le verrouillage. |
| `tidholdctl recover-admin <nom-utilisateur> [--make-administrator]` | Redémarre le serveur, efface le mot de passe, les seconds facteurs et les mots de passe d'application du compte, puis affiche un lien qui permet de choisir un nouveau mot de passe, une seule fois. Sans `--make-administrator`, le compte doit déjà être administrateur. |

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
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nReadWritePaths=/mnt/disk2/tidhold\n' > /etc/systemd/system/tidhold.service.d/storage.conf
systemctl daemon-reload
systemctl restart tidhold
systemctl show tidhold -p ReadWritePaths
```

La dernière ligne doit citer le nouveau dossier à côté de `/var/lib/tidhold`. Un fichier de `tidhold.service.d` survit aux mises à jour du fichier de service. Évitez `systemctl edit` ici : il n'enregistre rien quand les lignes restent dans la partie commentée de son éditeur.

## Corbeille

Un fichier ou un dossier supprimé va dans la corbeille de son propriétaire, dans un dossier `trash` à la racine de son emplacement de stockage, à côté de `homes`. Il y reste `Tidhold:Trash:RetentionDays` jours (30 par défaut), puis le serveur le supprime définitivement. D'ici là, il occupe toujours de la place sur le disque et figure dans vos sauvegardes. Un emplacement de stockage ne peut pas être retiré tant que sa corbeille contient des éléments : les utilisateurs les restaurent ou les suppriment, ou ils expirent.
## Comptes supprimés et quotas

Supprimer un compte dans l'administration met ses fichiers de côté au lieu de les effacer : son dossier personnel et sa corbeille vont dans un dossier `deleted/<enregistrement>` à la racine de leur emplacement de stockage, à côté de `homes`. Le compte, ses partages et ses liens publics disparaissent. Le nom d'utilisateur redevient libre. La liste **Deleted accounts** de l'administration montre ce qui est gardé et la place que cela prend. **Remove files** le supprime définitivement. D'ici là, vous pouvez copier les fichiers depuis `deleted/<enregistrement>/home` sur le disque, par exemple pour les remettre à quelqu'un. Un emplacement de stockage ne peut pas être retiré tant qu'il contient des fichiers d'un compte supprimé. La suppression d'un compte, comme celle de ses fichiers, attend que tous les emplacements de stockage qui peuvent les contenir soient accessibles.

Une limite d'espace par compte évite qu'une personne remplisse le disque pour tout le monde : fixez une valeur par défaut avec `Tidhold:Quotas:DefaultBytes`, et une autre limite, ou aucune, pour un compte dans l'administration. Les fichiers de la corbeille comptent jusqu'à leur suppression définitive.

