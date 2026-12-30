# Installer, mettre à jour et revenir en arrière

[Documentation](../README.fr.md) · [English version](installation.md)

Suivez ce guide pour installer Tidhold sur un serveur Debian ou Ubuntu, par exemple dans un conteneur LXC Proxmox, pour
le mettre à jour ou pour revenir à la version précédente. Les ADR 0004 et 0012 expliquent les choix de conception.

## Contenu d'une archive de version

Chaque version est publiée sous la forme d'une archive, `tidhold-<version>-<runtime>.tar.gz`, pour `linux-x64` ou pour
`linux-arm64`. Vous y trouvez :

- `server/` : le serveur, avec tout ce qu'il lui faut (inutile d'installer .NET) ;
- `ctl/tidholdctl` : l'outil qui installe les versions et passe de l'une à l'autre ;
- `deploy/` : le script d'installation, l'unité systemd, les scripts de lancement, des exemples de réglages, le filtre
  fail2ban et l'enveloppe de LibreOffice ;
- `release.json` : le numéro de version, que l'outil lit ici plutôt que dans le nom du fichier ;
- `LICENSE` : la licence publique générale GNU Affero v3.0.

Téléchargez aussi `SHA256SUMS.txt` et sa signature, `SHA256SUMS.txt.sig`, dans le même dossier que l'archive. L'outil
refuse une archive dont l'empreinte ne correspond pas, et une liste d'empreintes que la clé de publication n'a pas
signée.

La clé publique de publication se trouve dans l'archive (`deploy/release-signing.pub`). La première installation la
copie dans `/etc/tidhold/release-signing.pub`, et toutes les mises à jour sont ensuite vérifiées avec cette copie,
jamais avec la clé d'une nouvelle archive.

Reste la première installation : une archive falsifiée pourrait contenir une fausse clé. Il faut donc prendre la clé
ailleurs. `get-tidhold.sh` a la sienne. Si vous installez à la main, l'empreinte de la clé doit être :

```text
26ae8788feb0765aed6a17096e3b84ea40e4642737bda65eb6b84eb04d3f6699
```

## Matériel

Un processeur et 512 Mo de mémoire suffisent pour une famille, par exemple dans un conteneur LXC Proxmox. Ne descendez
pas à 256 Mo : sous une forte charge, le système arrête Tidhold. Donnez 1 Go au conteneur si le disque est lent et que
beaucoup de monde parcourt les photos en même temps.

Le processeur compte moins que le disque et que la mémoire laissée au cache de fichiers. La page
[Performances et dimensionnement](capacity.fr.md) donne les mesures, et les commandes pour tester votre propre disque et
votre processeur.

## Installation en une commande

Sur Debian ou Ubuntu, en root :

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

Le script s'occupe de tout :

1. Il installe les paquets dont Tidhold a besoin (`ca-certificates`, `curl`, `openssl`, `tar`, `coreutils`).
2. Il télécharge la dernière version pour votre processeur, avec `SHA256SUMS.txt` et `SHA256SUMS.txt.sig`.
3. Il vérifie la signature avec la clé de publication qu'il contient, puis l'empreinte de l'archive. Aucun fichier de
   l'archive n'est exécuté avant ce contrôle.
