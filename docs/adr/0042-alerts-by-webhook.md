# ADR 0042: Alerts by webhook

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Alerts reach administrators by ntfy and e-mail (ADR 0023). Home Assistant, n8n or Node-RED receive events best as an
HTTP request, which lets them turn an alert into a light, a phone notification or a log entry.

## Decision

A third channel posts each alert as JSON to `Tidhold:Notifications:Webhook:Url`: the kind, the key, the severity
(`info`, `warning` or `critical`), the title, the message, the time and the server name. The address is set in the
settings file only, like the ntfy address: it decides where the server sends requests, which the administration must not
change. The server refuses at start an address that is not absolute http or https, or that carries a user name, a
password or a fragment. Redirects are not followed, so a receiver cannot send the alert elsewhere. As for ntfy, the
systemd unit reaches only local networks, and a receiver on the Internet needs its address in `IPAddressAllow`.

When `SigningSecret` is set, each request carries `X-Tidhold-Signature: sha256=<hex>`, the HMAC-SHA256 of the exact
bytes of the body. The receiver checks it before trusting the alert. A failed request is tried again up to `Attempts`
times, `RetryDelay` apart, each try limited to `AttemptTimeout`. The defaults fit three tries within the send timeout of
the alerts. The dispatch, the repeat interval and the test message are those of the other channels.

## Alternatives Considered

### MQTT
- **Pros**: native to Home Assistant.
- **Cons**: a broker to run and a client library in the server.
- **Why not**: an HTTP webhook reaches Home Assistant and every automation tool without either.

### Address set from the administration
- **Pros**: no file to edit.
- **Cons**: a stolen administrator session could point the server at any internal address.
- **Why not**: the settings file is the place for what decides where the server connects.

## Consequences

### Positive
- Home Assistant can act on an alert with a plain automation.
- The signature lets a receiver refuse forged alerts.

### Negative
- The secret of the webhook lives in the settings file, which must stay readable by the server only.

### Risks
- A receiver that does not check the signature trusts anyone who knows its address.
