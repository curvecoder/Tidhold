# Banning abusive clients with fail2ban

[Documentation](../README.md) · [Version française](fail2ban.fr.md)

Tidhold writes a security log with one line per suspicious event. fail2ban reads it and bans the addresses that repeat them.

## The security log

- Location: `logs/security.log` under the data directory, or the file set in `Tidhold:Security:LogFile`.
- Format, one event per line, UTC time:

  ```
  2026-12-19T08:30:05.123Z event=rate-limit-exceeded client=203.0.113.7 path="/files"
  ```

- Events written today:

  | Event | Written when |
  |-------|--------------|
  | `rate-limit-exceeded` | A client address sends more requests than `Tidhold:RateLimiting:PermitLimit` per `Tidhold:RateLimiting:Window` (default 300 per minute). |
  | `sign-in-failed` | Wrong user name or password, locked account, or wrong current password when changing it or when confirming a sensitive setting. |
  | `sign-in-blocked` | A sign-in arrives from an address locked after `Tidhold:SignInProtection:AddressMaxFailures` failures. |
  | `setup-code-rejected` | Wrong code while creating the first administrator. |
  | `second-factor-failed` | Wrong authenticator or recovery code after a correct password, at sign-in or when confirming a sensitive setting. |
  | `passkey-failed` | Passkey sign-in with an unknown, removed or invalid passkey. |
  | `link-token-rejected` | Invitation or password reset link with an unknown, used or expired token. |
  | `public-link-password-failed` | Wrong password on a public link. |
  | `app-password-failed` | Wrong user name or app password on WebDAV (`/dav/`). |
  | `api-token-rejected` | Unknown, expired or revoked API token, or a token sent from outside its networks (`/api/v1/`). |
  | `address-blocked` | Request from a network on the block list, added by an administrator or by an automatic ban. |

  The log also records `public-link-not-found` (a public link with an unknown, expired or revoked token). The ready-made
  filter leaves it out on purpose: a token cannot be guessed, and any web page or mail can make a visitor's browser request
  a dead link, so banning on it would let anyone get a visitor, or the owner, banned.

  It also records `setting-changed` when an administrator changes a setting from the screen, with the administrator, the
  setting and the old and new value. The filter leaves it out: it tells the other administrators what changed and is
  no sign of an attack. For the same reason it leaves out `allowed-networks-changed`, written when an administrator, or
  `tidholdctl allowed-networks clear`, changes an allowed networks list.

  It also records `address-banned` when Tidhold bans an address by itself (see below). The filter leaves it out: the
  lockouts behind the ban were already written as `sign-in-failed`, and counting the ban too would count the same
  failures twice. The same goes for `automatic-ban-limit-reached`, written once when the automatic bans reach
  `Tidhold:AutoBan:MaximumEntries`.

  `lockdown-started`, `lockdown-lifted`, `admin-recovery-requested` and `admin-recovery-used` record what an operator
  did with `tidholdctl lockdown` and `tidholdctl recover-admin` (see [If the server was compromised](emergency.md)). The
  filter leaves them out as well.

  Denied access events will be added with the features that raise them.
- The path is percent-encoded: a client cannot add a line or a fake `client=` field through the URL.
- `rate-limit-exceeded`, `sign-in-blocked` and `address-blocked` are written once per client and per minute (`Tidhold:Security:EventInterval`), so a flood cannot fill the disk: the default jail bans such a client after 5 minutes of abuse within 10 minutes. The other events are written each time, so 5 wrong passwords ban the address at once.
- Rotate the file with logrotate, using `copytruncate` or not: Tidhold opens it for each line.

  ```
  /var/lib/tidhold/logs/security.log {
      weekly
      rotate 8
      compress
      missingok
      notifempty
  }
  ```

- IPv6: the rate limit counts a whole /64 as one client, but fail2ban bans the address written in the line. A client rotating addresses inside its /64 stays limited by Tidhold, not banned by fail2ban.

## The client address must be the real one

Behind Nginx Proxy Manager, Tidhold sees every request coming from the proxy. Declare the proxy, so that Tidhold uses the address in `X-Forwarded-For`:

```json
"Tidhold": {
  "ReverseProxy": {
    "KnownProxies": [ "192.168.1.10" ],
    "KnownNetworks": [ ]
  }
}
```

`KnownNetworks` takes CIDR ranges, such as the Docker network of the proxy (`172.18.0.0/16`). Headers sent from any other address are ignored. Tidhold refuses to start if a value is not an address or a CIDR range.

In Nginx Proxy Manager, enable "Websockets Support" on the host. NPM already sends `X-Forwarded-For` and `X-Forwarded-Proto`.

## Where fail2ban must run

A ban must block the client where its packets arrive from the Internet. Behind the proxy, all packets reach Tidhold from the proxy address, so a fail2ban inside the Tidhold container would block nothing.

That is why Tidhold also bans by itself. An address locked out by the sign-in protection 3 times within 24 hours goes on
the block list for 30 days, and every request from it then gets 403 before any other processing. The ban shows in
**Administration > Blocked networks**, marked automatic. The loopback, the declared proxies and the allowed networks are
never banned. The settings are under `Tidhold:AutoBan` in the [configuration reference](../configuration.md#automatic-bans).
fail2ban on the proxy host remains the better place to stop an attacker, since it drops the packets before they reach
Tidhold.

Run fail2ban on the machine that runs Nginx Proxy Manager, and make the Tidhold security log readable there:

- both in containers on the same Proxmox host: mount the Tidhold data folder (read-only is enough) into the proxy container or host;
- on different machines: a read-only network share of the `logs` folder, or forward the file with rsyslog.

## Installation

1. Copy `deploy/fail2ban/filter.d/tidhold.conf` to `/etc/fail2ban/filter.d/`.
2. Copy `deploy/fail2ban/jail.d/tidhold.local` to `/etc/fail2ban/jail.d/` and set `logpath`.
3. Add the address of Nginx Proxy Manager and your local network to `ignoreip` in the jail, so a configuration mistake never bans them.
4. If Nginx Proxy Manager runs in Docker, uncomment the `action` line: Docker bypasses the INPUT chain, and only `DOCKER-USER` stops traffic to a container.
5. Check the filter against the real log, then reload:

   ```sh
   fail2ban-regex /var/lib/tidhold/logs/security.log /etc/fail2ban/filter.d/tidhold.conf
   fail2ban-client reload
   fail2ban-client status tidhold
   ```

Default jail: 5 events in 10 minutes ban the address for 1 hour.

The filter is tested by Tidhold's test suite against the lines the server writes. fail2ban itself does not run in that suite, so step 5 is the first run against real fail2ban.

## CrowdSec instead of fail2ban

CrowdSec can read the same file with a custom parser, and its Nginx bouncer blocks at the proxy. The line format above is stable: fields are added only at the end of the line.
