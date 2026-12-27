# Harden a Tidhold server

[Documentation](../README.md) · [Version française](hardening.fr.md)

Tidhold already refuses what it does not expect, and the release limits what the service may do. This guide covers what
only the administrator can set around it: the container, the proxy, the network and the backups. Each section is
independent. The first three take a few minutes and close most of the surface.

## 1. Keep administration on the local network

Set the networks administration answers from in `/etc/tidhold/tidhold.json`, for example your home network:

```json
"Tidhold": {
  "Administration": { "AllowedNetworks": [ "192.168.1.0/24" ] }
}
```

From anywhere else, the administration API refuses every request (403). This only works once the proxy is
declared in `Tidhold:ReverseProxy:KnownProxies`, otherwise every request seems to come from the proxy. Administration also
requires an administrator signed in with two factors (an authenticator app or a passkey), whatever this setting: an
administrator account without a second factor cannot open it.

Without editing the file, an administrator can set the same list in **Administration > Allowed networks**. When the
file names networks, they win and the tab only shows them. The tab has a second list, the signed-in area: when it is not
empty, sign-in, the interface, the API and WebDAV answer only to those networks, while shared links and drop links stay
open to everyone. Each change asks for the password and second factor again, and a list that leaves out your own address
is refused. If you lose access after moving to a new address, run `sudo /opt/tidhold/bin/tidholdctl allowed-networks clear`
on the server. It empties both lists and restarts Tidhold.

An address that keeps failing to sign in is banned by Tidhold itself: 3 lockouts within 24 hours put it on the block
list for 30 days. fail2ban on the Tidhold host cannot do this, since behind the proxy it only sees the proxy's address.
fail2ban has to run on the proxy host to block at the network level (see [fail2ban.md](fail2ban.md)).

## 2. Block outbound connections

Tidhold works without reaching the Internet. The only exceptions are the alerts and notifications you turn on yourself:
public ntfy, e-mail, webhook, phone notifications. [Diagnostics and notifications](notifications.md) tells what to allow then. Blocking outbound traffic means that code run through a flaw cannot download
anything or send data away.

The service file already denies every address except the local networks (`IPAddressDeny=any`). In an LXC container this
relies on a kernel feature that Proxmox does not always give containers, so add the container firewall, which works in
every case. In the Proxmox web interface, on the Tidhold container:

1. **Firewall > Options**: set **Firewall** to **Yes** and **Output policy** to **DROP**. Keep **Input policy** at
   **ACCEPT** unless you already filter incoming traffic.
2. **Firewall > Add**, direction **out**, action **ACCEPT**, one rule each:
   - destination your local network (for example `192.168.1.0/24`), for Nginx Proxy Manager and DNS;
   - destination the Debian mirrors, protocol `tcp`, port `80,443`, only while you update the system or Tidhold, then
     turn the rule off.
3. In the container's **Network** settings, tick **Firewall** on its network interface, otherwise the rules do not apply.

Check from inside the container: `curl -m 5 https://deb.debian.org` must fail when the mirror rule is off, and
`curl http://127.0.0.1:5000/health/ready` must still answer.

`tidholdctl update` downloads releases from GitHub, as `get-tidhold.sh` does: turn on a rule for `tcp` port `443` to any address while you run it.

## 3. Proxy settings

In Nginx Proxy Manager, on the Tidhold proxy host (details in [nginx-proxy-manager.md](nginx-proxy-manager.md)):

- **SSL**: Force SSL and HTTP/2 on. HSTS **off** (Tidhold sends it itself, two headers would conflict).
- **Advanced**: the lines of the proxy guide, in particular `proxy_request_buffering off`.
- Forward over `http` to the container address on port `5000`. The container firewall must let only Nginx Proxy Manager
  reach that port (an **in** rule with source the proxy address, then input policy **DROP**).
- A DNS `CAA` record on the domain, such as `0 issue "letsencrypt.org"`, keeps other authorities from issuing a
  certificate for it.

## 4. What the service file already restricts

`/etc/systemd/system/tidhold.service` comes with each release. `get-tidhold.sh` installs the new one at each update. It
runs Tidhold under the `tidhold` account with no privilege and no way to gain one, a read-only system except the data
folder, no access to other users' home folders, a reduced set of system calls and no outbound network. To see the
score systemd gives it (lower is better, and the current service file scores about 2.3):

```bash
systemd-analyze security tidhold
```

Never edit that file: put your own lines in a file of `/etc/systemd/system/tidhold.service.d/`, which updates keep.

## 5. Sandboxes for thumbnails and Office previews

Images and Office documents are decoded by native code fed with files anyone with an account can upload. Tidhold decodes
them in separate processes, inside a bubblewrap sandbox when the container allows one: no network, and of the data only
the file being read. Check that it is available:

