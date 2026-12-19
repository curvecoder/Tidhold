# Configuration reference

Every value an administrator may need to change is a setting. Tidhold reads them, in increasing priority, from:

1. `appsettings.json` next to the executable, which lists every setting with its default value;
2. `appsettings.<Environment>.json`, if present;
3. environment variables, with `__` in place of `:` (for example `Tidhold__Storage__DataDirectory=/var/lib/tidhold`);
4. command-line arguments (`--Tidhold:Storage:DataDirectory=/var/lib/tidhold`).

Tidhold checks the settings when it starts. A missing or invalid value stops the start with a message that names the setting.

Durations use the `[d.]hh:mm:ss` format: `00:01:00` is one minute, `365.00:00:00` is 365 days.

## Storage

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Storage:DataDirectory` | none, required | Folder where Tidhold keeps its data. Created at start if missing; the start stops if it cannot be written. |
| `Tidhold:Storage:MinimumFreeSpaceMegabytes` | `1024` | Below this free space on the disk of the data folder, `/health/ready` reports `Degraded`. `0` turns the warning off. |

## Reverse proxy

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:ReverseProxy:KnownProxies` | empty | IP addresses of the proxies allowed to send `X-Forwarded-For` and `X-Forwarded-Proto`, such as Nginx Proxy Manager. |
| `Tidhold:ReverseProxy:KnownNetworks` | empty | Same, as CIDR ranges (`172.18.0.0/16`). |

While both are empty, forwarded headers are ignored and every request is counted against the address of its TCP connection.

## Rate limiting

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:RateLimiting:PermitLimit` | `300` | Requests one client address may send per window. |
| `Tidhold:RateLimiting:Window` | `00:01:00` | Length of the window. A refused client gets `429` with `Retry-After` set to this length in seconds. |
| `Tidhold:RateLimiting:ExemptPaths` | `/health` | Path prefixes never limited. Setting this list replaces the default, so keep `/health` in it if a supervisor polls the health checks. |

## Security log

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Security:LogFile` | `logs/security.log` under the data folder | File read by fail2ban or CrowdSec. See [fail2ban](operations/fail2ban.md). |
| `Tidhold:Security:MaximumPathLength` | `256` | Longest request path kept in a line, so a client cannot fill the disk with long URLs. |

## Security headers

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:SecurityHeaders` | see `appsettings.json` | Headers added to every response, one entry per header name. A value replaces the default, an empty value removes the header, a new name adds a header. |

The default `Content-Security-Policy` allows nothing from another origin. Loosening it lets a script injected in a page reach other sites.

## HSTS

Sent on HTTPS responses outside the `Development` environment.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Hsts:MaxAge` | `365.00:00:00` | How long browsers refuse plain HTTP for the domain. |
| `Tidhold:Hsts:IncludeSubDomains` | `false` | Applies the rule to every subdomain. Enable it only if all of them serve HTTPS. |
| `Tidhold:Hsts:Preload` | `false` | Allows submitting the domain to the browsers' preload list, which is hard to undo. |
