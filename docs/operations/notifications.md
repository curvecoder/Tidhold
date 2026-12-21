# Diagnostics and notifications

## Diagnostics

**Administration > Diagnostics** shows what the server sees:

- the version, start time, memory used, runtime and data folder;
- each health check: `database`, `data-directory`, `free-space` and `storage-locations` (an unreachable or nearly full
  storage location shows as Degraded);
- how requests reach the server: `the proxy is trusted` means the client address is the real one; `a proxy sends
  X-Forwarded-For but is not trusted` means `Tidhold:ReverseProxy:KnownProxies` is missing the proxy's address;
- whether thumbnails run in the sandbox and Office previews are on;
- the errors logged recently and the last failed update.

**Download report** saves the same facts as a text file. It holds no password, token or file name of a user: you can
attach it to a question.

## Alerts

Tidhold sends an alert when a health check is not Healthy, when more than `ErrorThreshold` errors are logged within
`ErrorWindow`, and when `tidholdctl` rolled an update back. The same alert is sent again at most every `RepeatInterval`
while its problem lasts. Every setting is in [the configuration reference](../configuration.md#notifications).

### ntfy

1. Pick a topic name that is hard to guess, for example `tidhold-3f9a1c`, and subscribe to it in the ntfy app.
2. In `/etc/tidhold/appsettings.Production.json`:

   ```json
   "Tidhold": {
     "Notifications": {
       "Ntfy": { "Url": "https://ntfy.sh/tidhold-3f9a1c" }
     }
   }
   ```

   On a protected topic, add `"AccessToken": "tk_..."`.

### E-mail

```json
"Tidhold": {
  "Notifications": {
    "Email": {
      "Host": "smtp.example.org",
      "Port": 587,
      "UserName": "alerts@example.org",
      "Password": "...",
      "From": "alerts@example.org",
      "To": ["you@example.org"]
    }
  }
}
```

`Security` is `StartTls` by default (port 587); use `SslOnConnect` for port 465. `None` is refused when a password is set.

### Let the service reach the channel

The service only reaches local networks. To reach a public ntfy or mail server, allow its address:

```bash
systemctl edit tidhold
```

```ini
[Service]
IPAddressAllow=203.0.113.10
```

`IPAddressAllow` takes addresses, not names: use the address of the server (`getent hosts ntfy.sh`) and update it if it
changes. A ntfy or mail relay on your local network needs nothing.

Restart with `systemctl restart tidhold`, then click **Send a test notification** in **Administration > Diagnostics**.
Each channel answers `sent` or the reason it failed.
