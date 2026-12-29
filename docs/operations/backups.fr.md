# Sauvegardes

[Documentation](../README.fr.md) · [English version](backups.md)

`tidholdctl backup` copie tout ce qui est propre à votre serveur Tidhold : la base de données, les fichiers de chaque
emplacement de stockage, les clés de session et les réglages. Choisissez où ranger les copies, de préférence sur un
autre disque. La sauvegarde se fait ensuite toute seule, chaque nuit.

Tidhold vérifie chaque copie et supprime les plus anciennes. Si une sauvegarde échoue, vous êtes prévenu par les alertes
que vous recevez déjà. L'[ADR 0050](../adr/0050-scheduled-backups-with-tidholdctl.md) explique ces choix.

## Contenu d'une copie

Chaque copie est un dossier qui porte l'heure de son début, en UTC, par exemple `20261223-033000`. Vous y trouvez :

| Dossier | Contenu |
|---------|---------|
| `database/tidhold.db` | La base de données : comptes, partages, liens, versions, corbeille, agendas, contacts, discussions. Le serveur continue de fonctionner pendant la copie, et la base copiée reste cohérente. |
| `files/<id de l'emplacement>/` | Les fichiers de chaque emplacement de stockage, tels quels. Le dossier porte l'identifiant de l'emplacement dans la base. |
| `keys/` | Les clés de session. Sans elles, le serveur restauré ne pourrait plus lire les sessions ni les seconds facteurs déjà enregistrés. |
| `settings/` | `/etc/tidhold` et `/etc/systemd/system/tidhold.service.d`, rangés sous leur chemin complet. |
| `manifest.json` | La date de la copie, ce qu'elle contient et le résultat de sa vérification. |

Tidhold laisse de côté ce qui peut être réinstallé ou recalculé : la version installée (`/opt/tidhold`), les miniatures
et les aperçus. Il ne copie pas non plus les journaux, ni les copies de la base faites avant une migration. S'il trouve
un lien dans les données, il l'ignore et ne le suit jamais.

Vous pouvez ouvrir une copie avec n'importe quel gestionnaire de fichiers : tout y est. Elle n'occupe pourtant que la
place de ce qui a changé depuis la précédente. Un fichier inchangé est partagé entre les deux copies par un lien
physique, et n'est donc stocké qu'une fois. Pour une photothèque de 500 Go, la copie du jour ne pèse que les changements
du jour. Si le contrôle trouve un fichier abîmé dans une copie, la sauvegarde suivante le recopie au lieu de le partager.

## Choisir une destination

1. Montez le disque de sauvegarde, par exemple sur `/mnt/backup`. Ajoutez une ligne dans `/etc/fstab` pour le retrouver
   après un redémarrage. Dans un conteneur Proxmox, ajoutez-le comme point de montage du conteneur.
2. Créez le dossier des copies au nom du compte `tidhold`, pour qu'aucun autre compte ne puisse le lire :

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

4. Activez la sauvegarde de chaque nuit :

   ```bash
   tidholdctl backup --enable
   systemctl list-timers tidhold-backup.timer
   ```

La sauvegarde a lieu à 3 h 30. Si le serveur était éteint à ce moment-là, elle part au démarrage suivant.

- Pour changer l'heure, donnez à `Tidhold:Backups:Schedule` un événement calendaire de systemd (par exemple
  `*-*-* 01:00:00` ou `Sun 04:00`), puis relancez `tidholdctl backup --enable`.
- Pour garder plus ou moins de copies, modifiez `Tidhold:Backups:CopiesToKeep`. Tidhold en garde sept par défaut.
- Pour arrêter les sauvegardes, lancez `tidholdctl backup --disable`. Les copies déjà faites restent en place, et
  Tidhold ne vous alerte plus sur la dernière. Si vous en refaites une plus tard et qu'elle échoue, vous êtes prévenu. Si vous les aviez arrêtées avec une version antérieure à
  la 0.16.0, relancez cette commande une fois pour que l'alerte disparaisse.

