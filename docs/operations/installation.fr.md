# Installer, mettre à jour et revenir en arrière

Ce guide explique comment installer Tidhold sur un serveur Debian ou Ubuntu, par exemple dans un conteneur LXC
Proxmox, puis comment le mettre à jour et revenir à la version précédente. Les choix de conception sont décrits dans
les ADR 0004 et 0012.

## Contenu d'une archive de version

L'archive `tidhold-<version>-<runtime>.tar.gz` (`linux-x64` ou `linux-arm64`) contient :

- `server/` : le serveur, autonome, sans environnement .NET à installer ;
- `ctl/tidholdctl` : l'outil de gestion des versions ;
- `deploy/` : le script d'installation, l'unité systemd, les scripts de lancement, des exemples de réglages, le filtre
  fail2ban et l'enveloppe de LibreOffice ;
- `release.json` : le numéro de version, auquel l'outil se fie plutôt qu'au nom du fichier ;
- `LICENSE` : la licence publique générale GNU Affero v3.0.

Les fichiers `SHA256SUMS.txt` et `SHA256SUMS.txt.sig` (sa signature) sont publiés avec les archives. Téléchargez-les
dans le même dossier que l'archive. L'outil refuse une archive dont l'empreinte ne correspond pas, ainsi qu'un fichier
d'empreintes qui n'a pas été signé par la clé de publication.

L'archive contient aussi `deploy/release-signing.pub`, la clé publique de publication. La première installation la
copie dans `/etc/tidhold/release-signing.pub`. Les mises à jour suivantes sont vérifiées avec cette copie, jamais avec
la clé fournie dans la nouvelle archive. Pour la première installation, la clé doit donc provenir d'une autre source
que l'archive : `get-tidhold.sh` la contient, et l'installation manuelle décrite plus bas la contrôle grâce à son
empreinte :

```text
26ae8788feb0765aed6a17096e3b84ea40e4642737bda65eb6b84eb04d3f6699
```

## Matériel

Un processeur et 512 Mo de mémoire suffisent pour une famille, par exemple dans un conteneur LXC Proxmox. Le disque et
la mémoire laissée au cache de fichiers comptent davantage que le processeur. Si le disque est lent et que beaucoup de
monde parcourt les photos en même temps, donnez 1 Go au conteneur. Avec 256 Mo, le système arrête Tidhold sous une
forte charge. La page [Capacité et dimensionnement](capacity.fr.md) donne les mesures obtenues et les commandes pour
mesurer votre propre disque et votre processeur.

## Installation en une commande

En root, sur Debian ou Ubuntu :

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

Le script :

1. installe les paquets dont Tidhold a besoin (`ca-certificates`, `curl`, `openssl`, `tar`, `coreutils`) ;
2. télécharge la dernière version pour ce processeur, avec `SHA256SUMS.txt` et `SHA256SUMS.txt.sig` ;
3. vérifie la signature avec la clé de publication inscrite dans le script lui-même, puis l'empreinte de l'archive,
   avant d'exécuter le moindre fichier de l'archive ;
