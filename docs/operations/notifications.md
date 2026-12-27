# Diagnostics and notifications

[Documentation](../README.md) · [Version française](notifications.fr.md)

## Diagnostics

**Administration > Diagnostics** shows what the server sees:

- the version, start time, memory used, runtime and data folder;
- each health check: `database`, `data-directory`, `free-space`, `storage-locations` (an unreachable or nearly full
  storage location shows as Degraded) and `backup` (the last backup failed or is too old, see [Backups](backups.md));
- the last backup: its date, size and destination, or why it failed;
- how requests reach the server: `the proxy is trusted` means the client address is the real one. `a proxy sends
  X-Forwarded-For but is not trusted` means `Tidhold:ReverseProxy:KnownProxies` is missing the proxy's address;
- whether thumbnails run in the sandbox and Office previews are on;
- the errors logged recently and the last failed update.

**Download report** saves the same facts as a text file. It holds no password, token or file name of a user: you can
attach it to a question.

## Alerts

Tidhold sends an alert when:

- a health check is not `Healthy`;
- more than `ErrorThreshold` errors are logged within `ErrorWindow`;
- `tidholdctl` rolled an update back.

While the problem lasts, the same alert is sent again at most once per `RepeatInterval`. Every setting is in [the configuration reference](../configuration.md#notifications).

### ntfy

1. Pick a topic name that is hard to guess, for example `tidhold-3f9a1c`, and subscribe to it in the ntfy app.
2. In `/etc/tidhold/tidhold.json`:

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

### Webhook

The webhook posts each alert as JSON to an address you choose: Home Assistant, n8n, Node-RED or a script of your own
(ADR 0042). To read the state of the server on a schedule instead, see [Server status for Home Assistant](../api.md#server-status-for-home-assistant).

```json
"Tidhold": {
  "Notifications": {
    "Webhook": {
      "Url": "http://192.168.1.20:8123/api/webhook/tidhold-5b8e0c41d9a27f63",
      "SigningSecret": "a long random text",
      "ServerName": "nas-living-room"
    }
  }
}
```

Each alert is one `POST` with a body such as this one:

```json
{
  "kind": "health",
  "key": "health:free-space",
  "severity": "warning",
  "title": "Tidhold: free-space is Degraded",
  "message": "120 MB left on the data disk.",
  "time": "2026-12-22T10:30:00Z",
  "server": "nas-living-room"
}
```

- `kind` is `health`, `errors`, `update-failed` or `test`. `key` adds what tells two problems of the same kind apart,
  such as the name of the check.
- `severity` is `critical` for a failed health check or an update that was rolled back, `warning` for a degraded check
  or repeated errors, and `info` for the test notification.
- `title` and `message` are written in the language of `Notifications:Language`.
- `time` is the time of the send, in UTC. `server` is `ServerName`, or the machine name when it is empty, so that one
  receiver can tell several servers apart.

When `SigningSecret` is set, each request carries an `X-Tidhold-Signature: sha256=<hex>` header: the HMAC-SHA256 of the
body, keyed with the secret, in lowercase hexadecimal. The receiver computes it over the bytes it received, before it
reads the JSON, and compares the two in constant time. In Python:

```python
import hashlib
import hmac


def is_from_tidhold(body: bytes, header: str, secret: str) -> bool:
    expected = "sha256=" + hmac.new(secret.encode(), body, hashlib.sha256).hexdigest()
    return hmac.compare_digest(expected, header)
```

A receiver that gives no answer within `AttemptTimeout`, or answers 408, 429 or a 5xx code, is tried again after
`RetryDelay`, up to `Attempts` tries. Any other answer fails at once, a redirect included: Tidhold never follows one, so
an alert cannot end up at an address the settings file does not name. `SendTimeout` still bounds all the tries of one
alert together, and the default values fit three tries within it. An error names the receiver's host only, since a webhook address often holds a secret.

The `Webhook` section is read from the settings file only. **Administration > Settings** shows it without letting you
change it, and shows `SigningSecret` only as set or not set.

#### Home Assistant

1. Pick a webhook id nobody can guess, for example the output of `openssl rand -hex 16`, and set `Url` to
   `http://<home-assistant>:8123/api/webhook/<id>`.
2. Add this automation, in `automations.yaml` or in the YAML mode of the automation editor. Every alert becomes a
   notification in Home Assistant, and critical ones also reach your phone:

   ```yaml
   alias: Tidhold alert
   trigger:
     - platform: webhook
       webhook_id: tidhold-5b8e0c41d9a27f63
       allowed_methods:
         - POST
       local_only: true
   action:
     - action: persistent_notification.create
       data:
         title: "{{ trigger.json.title }}"
         message: "{{ trigger.json.message }}"
         notification_id: "{{ trigger.json.server }}-{{ trigger.json.key }}"
     - if: "{{ trigger.json.severity == 'critical' }}"
       then:
         - action: notify.mobile_app_your_phone
           data:
             title: "{{ trigger.json.title }}"
             message: "{{ trigger.json.message }}"
   ```

3. Click **Send a test notification** in **Administration > Diagnostics**.

Home Assistant cannot check the signature itself. Keep `local_only: true`, which refuses calls from outside your local
network, and keep the webhook id unguessable: anyone who knows it can post alerts.

### Let the service reach the channel

The service only reaches local networks. To reach a public ntfy server, mail server or webhook receiver, allow its
address:

```bash
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nIPAddressAllow=203.0.113.10\n' > /etc/systemd/system/tidhold.service.d/notifications.conf
systemctl daemon-reload
```

`IPAddressAllow` takes addresses, not names: use the address of the server (`getent hosts ntfy.sh`) and update it if it
changes. A ntfy server, mail relay or webhook receiver such as Home Assistant on your local network needs nothing.

Restart with `systemctl restart tidhold`, then click **Send a test notification** in **Administration > Diagnostics**.
Each channel answers `sent` or the reason it failed.

## Notifications on devices

People can receive a notification on their phone or computer for a chat message, a folder shared with them, files added
to a shared folder and files received through a drop link (ADR 0055). It works in Chrome, Edge, Firefox and Safari, and
on an iPhone or an iPad from iOS 16.4 once Tidhold is added to the home screen. Each person turns it on per device in
**Your account > Notifications on this device**.

The browser gives the server an address at its push service (Google, Mozilla, Apple or Microsoft) and two keys. The
server encrypts each notification with these keys (RFC 8291) and signs it with its own key (RFC 8292), so the push
service carries it without reading it. The server makes its key at the first use and keeps it in the database,
protected like the other secrets. A chat message reaches only the members who have no Tidhold page open, and its text is
cut to `Push:MessagePreviewLength` characters. Set it to `0` to show only who wrote.

To turn it on, give the server a contact the push services may use, then let it reach them:

```json
"Tidhold": {
  "Push": { "Subject": "mailto:admin@example.org" }
}
```

The push services sit on the Internet, at addresses that change, so the service needs a wider network rule than the one
above. Either allow every address:

```bash
install -d -m 755 /etc/systemd/system/tidhold.service.d
printf '[Service]\nIPAddressAllow=any\n' > /etc/systemd/system/tidhold.service.d/push.conf
systemctl daemon-reload
```

or keep the service on the local network and send the notifications through an HTTP proxy that may reach the Internet,
with `"Push": { "Proxy": "http://192.168.1.2:3128" }`. The server still posts only to the hosts of
`Push:AllowedServiceHosts`, whatever address a browser gives.

Restart with `systemctl restart tidhold`, turn notifications on in your account and select **Send a test**. A device the
push service no longer knows, or that failed `Push:MaximumFailures` times in a row, is forgotten. Signing out turns
notifications off on that browser, and signing out everywhere or changing the password forgets every device of the
account, so a lost phone stops showing its messages.

## Users' activity digests

Each user has an **Activity** screen that lists:

- the files and folders shared with them;
- the files someone else added or changed in what they share;
- the files received through their drop links;
- their links about to expire.

In **Your account > Notifications**, a user can also give an e-mail address, an ntfy topic, or both, to receive a digest of the new entries.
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
