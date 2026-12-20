# Install, update and roll back

This guide installs Tidhold on a Debian or Ubuntu server, for example a Proxmox LXC container, then shows how to update it and return to the previous release. The design is described in ADR 0004 and ADR 0012.

## What a release archive holds

`tidhold-<version>-<runtime>.tar.gz` (`linux-x64` or `linux-arm64`) contains:

- `server/`: the server, self-contained, with no .NET runtime to install;
- `ctl/tidholdctl`: the release control tool;
- `deploy/`: the installation script, the systemd unit, the launcher scripts, example settings, the fail2ban filter and the LibreOffice wrapper;
- `release.json`: the version, which the tool trusts rather than the file name.

`SHA256SUMS.txt` and its signature `SHA256SUMS.txt.sig` are published beside the archives. Keep both next to the archive you download: the tool refuses an archive whose checksum does not match, and a checksum file that the release key did not sign.

The archive also holds `deploy/release-signing.pub`, the public key of the release key. The first installation copies it to `/etc/tidhold/release-signing.pub` and later updates are checked against that copy, never against the key inside the new archive. Before the first installation, make sure the archive comes from your own copy of the repository: compare `sha256sum deploy/release-signing.pub` with the fingerprint given in the release notes.

## First installation

As root:

```sh
mkdir /tmp/tidhold && cd /tmp/tidhold
# Copy tidhold-<version>-linux-x64.tar.gz, SHA256SUMS.txt and SHA256SUMS.txt.sig here, then check the download:
sha256sum --check --ignore-missing SHA256SUMS.txt
tar -xzf tidhold-<version>-linux-x64.tar.gz
sh deploy/install.sh "$PWD/tidhold-<version>-linux-x64.tar.gz"
```

`deploy/install.sh`:

1. creates the `tidhold` system account;
2. creates `/opt/tidhold` (releases), `/var/lib/tidhold` (data, readable by `tidhold` only) and `/etc/tidhold` (settings);
3. copies the example settings to `/etc/tidhold/tidhold.json` and `/etc/tidhold/tidholdctl.json`, only if they do not exist yet;
4. installs the release public key to `/etc/tidhold/release-signing.pub`, only if it does not exist yet;
5. installs and enables the `tidhold` systemd service;
6. runs `tidholdctl update`, which installs the release, starts the service and checks it.

Then edit `/etc/tidhold/tidhold.json` (see the [configuration reference](../configuration.md)):

- `Urls`: the server listens on `http://127.0.0.1:5000` by default, reachable from this machine only. If Nginx Proxy Manager runs on another machine or container, set the address of this container on the network they share (for example `http://192.168.1.20:5000`), and let only the proxy reach that port (Proxmox firewall or `nftables`): the proxy is what brings HTTPS and the security filters. Also set the same address in `Tidhold:Releases:ServerAddress` of `/etc/tidhold/tidholdctl.json`.
- `Tidhold:ReverseProxy:KnownProxies`: the address of Nginx Proxy Manager ([guide](nginx-proxy-manager.md)). Restart with `systemctl restart tidhold`.

The administrator's settings in `/etc/tidhold` are never touched by an update.

## Update

```sh
sha256sum --check --ignore-missing SHA256SUMS.txt
/opt/tidhold/bin/tidholdctl update /path/to/tidhold-<version>-linux-x64.tar.gz
```

The tool:

1. checks that `SHA256SUMS.txt.sig` is the signature of `SHA256SUMS.txt` by the key in `/etc/tidhold/release-signing.pub`, then checks the archive against `SHA256SUMS.txt`;
2. extracts it into `/opt/tidhold/releases/<version>/`, refusing a version already installed;
3. writes the new version into `current-release` and the old one into `previous-release`;
4. restarts the service; the server backs up the database before migrating it;
5. waits for `/health/ready`, then checks that the interface answers, that the API refuses an anonymous call and that an unknown public link gives 404.

If a step after the switch fails, the tool switches back to the old release, restarts it and exits with code 1. The output says which check failed.

## Roll back

```sh
/opt/tidhold/bin/tidholdctl rollback
```

Switches to the previous release and checks it. The database is kept: migrations only add to the schema in one release and remove in the next (ADR 0004), so the previous release works on it.

If the previous release does not work with the migrated database:

```sh
/opt/tidhold/bin/tidholdctl rollback --restore-database
```

This stops the service, sets the current database aside (`tidhold.db.replaced-<date>`), puts back the backup the server wrote when the current release first started, then starts the previous release. Changes made since that backup are lost; the set-aside copy keeps them. The tool refuses if no backup was written since the switch.

## Other commands

| Command | Effect |
|---------|--------|
| `tidholdctl status` | Shows the current, previous and installed releases, and whether the server answers `/health/ready`. |
| `tidholdctl prune` | Deletes old releases beyond `Tidhold:Releases:ReleasesToKeep`, never the current or previous one. |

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
systemctl edit tidhold
# [Service]
# ReadWritePaths=/mnt/disk2/tidhold
systemctl restart tidhold
```