4. lance `deploy/install.sh` pour une première installation, ou `tidholdctl update` si Tidhold est déjà installé ;
5. installe bubblewrap et teste s'il peut créer un bac à sable dans le service. Si cela oblige à assouplir les
   restrictions du service, il écrit `/etc/systemd/system/tidhold.service.d/sandbox.conf`. Il redémarre ensuite le
   serveur (voir [bacs à sable](hardening.fr.md#5-bacs-à-sable-des-miniatures-et-des-aperçus-office)) ;
6. vous demande si vous voulez l'aperçu des documents Office. Si vous répondez oui, il installe LibreOffice (environ
   400 Mo) et règle `Tidhold:Previews:LibreOfficePath` sur l'enveloppe isolée (voir [Aperçus](previews.fr.md)) ;
7. affiche l'adresse du serveur et, lors d'une première installation, le code de création du premier administrateur.

Pour mettre à jour, relancez le script. Si la version est déjà installée et en service, il ne la télécharge pas de
nouveau. Il contrôle le bac à sable et les aperçus Office, et les répare si besoin, par exemple après l'activation de
`nesting` dans le conteneur. Options et réglages :

| Option | Variable d'environnement | Défaut | Effet |
|--------|-------------------------|--------|-------|
| `--version <x.y.z>` | `TIDHOLD_VERSION` | `latest` | Version à installer. |
| `--with-office`, `--without-office` | `TIDHOLD_OFFICE` (`ask`, `yes`, `no`) | `ask` | Aperçu des documents Office. Sans terminal pour poser la question, `ask` équivaut à non, sauf si un passage précédent a déjà installé les aperçus. |
| | `TIDHOLD_REPOSITORY` | `curvecoder/Tidhold` | Dépôt GitHub des versions. |
| | `TIDHOLD_RELEASES_URL` | `https://github.com/<dépôt>/releases/download` | Adresse de téléchargement des fichiers de version (`<adresse>/v<version>/<fichier>`). |
| | `TIDHOLD_API_URL` | `https://api.github.com` | API GitHub interrogée pour connaître la dernière version. |

## Installation manuelle

En root :

```sh
mkdir /tmp/tidhold && cd /tmp/tidhold
# Copiez ici tidhold-<version>-linux-x64.tar.gz, SHA256SUMS.txt et SHA256SUMS.txt.sig, ainsi que
# release-signing.pub pris dans le dépôt. Comparez son empreinte avec celle indiquée plus haut :
sha256sum release-signing.pub
base64 -d SHA256SUMS.txt.sig > SHA256SUMS.txt.der
openssl dgst -sha256 -verify release-signing.pub -signature SHA256SUMS.txt.der SHA256SUMS.txt
sha256sum --check --ignore-missing SHA256SUMS.txt
tar -xzf tidhold-<version>-linux-x64.tar.gz
sh deploy/install.sh "$PWD/tidhold-<version>-linux-x64.tar.gz"
```

`openssl` doit afficher `Verified OK`. Comme `deploy/install.sh` vient de l'archive, il ne peut pas prouver lui-même
qu'elle est authentique. Ce sont ces vérifications qui le garantissent.

`deploy/install.sh` :

1. crée le compte système `tidhold` ;
2. crée `/opt/tidhold` (versions), `/var/lib/tidhold` (données, lisibles par `tidhold` seulement) et `/etc/tidhold`
   (réglages) ;
3. copie les exemples de réglages dans `/etc/tidhold/tidhold.json` et `/etc/tidhold/tidholdctl.json`, seulement s'ils
   n'existent pas encore ;
4. installe la clé publique de publication dans `/etc/tidhold/release-signing.pub`, seulement si elle n'existe pas
   encore ;
5. crée un lien vers `tidholdctl` dans `/usr/local/bin`, pour que les guides puissent l'appeler par son seul nom ;
6. installe et active le service systemd `tidhold`, et installe les unités de sauvegarde sans les activer
   (voir [Sauvegardes](backups.fr.md)) ;
7. lance `tidholdctl update`, qui installe la version, démarre le service et vérifie qu'il fonctionne.

Modifiez ensuite `/etc/tidhold/tidhold.json` (voir la [référence de la configuration](../configuration.fr.md)) :

- `Urls` : par défaut, le serveur écoute sur `http://127.0.0.1:5000` et n'est joignable que depuis cette machine. Si
  Nginx Proxy Manager est installé sur une autre machine ou dans un autre conteneur, indiquez l'adresse de ce conteneur
  sur le réseau qu'ils partagent (par exemple `http://192.168.1.20:5000`). Réservez alors ce port au proxy, avec le
  pare-feu de Proxmox ou `nftables` : c'est le proxy qui apporte HTTPS et les filtres de sécurité. `tidholdctl` lit
  cette adresse dans le même fichier pour ses contrôles. Inutile de la recopier dans `tidholdctl.json`.
- `Tidhold:ReverseProxy:KnownProxies` : l'adresse de Nginx Proxy Manager (voir le
  [guide](nginx-proxy-manager.fr.md)). Redémarrez ensuite avec `systemctl restart tidhold`.
  Si vous ouvrez `http://<adresse>:5000` dans un navigateur, une page vous demande l'adresse HTTPS. C'est normal :
  on ne se connecte que par le proxy.

Une mise à jour ne modifie jamais les réglages de l'administrateur dans `/etc/tidhold`.

## Mettre à jour

`sh get-tidhold.sh` installe la dernière version. Pour mettre à jour à la main, placez l'archive et les deux fichiers
d'empreintes dans le même dossier, puis lancez :

```sh
/opt/tidhold/bin/tidholdctl update /chemin/vers/tidhold-<version>-linux-x64.tar.gz
```

L'outil :

1. copie l'archive, `SHA256SUMS.txt` et `SHA256SUMS.txt.sig` dans un dossier accessible à root seulement, puis
   travaille uniquement sur cette copie. Un fichier remplacé entre-temps dans le dossier de téléchargement n'est donc
   jamais installé. Il refuse les liens, les périphériques et les archives plus grandes que
   `Tidhold:Releases:MaximumArchiveSize` ;