```bash
bwrap --ro-bind / / --unshare-all true && echo "sandbox available"
```

In an unprivileged Proxmox container, it needs the container option **Options > Features > nesting**. After turning it
on, restart the container and run `tidholdctl update` so it sets the sandbox up. See
[previews.md](previews.md).

A sandbox that starts in a shell may still fail inside the service, whose restrictions are tighter. `get-tidhold.sh`
therefore tests it under the restrictions of `tidhold.service`. In some unprivileged containers, bubblewrap needs two of
them relaxed: `PrivateDevices` (to mount `/proc`) and `RestrictSUIDSGID` (to open `/usr`). The script then writes the
fewest it needs to `/etc/systemd/system/tidhold.service.d/sandbox.conf` and says so. It runs the test again at each run,
and removes the file when it is no longer needed. The documents converted in the sandbox still have no device and no
network (ADR 0051).

If the script reports that the sandbox does not start inside the service even with both relaxed, thumbnails are made
without a sandbox and Office previews fail. Administration, Diagnostics then shows the last failed preview and the error
bubblewrap gave.

## 6. Backups that an attack cannot erase

An attacker or a faulty update that can write to the data can also delete it, and backups on the same machine with it.
Keep at least one copy that the Tidhold container cannot reach:

- **Proxmox Backup Server** on another machine or disk, with a daily backup job of the container. Give the Proxmox host
  a PBS user with the **DatastoreBackup** role only: it can add backups but not delete or change old ones. Set the
  pruning on the PBS side, not on the host.
- Turn on **verify jobs** on the datastore, so a damaged backup is noticed before you need it.
- Keep a copy offline from time to time (a USB disk unplugged afterwards, or a PBS sync to another site).
- Try a restore once, into a new container number, to know how long it takes.

Tidhold copies its database when a new release first starts (`backups` in the data folder), but those copies sit on the
same disk: they protect against a failed update, not against a lost disk or an attack. `tidholdctl backup` makes nightly
copies on another disk ([Backups](backups.md)). The `tidhold` account can still write there, so they do not replace a
copy the container cannot reach.

## 7. Encrypt the disk

Tidhold does not encrypt the files: the server has to read them for links, shares and previews, so a key it holds would
be on the same machine. It encrypts the second-factor secrets in the database, so a copy of the database alone does not
give them away. Against a stolen disk or a stolen backup, encrypt the storage under Proxmox:

- **ZFS**: create an encrypted dataset (`zfs create -o encryption=on -o keyformat=passphrase rpool/tidhold`), add it as
  storage, and put the container's data disk on it. After a reboot, unlock it with `zfs load-key rpool/tidhold`.
- **LVM or a plain disk**: set up LUKS on the disk (`cryptsetup luksFormat`), open it at boot, and build the volume group
  or file system on the opened device.
- Encrypt the backups too: Proxmox Backup Server encrypts on the client with a key you set in the storage settings of the
  host. Keep a copy of that key away from the server.

A disk unlocked at boot without a passphrase protects only against a disk taken out of the machine, not against the
machine taken whole.

## 8. Updates and alerts

- Update Tidhold when a release fixes a security problem: run `tidholdctl update`. A release that fails its checks
  after the switch is replaced by the previous one on its own.
- Update the container system: `apt update && apt full-upgrade`, then restart the container.
- Watch the repository's releases on GitHub (**Watch > Custom > Releases**) to hear about them.
- Report a flaw as described in the [security policy](../../SECURITY.md).

## 9. Passwords

Tidhold keeps no password, only an Argon2id hash of it. Someone who copies the database has to guess each password by
computing that hash again, and each guess fills 19 MB of memory for a few tens of milliseconds. A graphics card that
tries billions of simple hashes a second manages only a few thousand of these. A password hashed by an earlier version
is converted the next time its owner signs in. Raising `Tidhold:Passwords:HashMemoryMegabytes` or `HashIterations`
makes each guess dearer, and each sign-in slower.

Two hash computations run at once by default, so a burst of sign-ins takes about 40 MB. A sign-in that waits more than
five seconds for its turn is told that the server is busy. This counts neither against the account nor in fail2ban. On a
server with more memory, raise `MaximumConcurrentHashes`.

A slow hash does not save a password that attackers try first. Tidhold refuses as a new password the account's user name
or display name, and the 100,000 passwords found most often in leaks, whatever their case. The list ships with Tidhold,
so no password leaves the server to be checked. It is the file `100k-most-used-passwords-NCSC.txt` of SecLists (MIT
licence), drawn up by the UK National Cyber Security Centre from the Have I Been Pwned data. A password chosen before
this check stays accepted: ask the people concerned to change one you know to be weak.
