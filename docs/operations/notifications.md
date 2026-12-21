# Diagnostics and notifications

## Diagnostics

**Administration > Diagnostics** shows what the server sees:

- the version, start time, memory used, runtime and data folder;
- each health check: `database`, `data-directory`, `free-space` and `storage-locations` (an unreachable or nearly full
  storage location shows as Degraded);
- how requests reach the server: `the proxy is trusted` means the client address is the real one. `a proxy sends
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

`Security` is `StartTls` by default (port 587). Use `SslOnConnect` for port 465. `None` is refused when a password is set.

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

## Users' activity digests

Each user has an **Activity** screen listing the folders shared with them, the files someone else added to their shared
folders, the files received through their drop links and their links about to expire. In **Your account >
Notifications**, a user can also give an e-mail address, an ntfy topic, or both, to receive a digest of the new entries.
Every `Activity:DeliveryInterval` (five minutes by default) the server sends each of these users one digest per channel,
in the language of their account. A digest that no channel took is tried again at the next round. Entries of users who
chose no channel are never sent later.

- **E-mail** uses the mail server set above in `Notifications:Email`. The field shows only once `Host` is set. When a
  user saves an address, the server mails a six-digit code to it and sends nothing else there until the user types the
  code in the same screen. The address a user had confirmed before keeps receiving digests meanwhile. An account can have
  at most `Activity:ConfirmationEmailsPerDay` codes sent in a day, so that nobody can use the server to fill a stranger's
  mailbox.
- **ntfy** posts to `Tidhold:Activity:NtfyServer` followed by the user's topic. Users never give an address, only a topic
  name made of letters, digits, `-` and `_`, so the server cannot be made to send requests elsewhere. The field shows only
  once the setting is filled in:

  ```json
  "Tidhold": {
    "Activity": { "NtfyServer": "https://ntfy.sh" }
  }
  ```

  **Anyone who knows a topic on a public ntfy server can read the notifications posted to it**, and a digest names
  folders and people. Tidhold therefore refuses topics shorter than `Activity:NtfyTopicMinimumLength` characters (20 by
  default), and its **Generate** button fills in a random topic of letters and digits. For more privacy, run your own
  ntfy server with access control. Allow the server's address in the service as explained above.

Each channel sends an account at most `Activity:DigestsPerDay` digests a day. When a channel fails
`Activity:MaximumDeliveryAttempts` times in a row, the entries it could not deliver are given up and the journal says so
once.

`NtfyServer` cannot be changed in **Administration > Settings**. The other settings are in
[the configuration reference](../configuration.md#activity).