2. vérifie que `SHA256SUMS.txt.sig` est bien la signature de `SHA256SUMS.txt` par la clé de
   `/etc/tidhold/release-signing.pub`, puis vérifie l'archive avec `SHA256SUMS.txt` ;
3. refuse toute entrée qui n'est pas un simple fichier ou dossier, toute entrée avec le bit setuid ou setgid, et toute
   entrée qu'un autre que son propriétaire pourrait modifier. Il extrait ensuite l'archive dans
   `/opt/tidhold/releases/<version>/`. Il refuse la version en service, la version précédente (utilisez alors
   `rollback`) et toute version plus ancienne que celle en service, sauf avec `--allow-downgrade`. Une version laissée
   par une mise à jour dont les contrôles ont échoué est remplacée. Vous pouvez donc relancer la même mise à jour une
   fois la cause corrigée ;
4. inscrit la nouvelle version dans `current-release` et l'ancienne dans `previous-release` ;
5. redémarre le service. Le serveur sauvegarde la base avant de la migrer ;
6. attend que `/health/ready` réponde, puis vérifie que l'interface répond, que l'API refuse un appel anonyme et qu'un
   lien public inconnu renvoie 404.

Si une étape échoue après la bascule, l'outil revient à l'ancienne version, la redémarre et s'arrête avec le code 1.
La sortie indique le contrôle en échec. Si la version en échec est la toute première installée, il n'y a pas de
version vers laquelle revenir : l'outil la retire, pour que vous puissiez relancer l'installation une fois la cause
corrigée.

### Premier démarrage après la 0.10 ou une version plus ancienne

Jusqu'à la 0.10, un nom accentué était enregistré tel que l'appareil l'envoyait, et macOS envoie « é » sous la forme de
deux caractères. Au premier démarrage, la nouvelle version renomme ces fichiers et dossiers sous la forme unique
qu'utilisent tous les autres appareils. Elle met aussi à jour les partages, les liens, les versions et les éléments de
la corbeille qui les désignent. Elle ne le fait qu'une fois, puis laisse un fichier `.names-composed` dans le dossier
de données. Si les deux formes d'un même nom existent côte à côte, le serveur garde les deux fichiers et laisse tel
quel celui venu du Mac. Il écrit un avertissement avec son chemin dans le journal (`journalctl -u tidhold`). Renommez
l'un des deux pour y accéder.

## Revenir en arrière

```sh
/opt/tidhold/bin/tidholdctl rollback
```

Cette commande bascule sur la version précédente et la vérifie. La base est conservée : une version ne fait qu'ajouter
des éléments au schéma, et leur suppression n'intervient qu'à la version suivante (ADR 0004). La version précédente
fonctionne donc avec la base migrée.

Si ce n'est pas le cas :

```sh
/opt/tidhold/bin/tidholdctl rollback --restore-database
```

Cette commande :

1. arrête le service ;
2. met la base actuelle de côté (`tidhold.db.replaced-<date>`) ;
3. remet en place la sauvegarde que le serveur a écrite au premier démarrage de la version actuelle ;
4. démarre la version précédente.

Les modifications faites depuis cette sauvegarde sont perdues, mais la copie mise de côté les conserve. L'outil refuse
de continuer si aucune sauvegarde n'a été écrite depuis la bascule.

## Autres commandes

| Commande | Effet |
|----------|-------|
| `tidholdctl status` | Affiche la version en service, la précédente et celles qui sont installées, et indique si le serveur répond à `/health/ready`. |
| `tidholdctl prune` | Supprime les anciennes versions au-delà de `Tidhold:Releases:ReleasesToKeep`. La version en service et la précédente ne sont jamais supprimées. |
| `tidholdctl allowed-networks clear [--administration \| --signed-in-area \| --all]` | Vide les listes de **Administration > Réseaux autorisés** (les deux par défaut), puis redémarre le serveur. Utile à un administrateur qui n'a plus accès après un changement d'adresse. Les réseaux indiqués dans le fichier de réglages ne sont pas modifiés. |
| `tidholdctl lockdown` | Redémarre le serveur en mode verrouillé. Tout le monde est déconnecté, les mots de passe d'application sont révoqués, les liens publics sont suspendus et seuls les administrateurs peuvent se connecter. Voir [Si le serveur a été compromis](emergency.fr.md). |
| `tidholdctl lockdown --lift` | Redémarre le serveur et lève le verrouillage. |
| `tidholdctl backup [--list \| --enable \| --disable]` | Copie le serveur dans `Tidhold:Backups:Destination` et vérifie la copie, liste les copies, ou active et désactive le minuteur nocturne. Voir [Sauvegardes](backups.fr.md). |
| `tidholdctl restore <copie> [--force]` | Arrête le serveur, remet une copie en place en gardant de côté ce qu'elle remplace, puis redémarre le serveur et le contrôle. Voir [Sauvegardes](backups.fr.md). |
| `tidholdctl recover-admin <nom-utilisateur> [--make-administrator]` | Redémarre le serveur, supprime le mot de passe, les seconds facteurs, les clés d'accès, les mots de passe d'application et les jetons d'API du compte, puis affiche un lien à usage unique pour choisir un nouveau mot de passe. Sans `--make-administrator`, le compte doit déjà être administrateur. |
| `tidholdctl import-nextcloud <adresse> <utilisateur-nextcloud> [--into <nom-utilisateur>] [--allow-http]` | Copie les agendas, les carnets d'adresses et les fichiers d'un compte Nextcloud dans un compte Tidhold. Voir [Passer de Nextcloud à Tidhold](../guides/nextcloud-migration.fr.md). |

