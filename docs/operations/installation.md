# Install, update and roll back

[Documentation](../README.md) · [Version française](installation.fr.md)

This guide installs Tidhold on a Debian or Ubuntu server, for example a Proxmox LXC container, then shows how to update it and return to the previous release. The design is described in ADR 0004 and ADR 0012.

## What a release archive holds

`tidhold-<version>-<runtime>.tar.gz` (`linux-x64` or `linux-arm64`) contains:

- `server/`: the server, self-contained, with no .NET runtime to install;
- `ctl/tidholdctl`: the release control tool;
- `deploy/`: the installation script, the systemd unit, the launcher scripts, example settings, the fail2ban filter and the LibreOffice wrapper;
- `release.json`: the version, which the tool trusts rather than the file name;
- `LICENSE`: the GNU Affero General Public License v3.0.

`SHA256SUMS.txt` and its signature `SHA256SUMS.txt.sig` are published beside the archives. Keep both next to the archive you download: the tool refuses an archive whose checksum does not match, and a checksum file that the release key did not sign.

The archive also holds `deploy/release-signing.pub`, the public key of the release key. The first installation copies it to `/etc/tidhold/release-signing.pub` and later updates are checked against that copy, never against the key inside the new archive. The key of the first installation must therefore come from somewhere else than the archive: `get-tidhold.sh` carries it, and the manual installation below checks it by its fingerprint:

```text
26ae8788feb0765aed6a17096e3b84ea40e4642737bda65eb6b84eb04d3f6699
```

## Hardware

One processor and 512 MB of memory are enough for a family, for example a Proxmox LXC container. The disk and the memory
left to the file cache matter more than the processor: with a slow disk, give the container 1 GB if photos are browsed
by many people at once. With 256 MB, the system stops Tidhold under a heavy load. [Performance and hardware sizing](capacity.md) gives the measured figures and the commands to
measure your own disk and processor.

## Installation in one command

As root, on Debian or Ubuntu:

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

The script:

1. installs the packages Tidhold needs (`ca-certificates`, `curl`, `openssl`, `tar`, `coreutils`);
2. downloads the latest release for this processor, with `SHA256SUMS.txt` and `SHA256SUMS.txt.sig`;
3. checks the signature with the release key written in the script itself, then the archive against its checksum, before it runs anything from the archive;
4. runs `deploy/install.sh` (first installation) or `tidholdctl update` (Tidhold already installed);
5. installs bubblewrap and tests whether it can create a sandbox inside the service. When the service restrictions have to be relaxed for that, it writes `/etc/systemd/system/tidhold.service.d/sandbox.conf`. It then restarts the server ([sandboxes](hardening.md#5-sandboxes-for-thumbnails-and-office-previews));
6. asks whether to preview Office documents and, if so, installs LibreOffice (about 400 MB) and sets `Tidhold:Previews:LibreOfficePath` to the sandboxed wrapper ([previews](previews.md));
7. prints the address of the server and, on a first installation, the setup code of the first administrator.

Later updates need `tidholdctl update` only ([Update](#update)). When the release is already installed and running, it is not downloaded again. The script
checks the sandbox and the Office previews and repairs them, for example after nesting was turned on in the container.
Options and settings:

| Option | Environment variable | Default | Effect |
|--------|---------------------|---------|--------|
| `--version <x.y.z>` | `TIDHOLD_VERSION` | `latest` | Release to install. |
| `--with-office`, `--without-office` | `TIDHOLD_OFFICE` (`ask`, `yes`, `no`) | `ask` | Office document previews. Without a terminal to ask, `ask` means no, unless an earlier run already set up the previews. |
| | `TIDHOLD_REPOSITORY` | `curvecoder/Tidhold` | GitHub repository of the releases. |
| | `TIDHOLD_RELEASES_URL` | `https://github.com/<repository>/releases/download` | Where release files are downloaded from (`<url>/v<version>/<file>`). |
| | `TIDHOLD_API_URL` | `https://api.github.com` | GitHub API used to find the latest release. |
| | `TIDHOLD_APT_WAIT` | `300` | Seconds to wait while another program uses `apt`, such as the daily updates of the system. |

## Manual installation

As root:

```sh
mkdir /tmp/tidhold && cd /tmp/tidhold
# Copy tidhold-<version>-linux-x64.tar.gz, SHA256SUMS.txt and SHA256SUMS.txt.sig here, and release-signing.pub
# from the repository. Check its fingerprint against the one above:
sha256sum release-signing.pub
base64 -d SHA256SUMS.txt.sig > SHA256SUMS.txt.der
openssl dgst -sha256 -verify release-signing.pub -signature SHA256SUMS.txt.der SHA256SUMS.txt
sha256sum --check --ignore-missing SHA256SUMS.txt
tar -xzf tidhold-<version>-linux-x64.tar.gz
sh deploy/install.sh "$PWD/tidhold-<version>-linux-x64.tar.gz"
```

`openssl` must print `Verified OK`. `deploy/install.sh` comes from the archive, so it cannot prove the archive genuine itself: these checks do.

`deploy/install.sh`:

1. creates the `tidhold` system account;
2. creates `/opt/tidhold` (releases), `/var/lib/tidhold` (data, readable by `tidhold` only) and `/etc/tidhold` (settings);
3. copies the example settings to `/etc/tidhold/tidhold.json` and `/etc/tidhold/tidholdctl.json`, only if they do not exist yet;
4. installs the release public key to `/etc/tidhold/release-signing.pub`, only if it does not exist yet;
5. links `tidholdctl` into `/usr/local/bin`, so that the guides can use its bare name;
6. installs and enables the `tidhold` systemd service, and installs the backup units without enabling them ([Backups](backups.md));
7. runs `tidholdctl update`, which installs the release, starts the service and checks it.

Then edit `/etc/tidhold/tidhold.json` (see the [configuration reference](../configuration.md)):

- `Urls`: the server listens on `http://127.0.0.1:5000` by default, reachable from this machine only. If Nginx Proxy Manager runs on another machine or container, set the address of this container on the network they share (for example `http://192.168.1.20:5000`), and let only the proxy reach that port (Proxmox firewall or `nftables`): the proxy is what brings HTTPS and the security filters. `tidholdctl` reads this address from the same file for its checks. There is nothing to repeat in `tidholdctl.json`.
- `Tidhold:ReverseProxy:KnownProxies`: the address of Nginx Proxy Manager ([guide](nginx-proxy-manager.md)). Restart with `systemctl restart tidhold`. Opening `http://<address>:5000` in a browser shows a page that asks for the HTTPS address: that is expected, people sign in through the proxy only.

The administrator's settings in `/etc/tidhold` are never touched by an update.

## Update

As root:

```sh
tidholdctl update
```

The command downloads the latest release, checks its signature and installs it. The script that came with the installed release does the work, then goes on with the one of the new release once it is checked. When the latest release runs already, it checks the sandbox and the Office previews again. The environment variables of the table above apply.

On a version before 0.15.0, which does not know the command alone, download `get-tidhold.sh` again and run it, as for the installation.

Without access to GitHub, put the archive and the two files beside it in one folder, then run:

```sh
/opt/tidhold/bin/tidholdctl update /path/to/tidhold-<version>-linux-x64.tar.gz
```

The tool:

1. copies the archive, `SHA256SUMS.txt` and `SHA256SUMS.txt.sig` into a folder only root can open, then works on that copy only, so a file replaced in the download folder meanwhile is never installed. It refuses links, devices and archives larger than `Tidhold:Releases:MaximumArchiveSize`;
2. checks that `SHA256SUMS.txt.sig` is the signature of `SHA256SUMS.txt` by the key in `/etc/tidhold/release-signing.pub`, then checks the archive against `SHA256SUMS.txt`;
3. refuses any entry other than a plain file or folder, and any entry with setuid or setgid or that someone other than its owner could write. It extracts the archive into `/opt/tidhold/releases/<version>/`, refusing the running version, the previous one (use `rollback`), and a version older than the running one unless `--allow-downgrade` is given. A version left by an update whose checks failed is replaced, so the same update can be run again once the cause is fixed;
4. writes the new version into `current-release` and the old one into `previous-release`;
5. restarts the service. The server backs up the database before migrating it;
6. waits for `/health/ready`, then checks that the interface answers, that the API refuses an anonymous call and that an unknown public link gives 404.

If a step after the switch fails, the tool switches back to the old release, restarts it and exits with code 1. The output says which check failed. When the failing release is the first one installed, there is nothing to return to: the tool removes it, so the installation can be run again once the cause is fixed.

### First start after 0.10 or earlier

Versions up to 0.10 stored a name with an accent the way the device sent it, and macOS sends é as two characters. At its
first start the new version renames these files and folders to the single form every other device uses, and updates the
shares, links, versions and trash entries that name them. It does this once, then leaves a `.names-composed` file in the
data folder. When both forms of a name exist side by side, the server keeps both files, leaves the one sent from the Mac
as it is and writes a warning with its path in the journal (`journalctl -u tidhold`). Rename one of them to reach it.

## Roll back

```sh
/opt/tidhold/bin/tidholdctl rollback
```

Switches to the previous release and checks it. The database is kept: migrations only add to the schema in one release and remove in the next (ADR 0004), so the previous release works on it.

If the previous release does not work with the migrated database:

```sh
/opt/tidhold/bin/tidholdctl rollback --restore-database
```

This stops the service, sets the current database aside (`tidhold.db.replaced-<date>`), puts back the backup the server wrote when the current release first started, then starts the previous release. Changes made since that backup are lost. The set-aside copy keeps them. The tool refuses if no backup was written since the switch.

## Other commands

| Command | Effect |
|---------|--------|
| `tidholdctl status` | Shows the current, previous and installed releases, and whether the server answers `/health/ready`. |
| `tidholdctl prune` | Deletes old releases beyond `Tidhold:Releases:ReleasesToKeep`, never the current or previous one. |
| `tidholdctl allowed-networks clear [--administration \| --signed-in-area \| --all]` | Empties the allowed networks lists of **Administration > Allowed networks**, both by default, then restarts the server. For an administrator locked out after moving to a new address. The lists in the settings file are not touched. |
| `tidholdctl lockdown` | Restarts the server in lockdown: everybody is signed out, app passwords are revoked, public links are suspended and only administrators can sign in. See [If the server was compromised](emergency.md). |
| `tidholdctl lockdown --lift` | Restarts the server and ends the lockdown. |
| `tidholdctl backup [--list \| --enable \| --disable]` | Copies the server to `Tidhold:Backups:Destination` and checks the copy, lists the copies, or turns the nightly timer on or off. See [Backups](backups.md). |
| `tidholdctl restore <copy> [--force]` | Stops the server, puts a copy back while keeping what it replaces aside, then starts the server and checks it. See [Backups](backups.md). |
| `tidholdctl recover-admin <user-name> [--make-administrator]` | Restarts the server, removes the account's password, second factors, passkeys, app passwords and API tokens, then prints a link that sets a new password once. Without `--make-administrator`, the account must already be an administrator. |
| `tidholdctl import-nextcloud <address> <nextcloud-user> [--into <user-name>] [--allow-http]` | Copies the calendars, address books and files of a Nextcloud account into a Tidhold account. See [Move from Nextcloud](../guides/nextcloud-migration.md). |

Exit codes: `0` success, `1` the operation failed, `2` wrong command line or invalid settings.

## Where things are

| Path | Content |
|------|---------|
| `/opt/tidhold/releases/<version>/` | One folder per installed release. |
| `/opt/tidhold/current-release`, `previous-release` | Version of the active and previous release. |
| `/opt/tidhold/bin/` | `tidhold-start` (run by the service) and `tidholdctl`. |
| `/etc/tidhold/` | Administrator's settings. |
| `/var/lib/tidhold/` | Database, backups, files and preview cache. |
| `journalctl -u tidhold` | Server log. |

## Storage on another disk

The service may only write to `/var/lib/tidhold`. To add a storage location on another disk, mount it in the container (Proxmox `mpN`), give it to the `tidhold` account, then allow it:

```sh
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nReadWritePaths=/mnt/disk2/tidhold\n' > /etc/systemd/system/tidhold.service.d/storage.conf
systemctl daemon-reload
systemctl restart tidhold
systemctl show tidhold -p ReadWritePaths
```

The last line must list the new folder beside `/var/lib/tidhold`. A file in `tidhold.service.d` survives the updates of the service file. Avoid `systemctl edit` here: it keeps nothing when the lines are left inside the commented part of its editor.

## Trash

A deleted file or folder goes to the trash of its owner, in a `trash` folder at the root of its storage location, beside `homes`. It stays there `Tidhold:Trash:RetentionDays` days (30 by default), then the server deletes it for good. Until then it still takes disk space and is part of your backups. A storage location cannot be removed while its trash holds entries: users restore or delete them, or they expire.

## Deleted accounts and quotas

Deleting an account in the administration sets its files aside instead of deleting them: its home and its trash move to a `deleted/<record>` folder at the root of their storage location, beside `homes`. The account, its shares and its public links are gone. The user name is free again. The **Deleted accounts** list of the administration shows what is kept and how much space it takes. **Remove files** deletes it for good. Until then you can copy the files from `deleted/<record>/home` on the disk, for example to hand them over. A storage location cannot be removed while it holds files of a deleted account. Deleting an account, and removing its files, wait until every storage location that may hold them can be reached.

A storage limit per account keeps one person from filling the disk for everyone: set a default with `Tidhold:Quotas:DefaultBytes`, and a different limit or no limit for an account in the administration. Files in the trash count until they are deleted for good. So do the large files Tidhold Sync has not finished sending, until they arrive or expire.

