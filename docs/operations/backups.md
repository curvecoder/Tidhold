# Backups

[Documentation](../README.md) · [Version française](backups.fr.md)

`tidholdctl backup` copies a Tidhold server to another folder, preferably on another disk: the database, the files of
every storage location, the session keys and the settings. A timer runs it every night once a destination is set. Each
copy is checked, a set number is kept, and a failure reaches you through the alerts you already receive. The choices
behind it are in [ADR 0050](../adr/0050-scheduled-backups-with-tidholdctl.md).

## What a copy holds

Each copy is a folder of the destination named after the time it started, in UTC, such as `20261223-033000`:

| Folder | Content |
|--------|---------|
| `database/tidhold.db` | The database, read in a consistent state while the server runs: accounts, shares, links, versions, trash, calendars, contacts, chat. |
| `files/<location id>/` | The files of each storage location, as plain files. The id is the one of the location in the database. |
| `keys/` | The session keys. Without them, sessions and second factors stored before a restore can no longer be read. |
| `settings/` | `/etc/tidhold` and `/etc/systemd/system/tidhold.service.d`, under their full path. |
| `manifest.json` | When the copy was made, what it holds, and the result of its check. |

A copy does not hold the release itself (`/opt/tidhold`), the thumbnails and previews (rebuilt on demand), the logs,
or the database copies written before a migration. Links found in the data are left out, never followed.

Every copy is complete and can be browsed with any file manager. A file that has not changed since the previous copy
is not copied again: both copies share it through a hard link, so it takes room once. A daily copy of a 500 GB photo
library therefore takes the room of what changed that day. When a check finds a damaged file in a copy, the next backup
copies that file again instead of sharing it.

## Set a destination

1. Mount the backup disk, for example on `/mnt/backup`, with a line in `/etc/fstab` so that it comes back after a
   restart. In a Proxmox container, add it as a mount point of the container.
2. Create the folder of the copies for the `tidhold` account, so that no other account can read it:

   ```bash
   install -d -m 700 -o tidhold -g tidhold /mnt/backup/tidhold
   ```

3. Name it in `/etc/tidhold/tidholdctl.json`:

   ```json
   {
     "Tidhold": {
       "Backups": {
         "Destination": "/mnt/backup/tidhold"
       }
     }
   }
   ```

4. Turn the timer on:

   ```bash
   tidholdctl backup --enable
   systemctl list-timers tidhold-backup.timer
   ```

