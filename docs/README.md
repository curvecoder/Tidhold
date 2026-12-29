# Tidhold documentation

[Version française](README.fr.md)

Each page exists in English (`page.md`) and in French (`page.fr.md`), with the same content.

## Using Tidhold

- [User guide](user-guide.md): getting started, common tasks, and the list of screens.
- [Screens](user-guide.md#screens): one page per screen, with an annotated screenshot.
- [Public links page](screens/24-public-links-page.md): every share link and drop link of your account, extended or
  deleted from one place.
- [Protect a folder](guides/protected-folders.md): keeping photos or archives from being changed or deleted.
- [Back up a phone's photos](guides/photo-backup.md): installing Tidhold on a phone and backing up its photos over
  WebDAV.
- [Synchronise your folders with Tidhold Sync](guides/tidhold-sync.md): install the application on Windows or Linux, choose the
  folders and files to synchronise, and what happens when a file changes on both sides.
- [Sync a KeePass database](guides/keepass.md): one database on a computer and phones, with an app password limited to
  its folder, and what happens on a conflict.
- [Sync calendars and contacts](guides/calendars-and-contacts.md): CalDAV and CardDAV with DAVx5 on Android, iPhone,
  iPad and Mac, and Thunderbird, and sharing a calendar with other accounts.
- [Open and save Office documents](guides/office-documents.md): a network drive on Windows, macOS or Linux, and
  LibreOffice's own WebDAV connection.

## Running a server

- [Install, update and roll back](operations/installation.md): the installation script, release archives and
  `tidholdctl`.
- [Nginx Proxy Manager](operations/nginx-proxy-manager.md): putting Tidhold behind a reverse proxy.
- [Harden a Tidhold server](operations/hardening.md): the container, the proxy and the backups.
- [fail2ban](operations/fail2ban.md): banning addresses that keep failing to sign in.
- [If the server was compromised](operations/emergency.md): locking the server down and taking back an administrator
  account.
- [Backups](operations/backups.md): scheduled and checked copies on another disk, and how to restore one.
- [Diagnostics and notifications](operations/notifications.md): the diagnostics page and alerts by ntfy, e-mail or
  webhook.
- [API](api.md): API tokens, the routes of `/api/v1`, the status for Home Assistant, and service accounts.
- [Previews](operations/previews.md): thumbnails and Office previews in a sandbox.
- [Settings of Tidhold Sync](sync-configuration.md): each setting of the synchronisation application.
- [Configuration reference](configuration.md): every setting, its default and its effect.

## Performance and security: the measurements

- [Performance and hardware sizing](operations/capacity.md): how many people a server can serve, depending on its
  processor, memory, disk and network.
- [Results of the security tests](operations/security-results.md): what was tested, what was found and fixed, and what was
  not checked.
- [Run the security tests](operations/security-tests.md): run them again on your machine.

## How Tidhold is built

- [Architecture](architecture.md): components, request pipeline, storage, security model, background services, updates
  and tests.
- [Architecture decision records](adr/README.md): the reasons behind each choice.
- [Roadmap](ROADMAP.md): what is done and what comes next.
- [Add or correct a language](translating.md): translating the interface.
- [Security policy](../SECURITY.md): reporting a vulnerability.