Tous les réglages figurent dans la [référence de configuration](../configuration.fr.md#sauvegardes).

Rangez les copies à l'écart de ce que vous sauvegardez. Si la destination se trouve dans le dossier de données, dans un
emplacement de stockage, dans les clés ou dans les réglages, ou si l'un d'eux se trouve dans la destination, la
sauvegarde refuse de démarrer.

## Faire une copie tout de suite

```bash
tidholdctl backup
```

Lancez cette commande en root. Elle travaille ensuite sous le compte `tidhold`, puis affiche ce qu'elle a copié et le
résultat de la vérification :

```
Copy 20261223-140210 written to /mnt/backup/tidhold: 18204 files, 512.4 GB. 41 files (88.3 MB) copied, 18163 linked from 20261223-033000.
Check passed: database ok, 20 files compared with their source.
Removed the old copy 20261216-033000.
```

La première copie est la plus longue, car il faut copier tous les fichiers. La nuit, la sauvegarde laisse la priorité au
serveur pour le processeur et le disque : il reste réactif pendant ce temps.

## Vérification d'une copie

Une copie n'est utile que si l'on peut la relire. Après chaque sauvegarde, Tidhold fait deux contrôles :

- Il ouvre la base copiée en lecture seule et lui fait passer le contrôle `PRAGMA integrity_check` de SQLite.
- Il relit `Tidhold:Backups:CheckSampleSize` fichiers copiés, tirés au hasard (20 par défaut). Leur empreinte
  SHA-256 doit être celle de l'original. Si un fichier a changé pendant la sauvegarde, il n'est pas comparé, et la copie
  suivante le reprendra.

La vérification échoue aussi quand un fichier est illisible ou qu'un emplacement de stockage est injoignable.

Une copie qui n'a pas passé la vérification reste sur le disque, pour que vous puissiez l'examiner. Aucune copie plus
ancienne n'est supprimée à cause d'elle. Pour la restaurer malgré tout, il faut ajouter `--force`.

## Voir les copies et le dernier résultat

```bash
tidholdctl backup --list
```

```
20261223-033000  2026-12-23 03:41 UTC  512.4 GB (88.3 MB new)  18204 files  check passed
20261222-033000  2026-12-22 03:39 UTC  512.3 GB (1.2 GB new)  18190 files  check passed
```

La première taille est celle de la copie entière. Entre parenthèses, vous voyez la place que cette copie a réellement
prise sur le disque.

Vous retrouvez le résultat de la dernière sauvegarde à trois endroits :

- **Administration > Diagnostic** montre sa date, sa taille et sa destination, ou la raison de son échec. Le contrôle
  `backup` passe à Degraded quand la sauvegarde a échoué, quand la vérification a échoué, ou quand aucune sauvegarde n'a
  réussi depuis deux jours (`Tidhold:Notifications:BackupMaximumAge`).
- Vous recevez alors une alerte par ntfy, e-mail ou webhook, comme pour les autres contrôles
  ([Diagnostic et notifications](notifications.fr.md)). Elle donne le nombre de problèmes et l'endroit où les lire,
  jamais leur texte, car il cite vos fichiers et vos dossiers. Vous trouverez ce texte dans le diagnostic, ou avec
  `tidholdctl backup --list` si c'est la vérification qui a échoué.
- `GET /api/v1/status` donne l'heure et le résultat à Home Assistant, sans la destination ni les problèmes
  ([API](../api.fr.md)).

## Restaurer une copie

```bash
tidholdctl backup --list
tidholdctl restore 20261223-033000
```

La commande `restore` arrête le serveur et remet en place la base de données, les clés de session et les fichiers de
chaque emplacement de stockage. Elle redémarre ensuite le serveur et attend qu'il réponde, comme lors d'une mise à jour.

Elle refuse de continuer dans deux cas. Pour passer outre, ajoutez `--force`.

- La copie n'a pas passé sa vérification, ou n'a pas de manifeste.
- Le disque d'un emplacement n'est pas monté : le fichier `.tidhold-location-…` y manque. Si l'ancien disque est perdu
  et que vous restaurez sur un disque neuf, c'est normal, et `--force` est la bonne réponse.

Une fois qu'elle a commencé à remettre des fichiers, la restauration va jusqu'au bout, même si vous faites Ctrl+C ou si la
connexion se coupe.

Si elle doit s'arrêter en route, par exemple parce que le disque est plein, le serveur reste arrêté. Il peut manquer des
fichiers à ce moment-là, et Tidhold Sync les croirait supprimés. Corrigez la cause affichée à l'écran, puis relancez la même
commande `restore`. Tant qu'aucune restauration n'a réussi, le serveur ne démarre pas, même si la machine redémarre, et les
commandes `tidholdctl update` et `tidholdctl rollback` sont refusées. `tidholdctl status` le rappelle.

Si vous préférez renoncer et démarrer le serveur en l'état, supprimez la marque de la restauration inachevée. Mettez
d'abord Tidhold Sync en pause sur tous les ordinateurs, sinon il y supprimerait les fichiers qui manquent sur le serveur :

```bash
rm /opt/tidhold/restore-unfinished
systemctl start tidhold
```

Rien n'est perdu : ce que la restauration remplace part dans un dossier `.tidhold-replaced-<heure>`. Vous trouvez ce
dossier :

- dans le dossier de données, pour la base (`tidhold.db` avec ses fichiers `-wal` et `-shm`) ;
- à la racine du dossier des clés et de chaque emplacement de stockage, pour les fichiers qui manquent dans la copie ou
  qui y sont dans une autre version. Ils gardent le même chemin relatif.

Un fichier identique des deux côtés ne bouge pas. Si vous n'avez perdu que quelques fichiers, la restauration est donc
rapide et prend peu de place. Quand tout est revenu à la normale, supprimez les dossiers `.tidhold-replaced-<heure>`.

Pour annuler une restauration, arrêtez le serveur (`systemctl stop tidhold`), remettez le contenu de chacun de ces
dossiers à la place de ce qui a été restauré, puis redémarrez le serveur.

Avant de toucher à quoi que ce soit, la commande contrôle chaque emplacement de stockage que cite la base copiée. Elle
s'arrête si :

- le dossier de l'emplacement n'existe pas, par exemple parce que son disque n'est pas monté ;
- ce dossier est un lien ou un dossier système ;
- il contient le dossier de données, ou recoupe le dossier des clés ou la destination. La restauration mettrait alors de
  côté ce qu'elle vient de remettre en place.

Montez le disque, ou créez le dossier pour le compte `tidhold`, puis relancez la restauration. Si un emplacement était
injoignable au moment de la sauvegarde, il manque dans la copie, et la restauration n'y touche pas.

Les réglages ne sont pas restaurés : le serveur que vous réparez doit continuer à démarrer comme avant. Si vous
installez un nouveau serveur à partir d'une copie, installez d'abord Tidhold. Recopiez ensuite à la main les fichiers de
`settings/` (`settings/etc/tidhold/` va dans `/etc/tidhold/`), indiquez la destination, puis lancez
`tidholdctl restore`.

## Garder une copie ailleurs

Gardez au moins une copie hors d'atteinte du serveur. Le compte `tidhold` peut écrire dans la destination : un attaquant
qui prend la main sur le serveur peut donc effacer les copies. Un disque peut aussi lâcher en même temps que le serveur.
[Durcir un serveur Tidhold](hardening.fr.md#6-des-sauvegardes-quune-attaque-ne-peut-pas-effacer) détaille les solutions.
En voici deux :

- Branchez de temps en temps un disque externe, et copiez-y la destination avec
  `rsync -aH /mnt/backup/tidhold/ /media/usb/tidhold/`. N'oubliez pas `-H`, qui conserve les liens physiques. Sans lui,
  chaque copie occupe sa taille entière.
- Envoyez la destination vers une autre machine ou un autre site, avec Proxmox Backup Server, restic ou borg. Lancez cet
  outil depuis l'hôte plutôt que depuis le conteneur.

Les copies ne sont pas chiffrées. Si le disque de sauvegarde ou la copie externe risque d'être volé, chiffrez-le.

## Quand une sauvegarde échoue

| Message | Que faire |
|---------|-----------|
| `The destination /mnt/backup/tidhold does not exist. Is its disk mounted?` | Montez le disque. La prochaine exécution fera une copie et l'alerte prendra fin. |
| `No destination is set` | Renseignez `Tidhold:Backups:Destination`, comme indiqué plus haut. |
| `Another backup or restore is using ...` | Attendez la fin de l'autre exécution. |
| `Tidhold cannot write in ...` | Le disque est monté en lecture seule, ou le compte `tidhold` n'a pas le droit d'y écrire. Remontez-le en lecture et écriture, ou corrigez le propriétaire de la destination. Pour restaurer, en revanche, un disque en lecture seule suffit. |
| `The copy stopped: No space left on device` | Libérez de la place sur le disque de sauvegarde, ou baissez `Tidhold:Backups:CopiesToKeep`. La copie à moitié écrite a été supprimée. |
| `... differs from its source` | Un fichier copié n'est pas identique à l'original. Examinez le disque de sauvegarde (`dmesg`, `smartctl`), puis relancez `tidholdctl backup`. |
| `The copied database fails its integrity check` | Relancez `tidholdctl backup`. Si l'échec se répète, la base du serveur est peut-être abîmée : consultez son journal. |

Pour lire le journal de chaque sauvegarde, lancez `journalctl -u tidhold-backup`.