Codes de sortie : `0` en cas de succès, `1` si l'opération a échoué, `2` si la ligne de commande est erronée ou les
réglages invalides.

## Où trouver quoi

| Chemin | Contenu |
|--------|---------|
| `/opt/tidhold/releases/<version>/` | Un dossier par version installée. |
| `/opt/tidhold/current-release`, `previous-release` | Numéros de la version active et de la version précédente. |
| `/opt/tidhold/bin/` | `tidhold-start` (lancé par le service) et `tidholdctl`. |
| `/etc/tidhold/` | Réglages de l'administrateur. |
| `/var/lib/tidhold/` | Base, sauvegardes, fichiers et cache des aperçus. |
| `journalctl -u tidhold` | Journal du serveur. |

## Stockage sur un autre disque

Le service n'a le droit d'écrire que dans `/var/lib/tidhold`. Pour ajouter un emplacement de stockage sur un autre
disque :

1. montez le disque dans le conteneur (`mpN` dans Proxmox) ;
2. attribuez le dossier au compte `tidhold` ;
3. autorisez le service à y écrire :

```sh
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nReadWritePaths=/mnt/disk2/tidhold\n' > /etc/systemd/system/tidhold.service.d/storage.conf
systemctl daemon-reload
systemctl restart tidhold
systemctl show tidhold -p ReadWritePaths
```

La dernière commande doit afficher le nouveau dossier à côté de `/var/lib/tidhold`. Un fichier placé dans
`tidhold.service.d` est conservé lors des mises à jour du fichier de service. N'utilisez pas `systemctl edit` ici : il
n'enregistre rien si les lignes restent dans la partie commentée de son éditeur.

## Corbeille

Un fichier ou un dossier supprimé va dans la corbeille de son propriétaire : un dossier `trash` à la racine de son
emplacement de stockage, à côté de `homes`. Il y reste `Tidhold:Trash:RetentionDays` jours (30 par défaut), puis le
serveur le supprime définitivement. D'ici là, il occupe toujours de la place sur le disque et figure dans vos
sauvegardes. Un emplacement de stockage ne peut pas être retiré tant que sa corbeille contient des éléments : les
utilisateurs les restaurent ou les suppriment, ou ils finissent par expirer.

## Comptes supprimés et quotas

Quand vous supprimez un compte dans l'administration, ses fichiers sont mis de côté au lieu d'être effacés : son
dossier personnel et sa corbeille sont déplacés dans un dossier `deleted/<enregistrement>` à la racine de leur
emplacement de stockage, à côté de `homes`. Le compte, ses partages et ses liens publics disparaissent, et le nom
d'utilisateur redevient disponible.

La liste **Comptes supprimés** de l'administration indique ce qui est conservé et la place occupée. Cliquez sur
**Supprimer les fichiers** pour les supprimer définitivement. En attendant, vous pouvez copier les fichiers depuis
`deleted/<enregistrement>/home` sur le disque, par exemple pour les remettre à quelqu'un. Un emplacement de stockage
ne peut pas être retiré tant qu'il contient des fichiers d'un compte supprimé. La suppression d'un compte ou de ses
fichiers attend que tous les emplacements de stockage qui peuvent les contenir soient accessibles.

Une limite d'espace par compte évite qu'une seule personne remplisse le disque au détriment de tous. Fixez une valeur
par défaut avec `Tidhold:Quotas:DefaultBytes`. Dans l'administration, vous pouvez ensuite donner à un compte une
autre limite, ou aucune. Les fichiers de la corbeille sont comptés jusqu'à leur suppression définitive.
