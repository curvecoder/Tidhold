# API

[Version française](api.fr.md)

Tidhold has an API for your own scripts and for programs such as Home Assistant. A script signs in with a personal API
token and calls the routes under `/api/v1/`. Home Assistant can read the health of the server, and write in a
conversation through a service account. The choices behind it are in ADR 0041.

## Create a token

1. Open your account page, with your name at the top right, and go to **API tokens**.
2. Give the token a name that says where it is used, such as "Backup script".
3. Tick only the rights the script needs (see the table below).
4. Choose how many days it lasts. Every token has an end, at most 365 days by default.
5. If the script always runs from the same place, list its networks, one per line in CIDR form, such as
   `192.168.1.0/24`. The token is then refused from anywhere else.
6. Type your password, and your second factor if the account has one, then create the token.

The token is shown once. Copy it into the script or a password manager at once: Tidhold keeps only a fingerprint of it
and cannot show it again. If it is lost, revoke it and make a new one.

A token looks like `tdh_abcdefghijklmnop_` followed by 52 more characters. Treat it like a password.

## Rights

| Right | What it allows |
|-------|----------------|
| `files:read` | List, search and download files, archives, thumbnails, previews and versions. |
| `files:write` | Create folders, upload, move and delete files. |
| `shares:read` | List the shares you made, those you received, and your public links. |
| `chat:read` | List your conversations and read their messages. |
| `chat:write` | Send messages, mark a conversation as read, and start a conversation. |
| `status:read` | Read the status of the server. For administrators only, and alone on its token. |

No token ever reaches the administration, the security of an account (password, second factors, passkeys, app
passwords, tokens), the trash or the sign-in. Those stay with the interface, signed in with two factors.

## Call the API

Send the token in the `Authorization` header, under `/api/v1/`:

```bash
TOKEN='tdh_...'
curl -H "Authorization: Bearer $TOKEN" 'https://cloud.example.org/api/v1/files/list?path=Photos'
```

Create a folder:

```bash
curl -X POST -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"path":"Photos/2026"}' https://cloud.example.org/api/v1/files/folders
```

Upload a file, then download it:

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" --data-binary @report.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/report.pdf'
curl -H "Authorization: Bearer $TOKEN" -o report.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/report.pdf'
```

A download carries an `ETag` header that changes whenever the file changes. To replace a file only if nobody changed it
since you read it, send that tag back in `If-Match` with `overwrite=true`. The server answers `412` when the file has
changed, and keeps the newer version. `If-None-Match: *` refuses to replace a file that exists.

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" -H 'If-Match: "8de3f2a1b4c5d6e-1a2b"' --data-binary @report.pdf \
  'https://cloud.example.org/api/v1/files/content?path=Documents/report.pdf&overwrite=true'
```

Never put a token in an address: addresses end up in logs and browser histories.

What the server answers:

| Answer | Meaning |
|--------|---------|
| `401` | The token is unknown, expired, revoked, belongs to a disabled account, or came from a network it does not allow. Each one counts as a failed sign-in for your address, and too many block it for a while. |
| `403` | The token lacks the right of this route, or the route is not open to tokens. |
| `400` | The token was sent outside `/api/v1/`, or together with a session cookie. |
| `412` | The file changed since you read it, or exists already with `If-None-Match: *`. Nothing was written. |
| `429` | Too many requests from this account. Wait and try again. |

The problems that the OpenAPI document lists for each route (`400`, `401`, `403`, `404`, `413` and `429`) share one JSON
shape, `ProblemDetails`, sent as `application/problem+json` as RFC 9457 describes it. Its fields are `type`, `title`,
`status`, `detail`, `instance` and, for an invalid input, `errors`. A `429` also carries a `Retry-After` header, in
seconds.

Tokens also follow the allowed networks of the server, and a lockdown of the server revokes every token.

## The description of the API

The routes of `/api/v1/`, their parameters and their answers are described in an OpenAPI document at
`https://<your domain>/api/v1/openapi.json`, readable without signing in. A copy is in
[api/openapi-v1.json](api/openapi-v1.json). Within `/api/v1/`, routes and fields are only added, never removed or
changed, so a script written today keeps working. A test compares the served document with this copy (ADR 0054).

## Server status for Home Assistant

An administrator can make a monitoring token: a token with the `status:read` right alone. It reads
`GET /api/v1/status` and nothing else, and only from the networks allowed for the administration.

