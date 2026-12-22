# ADR 0039: Allowed networks in the database, and automatic bans

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

The networks administration answers from were a setting of the file only (`Tidhold:Administration:AllowedNetworks`,
ADR 0037 keeps who reaches the server out of the settings screen). A family that wants the whole server reachable from
home and from a few known places only had no way to say so, and changing the administration networks meant editing a
file on the server.

The block list (T31) is managed by hand. The sign-in protection locks an address out for a while, then lets it try
again, forever. fail2ban could ban it, but Tidhold runs behind Nginx Proxy Manager: at the network level every packet
reaches the Tidhold host from the proxy's address, so a fail2ban there can only ban the proxy, which is nobody. fail2ban
has to run on the proxy host and read the Tidhold log there, which many families never set up.

## Decision

### Allowed networks

- **Two lists in the database**, table `AllowedNetworks`, shown in **Administration > Allowed networks** and changed with
  `PUT /api/admin/allowed-networks/{administration|signed-in-area}`, which replaces the whole list:
  - **Administration**: when not empty, `/api/admin` answers only to these networks, as the file setting did.
  - **Signed-in area**: when not empty, every request answers `403` outside these networks, except the link pages and
    drop links under `/s/`, the health checks under `/health/`, and the files a link page loads (`/public-link.css`,
    `/favicon.svg`, `/robots.txt`). People who receive a link have no account and may be anywhere. The server's own
    host also reaches `/` and `/api/account/security`, the two pages `tidholdctl` checks after an update, but only when
    the connection is loopback and the request carries no forwarded header (`X-Forwarded-For`, `X-Original-For`,
    `Forwarded`, `X-Real-IP`). A proxy on the same host that is not declared makes every visitor look local, and its
    headers give it away, so it gets no pass. Every other page from loopback is judged by the list like any address.
- **The file wins.** When `Tidhold:Administration:AllowedNetworks` is set, it applies and the administration list of the
  tab is shown read-only, and a change is refused with `409`. An administrator who chose the file keeps the guarantee
  that a stolen session cannot widen it.
- **Sensitive change.** Changing a list asks for the password and second factor again, as a sensitive setting does
  (ADR 0037, `SensitiveChangeCheck` shared with the settings endpoints). It writes `allowed-networks-changed` to the
  security log with the administrator, the list, the old and the new value, and an activity entry for every other
  administrator.
- **Lock-out guard.** A list that is not empty and does not contain the caller's address, as seen after the trusted
  proxies, is refused with `409`, naming that address. This holds for loopback too: since loopback passes only for the
  probe pages, an administrator working from the server's own host must keep its address in the list. Entries are IPv4 or IPv6 networks in CIDR form or single
  addresses, at most `Tidhold:AllowedNetworks:MaximumEntries` per list.
- **Recovery without the database in tidholdctl.** `tidholdctl allowed-networks clear [--administration |
  --signed-in-area | --all]` writes a request file in the data folder (`Tidhold:AllowedNetworks:ClearRequestFile`), then
  restarts the server. At its start, after the migration, the server empties the lists the file names, through the same
  code as the screen, writes `allowed-networks-changed` by `tidholdctl` to the security log, and deletes the file.
  tidholdctl checks the file is gone once the server is ready. tidholdctl runs as root in a folder the server's account
  owns, so it deletes any file or link at that place first and creates the request with `CreateNew`, which never follows
  a link.
- **Unreadable rows fail closed.** Rows are validated when stored, so a row that no longer parses was changed in the
  database by hand. The server logs an error naming it, and the list keeps only the networks it can read. A list left
  with none lets nobody in, rather than everyone as an empty list does. Refusing to start was ruled out: it would also
  shut the link pages, and `tidholdctl allowed-networks clear` already repairs the list.

### Automatic bans

