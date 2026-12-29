# ADR 0050: Scheduled backups with tidholdctl, hard-linked copies and a status the server reads

**Date**: 2026-12-23
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T47 gives a family server its own backups. The server runs in a small Debian container (one processor, 512 MB of
memory, a slow disk). The files of a family, photos above all, reach hundreds of gigabytes and change little from one
day to the next. The copies of the database written before a migration (ADR 0012) sit on the same disk: they protect
against a failed update, not against a lost disk.

A backup must copy the database in a consistent state while the server writes to it in WAL mode, the files of every
storage location (on several disks), the session keys and the settings. Each copy must be checked, a set number kept,
and a failure must reach the administrator through the alerts of ADR 0023 and the status of ADR 0041. A restore must
be possible from the command line, with the server stopped, and must itself be undoable.

The destination of the copies holds every family file. It must not open a way for an account other than `tidhold`, or
for root, to read or write data it should not.

## Decision

**A command of tidholdctl, run as the service account.** `tidholdctl backup` makes a copy. When root runs it, it starts
itself again through `Tidhold:Backups:ServiceAccountCommand` (`runuser -u tidhold --` by default) and does no work as
root. The systemd timer runs it as `tidhold` directly. Copies therefore belong to `tidhold` without any `chown`, and a
link placed in the data or in the destination cannot make root write elsewhere. Folders are created `0700` and files
`0600` (`0400` when the source was read-only), whatever the umask, since runuser keeps the one of root. The child reads
data the service account can change, so it gets no stream of root's terminal: its input is closed at once and root's
tidholdctl copies its output and errors line by line. It also leaves root's session (`setsid`) before reading anything,
so it cannot open the terminal by name and push keystrokes into root's shell. Root stops it when Ctrl+C cancels the run.

**One folder per copy, complete and plain.** A copy is a folder named after its UTC start time (`20261223-033000`) in
`Tidhold:Backups:Destination`. It holds `database/tidhold.db`, `keys/`, `files/<location id>/` and `settings/<path>/`,
then `manifest.json`, written last. It is written under `.partial-<name>` and renamed once complete, so an interrupted
backup leaves no folder that looks finished. The next backup removes partial folders. A `.lock` file keeps a backup and
a restore from working on the destination at the same time.

**The database through SQLite's online backup.** `SqliteConnection.BackupDatabase` reads one consistent state while the
server keeps writing. A plain file copy could mix pages of two states with the write-ahead log. The copy is switched to
the rollback journal, so it is one file that can be opened read-only from any disk. The storage locations are read from
this copy, so files and database describe the same set of locations.

**Unchanged files hard-linked.** A file whose size and modification time equal those of the same path in the newest
copy that passed its check is hard-linked to it (`link(2)`, as .NET makes symbolic links only). Other files are copied
and given the source's modification time. Each copy is complete and browsable as plain files, and only changed files take
room and disk time. A file system that refuses the link gets a full copy. The tree is read one folder at a time and the
sample of the check is kept by reservoir sampling, so memory does not grow with the number of files. Links found in the
data are never followed and are counted in the manifest. The `.tidhold-replaced-*` folders a restore leaves are skipped.

**Each copy checked.** The copied database is opened read-only and must answer `ok` to `PRAGMA integrity_check`.
`Tidhold:Backups:CheckSampleSize` copied files, drawn at random, must have the SHA-256 hash of their source. A source that
changed since it was copied is not compared, since the server keeps running. A file that could not be read, a storage
location that cannot be reached and a missing keys folder are problems too. The result goes into the manifest. Root
reads the manifests for `restore` and `backup --list` in a folder the service account can write, so each one is opened
without following a link and without waiting on a named pipe, and read only when it is a plain file of at most 1 MiB.

**Rotation after success only.** Once a copy passes, the newest `Tidhold:Backups:CopiesToKeep` copies that passed are
kept and the older ones removed, together with any failed copy older than the newest good one. A copy that fails its
check is kept for inspection and removes nothing. A hard link keeps a file alive as long as one copy names it, so
removing an old copy never damages a newer one.

**A status the server reads.** After each run, tidholdctl writes `backup-status.json` beside the database (the data
folder of the server), whole to a temporary file then renamed: time, result (`succeeded`, `failed`, `check-failed`),
copy, destination, sizes, time of the last success, the problem and the number of problems. The server reads it,
bounded in size, refusing a link and checking each field, for three uses:

- a `backup` health check, Degraded when the last run failed, when its check failed, or when the last success is older
  than `Tidhold:Notifications:BackupMaximumAge`. The existing watch (ADR 0023) turns it into an alert on every channel.
  The check is not part of readiness: an unplugged backup disk must not make an update roll back. Its description,
  which becomes the text of the alerts and of the status endpoint, gives the number of problems and where to read them,
  never the problem itself: that names the family's files and folders, and a `status:read` token may sit in a home
  automation system.