```json
{
  "version": "1.8.0",
  "status": "Healthy",
  "startedAt": "2026-12-22T06:00:00+00:00",
  "uptimeSeconds": 16200,
  "checks": [{ "name": "database", "status": "Healthy", "description": "..." }],
  "dataDisk": { "name": "data", "reachable": true, "freeBytes": 412000000000, "totalBytes": 1000000000000, "usedBytes": 588000000000 },
  "storageLocations": [{ "name": "Archive", "reachable": true, "freeBytes": 812000000000, "totalBytes": 2000000000000, "usedBytes": 1188000000000 }],
  "accounts": { "people": 5, "active": 4, "serviceAccounts": 1 },
  "alerts": [{ "key": "health:free-space", "title": "...", "severity": "warning", "since": "2026-12-22T08:00:00+00:00" }],
  "backup": { "finishedAt": "2026-12-22T03:41:00+00:00", "result": "succeeded", "lastSuccessAt": "2026-12-22T03:41:00+00:00", "sizeBytes": 588000000000, "copy": "20261222-033000" }
}
```

`status` is `Healthy`, `Degraded` or `Unhealthy`. `alerts` lists the alerts raised whose problem has not ended.
`backup` describes the last run of `tidholdctl backup`, and is `null` until one has run. Its `result` is `succeeded`,
`failed` or `check-failed`, and `lastSuccessAt` is the end of the last copy that passed its check. The destination of
the copies is left out: only the administration shows it. See [Backups](operations/backups.md).

In Home Assistant, put the token in `secrets.yaml`:

```yaml
tidhold_status_token: "Bearer tdh_..."
```

Then add a RESTful sensor to `configuration.yaml`:

```yaml
rest:
  - resource: https://cloud.example.org/api/v1/status
    scan_interval: 300
    headers:
      Authorization: !secret tidhold_status_token
    sensor:
      - name: "Tidhold status"
        value_template: "{{ value_json.status }}"
      - name: "Tidhold free space"
        value_template: "{{ (value_json.dataDisk.freeBytes / 1000000000) | round(1) }}"
        unit_of_measurement: "GB"
      - name: "Tidhold alerts"
        value_template: "{{ value_json.alerts | count }}"
      - name: "Tidhold last backup"
        value_template: "{{ value_json.backup.lastSuccessAt if value_json.backup else 'never' }}"
```

To be told at once rather than every five minutes, send the alerts to Home Assistant by webhook, as
[Diagnostics and notifications](operations/notifications.md) explains.

## Messages from Home Assistant

A service account lets a program write in the chat without any access to files.

1. In **Administration > Users**, create a service account named, for example, "Home Assistant".
2. Open it and create a token with the `chat:write` right, and `chat:read` if it must find its conversations. Copy the
   token.
3. In Tidhold, the person to notify starts a conversation with "Home Assistant", or adds it to a group conversation.
   A service account cannot start a conversation or invite anyone. It writes only where a person brought it, and the
   person who started a conversation can remove it.
4. Find the id of the conversation, with the `chat:read` right:

   ```bash
   curl -H "Authorization: Bearer $TOKEN" https://cloud.example.org/api/v1/chat/conversations
   ```

In Home Assistant, add the token to `secrets.yaml` (`tidhold_chat_token: "Bearer tdh_..."`) and a REST command to
`configuration.yaml`:

```yaml
rest_command:
  tidhold_message:
    url: "https://cloud.example.org/api/v1/chat/conversations/{{ conversation }}/messages"
    method: post
    headers:
      Authorization: !secret tidhold_chat_token
    content_type: "application/json"
    payload: '{"text": {{ message | tojson }}}'
```

An automation then sends a message:

```yaml
actions:
  - action: rest_command.tidhold_message
    data:
      conversation: "3f2c9a4e-0b1d-4c7e-9a55-1d2e3f4a5b6c"
      message: "The front door has been open for ten minutes."
```

## Revoke a token

Revoke a token you no longer use from the **API tokens** section of your account. An administrator sees how many tokens each account
holds in its details panel, and can revoke them all at once, for example when a laptop is lost.

Some actions revoke every token of an account at once, because they follow a possible intrusion:

- **Sign out everywhere** on the account page.
- A new password chosen with a reset link.
- The recovery of an administrator account with `tidholdctl recover-admin`.
- Disabling the account. Enabling it again does not bring the tokens back.
- The lockdown of the server, for every account.