- **Counted from the address lockouts.** When the sign-in protection locks an address (or an IPv6 /64) out, the request
  queues a notice (`Tidhold:AutoBan:QueueCapacity`, read at start). A single worker counts the lockouts of each address
  in memory within `Window` (`TrackedAddresses` at most), and at `LockoutsBeforeBan` writes an entry to the block list,
  marked automatic, with the lockouts and the window, ending after `Duration`. The ban is in the database and survives a
  restart. The count does not, which only delays a ban.
- **Never banned**: the loopback address, a declared proxy (`KnownProxies`, `KnownNetworks`), and an address inside one
  of the allowed networks lists, the administration networks of the file included. The address is the client address
  after the trusted proxies. Banning the proxy would refuse everyone, and the allowed networks are where the
  administrators are. A lockout from loopback that carries forwarded headers comes from a proxy that is not declared.
  It is not banned either: the ban would apply to the proxy's address, that is to every visitor and to the health
  checks, for the whole `Duration`, and an administrator could not even reach the screen that lifts it. The sign-in
  protection still locks that address out, and the Diagnostics tab shows the proxy is not declared.
- **Room kept for the administrators.** Automatic bans stop at `Tidhold:AutoBan:MaximumEntries`, which must stay below
  `Tidhold:BlockList:MaximumEntries`. A client holding many addresses, such as an IPv6 /48 with its 65,536 /64
  partitions, cannot fill the list, and administrators can always add entries. Reaching the limit writes one
  `automatic-ban-limit-reached` event, then nothing more until a ban is written again.
- **One write transaction.** The check that the network is not already blocked, the size limit of the block list, the
  insert and the activity entries for the administrators are committed together. A full list logs a warning and bans
  nobody.
- **Told, not hidden.** A ban writes `address-banned` to the security log, with the network, the lockouts and the end,
  and an activity entry for every administrator. The Blocked networks tab marks it automatic and lifts it like any entry.
- **Purged.** `BlockListPurgeWorker` deletes expired entries every `Tidhold:BlockList:PurgeInterval`, so automatic bans
  do not fill the list.
- **fail2ban.** The ready-made filter leaves out `address-banned`, `automatic-ban-limit-reached` and
  `allowed-networks-changed`. The lockouts behind a
  ban were already written as `sign-in-failed`, and counting the ban again would ban twice for the same failures.

## Alternatives Considered

### Let the settings screen edit Tidhold:Administration:AllowedNetworks
- **Pros**: no new table.
- **Cons**: ADR 0037 keeps who reaches the server in the file, so that a stolen session cannot open the server.
- **Why not**: a dedicated screen keeps the file's guarantee for those who want it, and adds the lock-out guard the
  settings screen does not have.

### tidholdctl opens the database
- **Pros**: no restart.
- **Cons**: tidholdctl would carry Entity Framework and the schema, write next to a running server, and bypass the
  server's checks and security log.
- **Why not**: a request file read at start is a few lines, and the restart is acceptable for a recovery.

### Rely on fail2ban
- **Pros**: nothing to write, bans at the network level.
- **Cons**: it only works on the proxy host, with the log shared to it. On the Tidhold host it sees the proxy's address.
- **Why not**: Tidhold bans by itself at the application level. fail2ban on the proxy host stays the better place to drop
  packets, and the documentation says so.

## Consequences

### Positive

- A family can close the signed-in area to the Internet and keep links working.
- An address that keeps guessing passwords is shut out for a month without any setup.

### Negative

- Changing the allowed networks needs the password again. Recovery needs a shell on the server and a restart.
- An automatic ban answers `403` at the application, after the packets reached Tidhold. A ban at the proxy is cheaper.

### Risks

- A family member behind the same address as an attacker (a carrier NAT) is banned too. Adding their network to the
  signed-in area list exempts it.
- If the proxy is not declared, every request seems to come from it. The proxy is never banned, so automatic bans then
  ban nobody, and the signed-in area list cannot tell clients apart. A proxy on the same host that is not declared makes
  every request look local, so the signed-in area list must not contain the loopback address in that case.
