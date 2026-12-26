# Sauvegardes

`tidholdctl backup` copie un serveur Tidhold dans un autre dossier, de préférence sur un autre disque : la base de
données, les fichiers de chaque emplacement de stockage, les clés de session et les réglages. Une fois la destination
choisie, un minuteur lance la sauvegarde chaque nuit. Chaque copie est vérifiée, un nombre fixé de copies est conservé,
et un échec vous parvient par les alertes que vous recevez déjà. Les raisons de ces choix figurent dans
l'[ADR 0050](../adr/0050-scheduled-backups-with-tidholdctl.md).

## Contenu d'une copie

Chaque copie est un dossier de la destination, nommé d'après son heure de début en UTC, par exemple `20261223-033000` :

| Dossier | Contenu |
|---------|---------|
| `database/tidhold.db` | La base de données, lue dans un état cohérent pendant que le serveur fonctionne : comptes, partages, liens, versions, corbeille, agendas, contacts, discussions. |
| `files/<id de l'emplacement>/` | Les fichiers de chaque emplacement de stockage, tels quels. L'identifiant est celui de l'emplacement dans la base. |
| `keys/` | Les clés de session. Sans elles, les sessions et les seconds facteurs enregistrés avant une restauration deviennent illisibles. |
| `settings/` | `/etc/tidhold` et `/etc/systemd/system/tidhold.service.d`, rangés sous leur chemin complet. |
| `manifest.json` | La date de la copie, ce qu'elle contient et le résultat de sa vérification. |

Une copie ne contient ni la version installée elle-même (`/opt/tidhold`), ni les miniatures et aperçus (recalculés à la
demande), ni les journaux, ni les copies de la base faites avant une migration. Les liens trouvés dans les données sont
écartés, jamais suivis.

Chaque copie est complète et se parcourt avec n'importe quel gestionnaire de fichiers. Un fichier inchangé depuis la
copie précédente n'est pas recopié : les deux copies le partagent par un lien physique et il n'occupe la place qu'une
fois. La copie quotidienne d'une photothèque de 500 Go ne prend donc que la place de ce qui a changé ce jour-là.

## Choisir une destination

1. Montez le disque de sauvegarde, par exemple sur `/mnt/backup`, avec une ligne dans `/etc/fstab` pour qu'il revienne
   après un redémarrage. Dans un conteneur Proxmox, ajoutez-le comme point de montage du conteneur.
2. Créez le dossier des copies pour le compte `tidhold`, afin qu'aucun autre compte ne puisse le lire :

   ```bash
   install -d -m 700 -o tidhold -g tidhold /mnt/backup/tidhold
   ```

3. Indiquez-le dans `/etc/tidhold/tidholdctl.json` :

   ```json
   {
     "Tidhold": {
       "Backups": {
         "Destination": "/mnt/backup/tidhold"
       }
     }
   }
   ```

4. Activez le minuteur :

   ```bash
   tidholdctl backup --enable
   systemctl list-timers tidhold-backup.timer
   ```