The backup runs at 03:30 every night. A run missed while the server was off happens at the next start. To change the
time, set `Tidhold:Backups:Schedule` to a systemd calendar event (such as `*-*-* 01:00:00` or `Sun 04:00`), then run
`tidholdctl backup --enable` again. `tidholdctl backup --disable` turns the timer off and keeps the copies.
Tidhold then no longer warns about the last one, but a copy you make later still raises an alert when it fails. If you turned it off with a version before 0.16.0, run that command
once more to end the alert.
`Tidhold:Backups:CopiesToKeep` sets how many copies are kept, seven by default. Every setting is in the
[configuration reference](../configuration.md#backups).

The destination must not be inside the data folder, a storage location, the keys or the settings, and none of them
may be inside it: the backup refuses to start.

## Make a copy now

```bash
tidholdctl backup
```

The command runs as root and does its work as the `tidhold` account. It prints what it copied and the result of the
check:

```
Copy 20261223-140210 written to /mnt/backup/tidhold: 18204 files, 512.4 GB. 41 files (88.3 MB) copied, 18163 linked from 20261223-033000.
Check passed: database ok, 20 files compared with their source.
Removed the old copy 20261216-033000.
```

The first copy takes the longest, since every file is copied. Under the timer, the backup runs at a low processor and
disk priority, so the server stays responsive while it works.

## How a copy is checked

After each copy, the copied database is opened read-only and must pass SQLite's `PRAGMA integrity_check`. Then
`Tidhold:Backups:CheckSampleSize` copied files, 20 by default and drawn at random, are read again and must have the same
SHA-256 hash as their source. A file that changed during the backup is not compared, since the next copy will take it.
A file that could not be read, or a storage location that could not be reached, fails the check too.

A copy that fails its check is kept, so that you can look at it, but it removes no older copy, and a restore refuses it
unless you insist.

## See the copies and the last result

```bash
tidholdctl backup --list
```

```
20261223-033000  2026-12-23 03:41 UTC  512.4 GB (88.3 MB new)  18204 files  check passed
20261222-033000  2026-12-22 03:39 UTC  512.3 GB (1.2 GB new)  18190 files  check passed
```

The size is that of the whole copy. The figure in brackets is what this copy added to the disk.

The server reads the result of the last backup:

- **Administration > Diagnostics** shows the last backup, its date, size and destination, or why it failed. Its
  `backup` check turns Degraded when the last backup failed, when its check failed, or when no backup has succeeded for
  two days (`Tidhold:Notifications:BackupMaximumAge`).
- A Degraded `backup` check sends an alert by ntfy, e-mail or webhook, as the other checks do
  ([Diagnostics and notifications](notifications.md)). The alert gives the number of problems and where to read them,
  never the problems themselves, since they name your files and folders. Read them in the diagnostics, or with
  `tidholdctl backup --list` when the check of a copy failed.
- `GET /api/v1/status` gives the time and result of the last backup to Home Assistant, without the destination or the
  problems ([API](../api.md)).

## Restore a copy

```bash
tidholdctl backup --list
tidholdctl restore 20261223-033000
```

`restore` stops the server, puts back the database, the session keys and the files of every storage location, then
starts the server and waits for it to answer, as an update does. It refuses a copy whose check failed, or that has no
manifest, unless you add `--force`.

It also refuses to write to a storage location whose disk is not mounted, which it knows from the missing
`.tidhold-location-…` file. If the old disk is lost and you restore to a new one, add `--force`.

Once it has begun to put files back, a restore goes on to its end, even if you press Ctrl+C or lose the connection.

If it has to stop half-way, on a full disk for example, the server stays stopped. Files may be missing at that moment, and
Tidhold Sync would take them for deleted. Correct the cause shown on the screen, then run the same `restore` command again.
Until a restore succeeds, the server does not start, even when the machine restarts, and `tidholdctl update` and
`tidholdctl rollback` refuse to run. `tidholdctl status` recalls it.

To give up and start the server as it is, delete the note of the unfinished restore. Pause Tidhold Sync on every computer
first, so that it does not delete the files that are missing on the server:

```bash
rm /opt/tidhold/restore-unfinished
systemctl start tidhold
```

Nothing is lost by a restore. What it replaces is moved to a `.tidhold-replaced-<time>` folder:

- in the data folder, for the database (`tidhold.db` with its `-wal` and `-shm` files);
- at the root of the keys folder and of each storage location, for the files that the copy does not hold or holds in
  another version, at the same relative path.

A file that is the same in the copy and in place stays where it is, so a restore after the loss of a few files is quick
and needs little room. Once the server works as expected, remove these folders. To undo a restore, stop the server
(`systemctl stop tidhold`), move the content of each `.tidhold-replaced-<time>` folder back over the restored one, then
start it again.

Before it changes anything, a restore checks every storage location named by the copied database. It stops when the
folder of a location does not exist (a disk not mounted), or is a link or a system folder. It also stops when a location
holds the data folder or overlaps the keys folder or the destination, since the restore would set aside what it has just
put back. Mount the disk, or create the folder for the `tidhold` account, then run the restore again. A location that
the copy does not hold, because it could not be reached when the copy was made, is left as it is.

The settings are not restored, since a restore must not change how the server you are repairing starts. To set up a
new server from a copy, install Tidhold, copy back the files of `settings/` by hand (`settings/etc/tidhold/` goes to
`/etc/tidhold/`), set the destination, then run `tidholdctl restore`.

## Keep a copy elsewhere

The destination can be written by the `tidhold` account: an attack that takes control of the server, or a disk that
dies with it, can take the copies too. Keep at least one copy out of reach, as
[Harden a Tidhold server](hardening.md#6-backups-that-an-attack-cannot-erase) explains:

- an external disk plugged in from time to time, copied with `rsync -aH /mnt/backup/tidhold/ /media/usb/tidhold/`
  (`-H` keeps the hard links, without it each copy takes its full size);
- or a tool that sends the destination to another machine or site, such as Proxmox Backup Server, restic or borg, run
  from the host rather than from the container.

The copies are not encrypted. Encrypt the backup disk, or the off-site copy, if it can be stolen.

## When a backup fails

| Message | What to do |
|---------|------------|
| `The destination /mnt/backup/tidhold does not exist. Is its disk mounted?` | Mount the disk. The next run makes a copy, and the alert ends. |
| `No destination is set` | Set `Tidhold:Backups:Destination`, as above. |
| `Another backup or restore is using ...` | Wait for the other run to end. |
| `Tidhold cannot write in ...` | The disk is mounted read-only, or the `tidhold` account may not write there. Remount it read-write, or fix the owner of the destination. A restore from a read-only disk works. |
| `The copy stopped: No space left on device` | Free room on the backup disk, or lower `Tidhold:Backups:CopiesToKeep`. The half-written copy was removed. |
| `... differs from its source` | The copy of a file does not match. Look at the backup disk (`dmesg`, `smartctl`), then run `tidholdctl backup` again. |
| `The copied database fails its integrity check` | Run `tidholdctl backup` again. If it fails again, the database of the server may be damaged: look at its journal. |

The journal of each run is kept by systemd: `journalctl -u tidhold-backup`.