4. Il lance `deploy/install.sh` si Tidhold n'est pas encore installé, ou `tidholdctl update` s'il l'est déjà.
5. Il installe bubblewrap et regarde s'il peut créer un bac à sable dans le service. S'il faut pour cela assouplir les
   restrictions du service, il écrit `/etc/systemd/system/tidhold.service.d/sandbox.conf`. Il redémarre ensuite le
   serveur (voir [bacs à sable](hardening.fr.md#5-bacs-à-sable-des-miniatures-et-des-aperçus-office)).
6. Il vous demande si vous voulez l'aperçu des documents Office. Si vous répondez oui, il installe LibreOffice (environ
   400 Mo) et règle `Tidhold:Previews:LibreOfficePath` sur l'enveloppe isolée (voir [Aperçus](previews.fr.md)).
7. Il affiche l'adresse du serveur et, la première fois, le code qui sert à créer le premier administrateur.

Pour les mises à jour suivantes, `tidholdctl update` suffit (voir [Mettre à jour](#mettre-à-jour)). Si vous avez déjà la
dernière version, le script ne la télécharge pas de nouveau. Il contrôle seulement le bac à sable et les aperçus Office, et les répare si besoin. C'est utile, par exemple, quand vous
venez d'activer `nesting` dans le conteneur.

Vous pouvez changer son comportement avec ces options ou ces variables d'environnement :

| Option | Variable d'environnement | Défaut | Effet |
|--------|-------------------------|--------|-------|
| `--version <x.y.z>` | `TIDHOLD_VERSION` | `latest` | Version à installer. |
| `--with-office`, `--without-office` | `TIDHOLD_OFFICE` (`ask`, `yes`, `no`) | `ask` | Aperçu des documents Office. Avec `ask`, le script pose la question. S'il n'a pas de terminal pour le faire, il considère que c'est non, sauf si les aperçus ont déjà été installés. |
| | `TIDHOLD_REPOSITORY` | `curvecoder/Tidhold` | Dépôt GitHub des versions. |
| | `TIDHOLD_RELEASES_URL` | `https://github.com/<dépôt>/releases/download` | Adresse de téléchargement des fichiers de version (`<adresse>/v<version>/<fichier>`). |
| | `TIDHOLD_API_URL` | `https://api.github.com` | API GitHub interrogée pour connaître la dernière version. |
| | `TIDHOLD_APT_WAIT` | `300` | Temps d'attente, en secondes, quand un autre programme utilise déjà `apt`, par exemple les mises à jour quotidiennes du système. |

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

`openssl` doit afficher `Verified OK`. Ne sautez pas ces vérifications : `deploy/install.sh` vient lui-même de l'archive
et ne peut donc pas prouver qu'elle est authentique.

Voici ce que fait `deploy/install.sh` :

1. Il crée le compte système `tidhold`.
2. Il crée `/opt/tidhold` pour les versions, `/var/lib/tidhold` pour les données, que seul `tidhold` peut lire, et
   `/etc/tidhold` pour les réglages.
3. Il copie les exemples de réglages dans `/etc/tidhold/tidhold.json` et `/etc/tidhold/tidholdctl.json`, et la clé
   publique de publication dans `/etc/tidhold/release-signing.pub`. Il ne remplace jamais un de ces fichiers s'il existe
   déjà.
4. Il crée un lien vers `tidholdctl` dans `/usr/local/bin`. Vous pouvez ainsi l'appeler par son seul nom.
5. Il installe et active le service systemd `tidhold`. Il installe aussi les unités de sauvegarde, mais c'est à vous de
   les activer (voir [Sauvegardes](backups.fr.md)).
6. Il lance `tidholdctl update`, qui installe la version, démarre le service et vérifie qu'il fonctionne.

Il vous reste deux réglages à faire dans `/etc/tidhold/tidhold.json` (voir la
[référence de la configuration](../configuration.fr.md)) :

- `Urls` : l'adresse sur laquelle le serveur écoute. Par défaut, c'est `http://127.0.0.1:5000`, qui n'est joignable que
  depuis la même machine. Si Nginx Proxy Manager est installé ailleurs, mettez l'adresse du conteneur sur le réseau
  qu'ils partagent, par exemple `http://192.168.1.20:5000`. Fermez alors ce port à tous les autres avec le pare-feu de
  Proxmox ou `nftables`, car HTTPS et les filtres de sécurité sont du côté du proxy. `tidholdctl` lit cette adresse dans
  le même fichier pour ses contrôles. Inutile de la recopier dans `tidholdctl.json`.
- `Tidhold:ReverseProxy:KnownProxies` : l'adresse de Nginx Proxy Manager (voir le [guide](nginx-proxy-manager.fr.md)).

Redémarrez ensuite avec `systemctl restart tidhold`. Si vous ouvrez `http://<adresse>:5000` dans un navigateur, une page
vous demande de passer par l'adresse HTTPS. C'est normal : on ne se connecte que par le proxy.

Les mises à jour ne touchent jamais aux réglages que vous avez faits dans `/etc/tidhold`.

## Mettre à jour

En root :

```sh
tidholdctl update
```

La commande télécharge la dernière version, vérifie sa signature et l'installe. Elle utilise pour cela le script fourni avec
la version en place, qui passe la main à celui de la nouvelle version après l'avoir vérifiée. Si vous avez déjà la dernière
version, elle contrôle le bac à sable et les aperçus Office. Les variables d'environnement du tableau plus haut
fonctionnent aussi ici.

Avant la version 0.15.0, la commande seule n'existait pas. Téléchargez alors de nouveau `get-tidhold.sh` et lancez-le, comme
pour l'installation.

Sans accès à GitHub, placez l'archive et les deux fichiers d'empreintes dans le même dossier, puis lancez :

```sh
/opt/tidhold/bin/tidholdctl update /chemin/vers/tidhold-<version>-linux-x64.tar.gz
```

Si quelque chose échoue une fois la nouvelle version en service, l'outil remet l'ancienne, la redémarre et s'arrête avec
le code 1. Il affiche le contrôle qui a échoué. Lors d'une toute première installation, il n'a pas d'ancienne version à
remettre : il retire celle qui a échoué, et vous pouvez relancer l'installation après avoir corrigé la cause.

Voici le détail de ce qu'il fait :

1. Il copie l'archive, `SHA256SUMS.txt` et `SHA256SUMS.txt.sig` dans un dossier accessible à root seulement, et ne
   travaille que sur cette copie. Personne ne peut donc remplacer un fichier entre le contrôle et l'installation. Il
   refuse les liens, les périphériques et les archives plus grandes que `Tidhold:Releases:MaximumArchiveSize`.
2. Il vérifie que la clé de `/etc/tidhold/release-signing.pub` a bien signé `SHA256SUMS.txt`, puis il compare l'archive
   à cette liste.
3. Il contrôle le contenu de l'archive et l'extrait dans `/opt/tidhold/releases/<version>/`. Il refuse tout ce qui n'est
   pas un simple fichier ou dossier, ce qui porte le bit setuid ou setgid, et ce qu'un autre que son propriétaire
   pourrait modifier.
4. Il inscrit la nouvelle version dans `current-release` et l'ancienne dans `previous-release`.
5. Il redémarre le service. Le serveur sauvegarde la base avant de la migrer.
6. Il attend que `/health/ready` réponde, puis vérifie que l'interface répond, que l'API refuse un appel anonyme et
   qu'un lien public inconnu renvoie 404.

L'outil n'installe pas n'importe quelle version. Il refuse celle qui est en service et la précédente, pour laquelle il
faut utiliser `rollback`. Il refuse aussi une version plus ancienne que celle en service, sauf avec `--allow-downgrade`.
En revanche, si les contrôles d'une mise à jour ont échoué, corrigez la cause et relancez la même mise à jour : la
version laissée sur le disque est remplacée.

### Premier démarrage après la 0.10 ou une version plus ancienne

Au premier démarrage après cette mise à jour, le serveur renomme une fois pour toutes les fichiers et les dossiers dont
le nom est accentué. Jusqu'à la 0.10, il gardait le nom tel que l'appareil l'envoyait. Or macOS envoie « é » sous la
forme de deux caractères, alors que les autres appareils n'en utilisent qu'un. Tous les noms prennent maintenant cette
seconde forme, et les partages, les liens, les versions et les éléments de la corbeille suivent. Un fichier
`.names-composed`, dans le dossier de données, indique que c'est fait.

Il peut arriver que les deux formes d'un même nom existent côte à côte. Le serveur garde alors les deux fichiers, et
laisse tel quel celui qui vient du Mac. Il note son chemin dans un avertissement du journal (`journalctl -u tidhold`).
Renommez l'un des deux pour y accéder.

## Revenir en arrière

```sh
/opt/tidhold/bin/tidholdctl rollback
```

L'outil remet en service la version précédente et la vérifie. La base reste celle d'aujourd'hui, et l'ancienne version
sait la lire. En effet, une version ne fait qu'ajouter des éléments au schéma de la base. Ce qui ne sert plus n'est
supprimé qu'à la version suivante (ADR 0004).

Si l'ancienne version ne fonctionne pas avec cette base, revenez aussi à l'ancienne base :

```sh
/opt/tidhold/bin/tidholdctl rollback --restore-database
```

Vous perdez alors ce qui a été fait depuis la mise à jour. L'outil :

1. arrête le service ;
2. met la base actuelle de côté (`tidhold.db.replaced-<date>`) ;
3. remet en place la sauvegarde que le serveur a écrite au premier démarrage de la version actuelle ;
4. démarre la version précédente.

Les modifications perdues existent encore dans la copie mise de côté. S'il n'y a pas de sauvegarde écrite depuis le
changement de version, l'outil refuse de continuer.

## Autres commandes

| Commande | Effet |
|----------|-------|
| `tidholdctl status` | Affiche la version en service, la précédente et toutes celles qui sont installées. Dit si le serveur répond à `/health/ready`. |
| `tidholdctl prune` | Supprime les anciennes versions et n'en garde que `Tidhold:Releases:ReleasesToKeep`. La version en service et la précédente restent toujours. |
| `tidholdctl allowed-networks clear [--administration \| --signed-in-area \| --all]` | Vide les listes de **Administration > Réseaux autorisés** (les deux par défaut), puis redémarre le serveur. À utiliser quand un changement d'adresse vous a fermé l'accès. Les réseaux inscrits dans le fichier de réglages ne changent pas. |
| `tidholdctl lockdown` | Redémarre le serveur en mode verrouillé. Tout le monde est déconnecté, les mots de passe d'application sont révoqués, les liens publics sont suspendus et seuls les administrateurs peuvent se connecter. Voir [Si le serveur a été compromis](emergency.fr.md). |
| `tidholdctl lockdown --lift` | Redémarre le serveur et lève le verrouillage. |
| `tidholdctl backup [--list \| --enable \| --disable]` | Sans option, copie le serveur dans `Tidhold:Backups:Destination` et vérifie la copie. Avec une option, liste les copies, active la sauvegarde de chaque nuit ou la désactive. Voir [Sauvegardes](backups.fr.md). |
| `tidholdctl restore <copie> [--force]` | Remet une copie en place et garde de côté ce qu'elle remplace. Le serveur est arrêté pendant ce temps, puis redémarré et contrôlé. Voir [Sauvegardes](backups.fr.md). |
| `tidholdctl recover-admin <nom-utilisateur> [--make-administrator]` | Redémarre le serveur et rend un compte administrateur à son titulaire. Supprime son mot de passe, ses seconds facteurs, ses clés d'accès, ses mots de passe d'application et ses jetons d'API, puis affiche un lien à usage unique pour choisir un nouveau mot de passe. Sans `--make-administrator`, le compte doit déjà être administrateur. |
| `tidholdctl import-nextcloud <adresse> <utilisateur-nextcloud> [--into <nom-utilisateur>] [--allow-http]` | Copie les agendas, les carnets d'adresses et les fichiers d'un compte Nextcloud dans un compte Tidhold. Voir [Passer de Nextcloud à Tidhold](../guides/nextcloud-migration.fr.md). |

L'outil se termine avec le code `0` si tout s'est bien passé, `1` si l'opération a échoué, et `2` si la ligne de
commande ou les réglages sont incorrects.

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

Le service n'a le droit d'écrire que dans `/var/lib/tidhold`. Pour qu'il puisse utiliser un autre disque :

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

La dernière commande doit afficher le nouveau dossier à côté de `/var/lib/tidhold`. Les mises à jour conservent les
fichiers que vous placez dans `tidhold.service.d`. N'utilisez pas `systemctl edit` ici : si vos lignes restent dans la
partie commentée de son éditeur, il n'enregistre rien.

## Corbeille

Un fichier ou un dossier supprimé part dans la corbeille de son propriétaire. C'est un dossier `trash`, à la racine de
son emplacement de stockage, à côté de `homes`. Le serveur efface le fichier définitivement au bout de
`Tidhold:Trash:RetentionDays` jours (30 par défaut). D'ici là, ce fichier occupe toujours de la place sur le disque et
dans vos sauvegardes.

Vous ne pouvez pas retirer un emplacement de stockage dont la corbeille contient encore quelque chose. Demandez aux
utilisateurs de la vider ou de restaurer leurs fichiers, ou attendez la fin du délai.

## Comptes supprimés et quotas

Quand vous supprimez un compte dans l'administration, ses fichiers ne sont pas effacés tout de suite. Son dossier
personnel et sa corbeille passent dans un dossier `deleted/<enregistrement>`, à la racine de leur emplacement de
stockage, à côté de `homes`. Le compte, ses partages et ses liens publics disparaissent, et vous pouvez réutiliser son
nom d'utilisateur.

Dans l'administration, la liste **Comptes supprimés** montre ce qui est conservé et la place occupée. Pour remettre ces
fichiers à quelqu'un, copiez-les depuis `deleted/<enregistrement>/home` sur le disque. Quand vous n'en avez plus besoin,
cliquez sur **Supprimer les fichiers** : cette suppression est définitive.

Vous ne pouvez pas retirer un emplacement de stockage qui contient encore les fichiers d'un compte supprimé. De même,
vous ne pouvez supprimer un compte ou ses fichiers que si tous les emplacements de stockage qui peuvent les contenir
sont accessibles.

Pour qu'une seule personne ne remplisse pas le disque de tout le monde, limitez l'espace de chaque compte.
`Tidhold:Quotas:DefaultBytes` fixe la limite par défaut. Vous pouvez ensuite, dans l'administration, donner à un compte
une autre limite, ou aucune. Les fichiers de la corbeille comptent jusqu'à leur suppression définitive.
Les gros fichiers que Tidhold Sync n'a pas fini d'envoyer comptent aussi, jusqu'à leur arrivée ou leur expiration.