- the diagnostics of the administration, with the destination and the problem, its control characters turned into
  spaces in the downloaded report so that it stays on one line.
- `GET /api/v1/status`, without the destination, for Home Assistant.

**Restore in two parts.** `tidholdctl restore <copy>` runs as root. It refuses a copy without a passing check unless
`--force` is given, before anything stops. It stops the service, runs `restore-files` as the service account, then
starts the service and checks `/health/ready` as an update does, even when the restore failed. `restore-files` checks the
copied database again, and refuses before changing anything when a storage location it names is not a full path, is a
system folder, a link or a folder that does not exist (a disk not mounted). It also refuses a location that holds the
data folder, or overlaps the keys folder or the destination: the entries missing from the copy are set aside, and the
database and keys it has just put back, or the copies themselves, would be among them. It then puts back the database, the keys and
the files of each location. Whatever it replaces moves to a `.tidhold-replaced-<time>` folder at the root of the same
place, on the same disk: files the copy does not have, files that differ, and the database with its `-wal` and `-shm`.
A file equal in size and date stays where it is, so a restore of a large library needs room only for what changed. The
settings are not restored: the copy holds them for a server set up again by hand.

**An alert that ends when backups are turned off.** `backup --disable` also writes in the status since when backups are no
longer scheduled (2026-12-28). The check is then healthy, whatever the backups before that said and however old the last
copy is. A copy made later, by hand or by another task, keeps that mark but still tells when it fails. `backup --enable`
removes the mark. Before the first backup there is no status, and nothing to mark. Root does not write the file: the service account does, as for a backup.

**A timer disabled until a destination is set.** The installation scripts install `tidhold-backup.service` and
`tidhold-backup.timer` without enabling them. `tidholdctl backup --enable` checks that the destination is set and
exists, writes the schedule and the destination as drop-ins, then enables the timer. The service runs as `tidhold`
under the restrictions of the server, without network (`PrivateNetwork`), namespaces or mount calls, with an idle I/O
class and a lower priority. `/etc/tidhold/tidholdctl.json` becomes readable by the `tidhold` group so the service can
read its destination.

## Alternatives Considered

### rsync with --link-dest, or restic or borg

- **Pros**: proven tools. restic and borg deduplicate and encrypt.
- **Cons**: one more package to install and to keep up to date in the container. restic and borg keep copies in their
  own format, which a family member cannot browse, and their memory grows with the index on a 512 MB server. Neither
  knows the storage locations of the database, the SQLite online backup or the check.
- **Why not**: the copy must follow the locations of the database and be readable without the tool. Hard links give
  rsync's result with the same structure. Off-site copies can still be made by such a tool from the destination, as the
  guide explains.

### Copying the database file with the server stopped

- **Pros**: no SQLite code in tidholdctl.
- **Cons**: the server stops every night, and an alert or a share link fails during the copy.
- **Why not**: the online backup reads a consistent state without stopping anything.

### Running the backup as root

- **Pros**: no second process, and every file readable whatever its owner.
- **Cons**: root would write into folders the service account controls, where a planted link can redirect a write, and
  copies would need a `chown`.
- **Why not**: everything a backup reads, the service account can read, since it wrote it.

### The FileForge.Sync framework

- **Pros**: an existing dated backup of folders in the shared frameworks.
- **Cons**: it keeps a catalog of every file and targets Windows folders, with no hard links, owners or modes.
- **Why not**: the memory and the layout of the copies would not fit this server.

Since 0.19.0, a restore notes itself in `/opt/tidhold/restore-unfinished` before it changes anything, and removes the note when it ends well or refused to begin. While the note is there, `tidhold-start` refuses to start the server, whatever asks for it, and updates and rollbacks are refused. Kept in the restore command alone, the rule was lost at the next restart of the machine.

## Consequences

### Positive

- A family server gets daily, checked, browsable copies on another disk with one setting and one command.
- A failed backup, a failed check or a backup too old reaches the administrator on the existing channels and in Home
  Assistant.
- A restore can be undone by hand from the `.tidhold-replaced-*` folders.

### Negative

- Hard links need the copies on one file system that supports them. On another (FAT, some network shares), each copy is
  full.
- A file changed in place with its size and modification time kept is not copied again. Writing a file updates its
  time, so only a tool that sets the time back causes this.
- The destination is writable by the service account. An attack that controls the server can erase the copies, so an
  off-site or read-only copy is still needed (hardening guide).
- `restore` has no undo command: the guide explains how to put the set-aside folders back.

### Risks

- A storage location moved to another folder after a copy is restored to the folder the copy's database names, which
  must then exist again.
- A very large file changed during its copy is copied as it was read. The check skips it, and the next backup copies it
  again.

## Note (T70)

- The copy of the database is written whole beside the one in use, then takes its place. A full disk leaves the previous database.
- Ctrl+C ends the restore and not the service: the server is started again whatever happened.