La sauvegarde a lieu chaque nuit à 3 h 30. Si le serveur était éteint à l'heure prévue, elle part au démarrage suivant.
Pour changer l'heure, donnez à `Tidhold:Backups:Schedule` un événement calendaire de systemd (par exemple
`*-*-* 01:00:00` ou `Sun 04:00`), puis relancez `tidholdctl backup --enable`. `tidholdctl backup --disable` arrête le
minuteur sans toucher aux copies. `Tidhold:Backups:CopiesToKeep` fixe le nombre de copies conservées, sept par défaut.
Tous les réglages figurent dans la [référence de configuration](../configuration.fr.md#sauvegardes).

La destination ne doit pas se trouver dans le dossier de données, dans un emplacement de stockage, dans les clés ou
dans les réglages. Aucun d'eux ne doit non plus se trouver dans la destination. Sinon, la sauvegarde refuse de
démarrer.

## Faire une copie tout de suite

```bash
tidholdctl backup
```

La commande se lance en root et fait son travail sous le compte `tidhold`. Elle affiche ce qu'elle a copié et le
résultat de la vérification :

```
Copy 20261223-140210 written to /mnt/backup/tidhold: 18204 files, 512.4 GB. 41 files (88.3 MB) copied, 18163 linked from 20261223-033000.
Check passed: database ok, 20 files compared with their source.
Removed the old copy 20261216-033000.
```

La première copie est la plus longue, puisque tous les fichiers sont copiés. Lancée par le minuteur, la sauvegarde
s'exécute avec une priorité basse pour le processeur et le disque, et le serveur reste réactif pendant ce temps.

## Vérification d'une copie

Après chaque copie, la base copiée est ouverte en lecture seule et doit passer le contrôle `PRAGMA integrity_check` de
SQLite. Ensuite, `Tidhold:Backups:CheckSampleSize` fichiers copiés, 20 par défaut et tirés au hasard, sont relus : leur
empreinte SHA-256 doit être celle de leur source. Un fichier modifié pendant la sauvegarde n'est pas comparé, puisque la
copie suivante le reprendra. Un fichier illisible ou un emplacement de stockage injoignable fait aussi échouer la
vérification.

Une copie dont la vérification échoue est gardée pour que vous puissiez l'examiner. Elle ne supprime aucune copie plus
ancienne, et une restauration la refuse sauf si vous insistez.

## Voir les copies et le dernier résultat

```bash
tidholdctl backup --list
```

```
20261223-033000  2026-12-23 03:41 UTC  512.4 GB (88.3 MB new)  18204 files  check passed
20261222-033000  2026-12-22 03:39 UTC  512.3 GB (1.2 GB new)  18190 files  check passed
```

La taille est celle de la copie entière. Le chiffre entre parenthèses est ce que cette copie a ajouté sur le disque.

Le serveur lit le résultat de la dernière sauvegarde :

- **Administration > Diagnostic** affiche la dernière sauvegarde, sa date, sa taille et sa destination, ou la raison de
  son échec. Son contrôle `backup` passe à Degraded quand la dernière sauvegarde a échoué, quand sa vérification a
  échoué, ou quand aucune sauvegarde n'a réussi depuis deux jours (`Tidhold:Notifications:BackupMaximumAge`).
- Un contrôle `backup` à Degraded envoie une alerte par ntfy, e-mail ou webhook, comme les autres contrôles
  ([Diagnostic et notifications](notifications.fr.md)). L'alerte indique combien de problèmes ont été relevés et où les
  lire, jamais leur texte, qui nomme vos fichiers et vos dossiers. Vous les trouverez dans le diagnostic, ou avec
  `tidholdctl backup --list` quand c'est la vérification d'une copie qui a échoué.
- `GET /api/v1/status` fournit l'heure et le résultat de la dernière sauvegarde à Home Assistant, sans la destination
  ni les problèmes ([API](../api.fr.md)).

## Restaurer une copie

```bash
tidholdctl backup --list
tidholdctl restore 20261223-033000
```

`restore` arrête le serveur, remet en place la base de données, les clés de session et les fichiers de chaque
emplacement de stockage, puis redémarre le serveur et attend qu'il réponde, comme lors d'une mise à jour. La commande
refuse une copie dont la vérification a échoué, ou qui n'a pas de manifeste, sauf si vous ajoutez `--force`.

Elle refuse aussi d'écrire dans un emplacement dont le disque n'est pas monté : le fichier `.tidhold-location-…` y manque.
Si l'ancien disque est perdu et que vous restaurez sur un disque neuf, ajoutez `--force`.

Une restauration ne fait rien perdre. Ce qu'elle remplace part dans un dossier `.tidhold-replaced-<heure>` :

- dans le dossier de données, pour la base (`tidhold.db` avec ses fichiers `-wal` et `-shm`) ;
- à la racine du dossier des clés et de chaque emplacement de stockage, pour les fichiers absents de la copie ou présents
  dans une autre version, au même chemin relatif.

Un fichier identique dans la copie et sur place ne bouge pas : restaurer après la perte de quelques fichiers va vite et
demande peu de place. Une fois le serveur revenu à la normale, supprimez ces dossiers. Pour annuler une restauration,
arrêtez le serveur (`systemctl stop tidhold`), remettez le contenu de chaque dossier `.tidhold-replaced-<heure>` à la
place de ce qui a été restauré, puis redémarrez-le.

Avant de toucher à quoi que ce soit, la restauration contrôle chaque emplacement de stockage nommé par la base copiée.
Elle s'arrête si le dossier d'un emplacement n'existe pas (disque non monté), ou s'il s'agit d'un lien ou d'un dossier
système. Elle s'arrête aussi devant un emplacement qui contient le dossier de données, ou qui recoupe le dossier des
clés ou la destination : la restauration mettrait de côté ce qu'elle vient de remettre en place. Montez le disque, ou
créez le dossier pour le compte `tidhold`, puis relancez la restauration. Un emplacement absent de la copie, parce qu'il
était injoignable au moment de la sauvegarde, reste tel quel.

Les réglages ne sont pas restaurés, car une restauration ne doit pas changer la façon dont démarre le serveur que vous
réparez. Pour mettre en place un nouveau serveur à partir d'une copie, installez Tidhold, recopiez à la main les
fichiers de `settings/` (`settings/etc/tidhold/` va dans `/etc/tidhold/`), indiquez la destination, puis lancez
`tidholdctl restore`.

## Garder une copie ailleurs

Le compte `tidhold` peut écrire dans la destination : une attaque qui prend la main sur le serveur, ou un disque qui
lâche en même temps que lui, peut emporter les copies. Gardez au moins une copie hors d'atteinte, comme l'explique
[Durcir un serveur Tidhold](hardening.fr.md#6-des-sauvegardes-quune-attaque-ne-peut-pas-effacer) :

- un disque externe branché de temps en temps, copié avec `rsync -aH /mnt/backup/tidhold/ /media/usb/tidhold/`
  (`-H` conserve les liens physiques, sans quoi chaque copie occupe sa taille entière) ;
- ou un outil qui envoie la destination vers une autre machine ou un autre site, comme Proxmox Backup Server, restic ou
  borg, lancé depuis l'hôte plutôt que depuis le conteneur.

Les copies ne sont pas chiffrées. Chiffrez le disque de sauvegarde, ou la copie externe, si l'un d'eux risque d'être
volé.

## Quand une sauvegarde échoue

| Message | Que faire |
|---------|-----------|
| `The destination /mnt/backup/tidhold does not exist. Is its disk mounted?` | Montez le disque. La prochaine exécution fera une copie et l'alerte prendra fin. |
| `No destination is set` | Renseignez `Tidhold:Backups:Destination`, comme indiqué plus haut. |
| `Another backup or restore is using ...` | Attendez la fin de l'autre exécution. |
| `Tidhold cannot write in ...` | Le disque est monté en lecture seule, ou le compte `tidhold` n'a pas le droit d'y écrire. Remontez-le en lecture et écriture, ou corrigez le propriétaire de la destination. Une restauration depuis un disque en lecture seule fonctionne. |
| `The copy stopped: No space left on device` | Libérez de la place sur le disque de sauvegarde, ou baissez `Tidhold:Backups:CopiesToKeep`. La copie à moitié écrite a été supprimée. |
| `... differs from its source` | La copie d'un fichier ne correspond pas. Examinez le disque de sauvegarde (`dmesg`, `smartctl`), puis relancez `tidholdctl backup`. |
| `The copied database fails its integrity check` | Relancez `tidholdctl backup`. Si l'échec se répète, la base du serveur est peut-être abîmée : consultez son journal. |

systemd conserve le journal de chaque exécution : `journalctl -u tidhold-backup`.
