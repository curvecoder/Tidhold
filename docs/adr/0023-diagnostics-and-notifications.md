# ADR-0023: Diagnostics page and alerts by ntfy or e-mail, checked inside the server

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

An administrator of a home server rarely reads the journal. A disk that fills up, an archive disk left unplugged, a burst
of errors or an update rolled back at night go unnoticed until a user complains. When something goes wrong, the
administrator also needs one place that says what the server sees (version, checks, proxy, previews) and something to
attach to a question without leaking a password.

## Decision

A background service runs the health checks and an error count every `CheckInterval`, and sends an alert through every
configured channel, ntfy (an HTTP POST to a topic) and e-mail (SMTP through MailKit). The same alert is repeated at most
every `RepeatInterval` while its problem lasts. A new `storage-locations` check reports unreachable or nearly full
locations as Degraded without being part of readiness, so an unplugged archive disk never rolls an update back.
`tidholdctl` writes `update-failure.json` beside the database when it rolls an update back. The server reads and deletes
it at start and sends the alert. The administration shows a Diagnostics tab and a text report built only from facts that
hold no secret.

## Alternatives Considered

### Leave monitoring to an external tool (Uptime Kuma, Prometheus)
- **Pros**: richer history and graphs.
- **Cons**: one more service to install, update and secure, which is what Tidhold tries to avoid. It sees only HTTP
  answers, not a rolled-back update or an unplugged location.
- **Why not**: the operators Tidhold targets do not run one. The server can still be watched by one through
  `/health/ready`.

### Have tidholdctl send the alert itself
- **Pros**: the alert leaves even if the old release does not start.
- **Cons**: the channel settings and secrets would be read by two programs, and the rollback already proves the old
  release starts.
- **Why not**: the handoff file keeps the settings in one place.

## Consequences

### Positive
- Problems reach the administrator's phone or mailbox without another service.
- The report can be shared: it never holds the ntfy token, the SMTP password or any user content.

### Negative
- The systemd unit blocks outbound connections outside the local networks (hardening guide). A public ntfy or mail server
  needs an `IPAddressAllow=` override, documented in the operations guide.
- A new dependency, MailKit.

### Risks
- An alert storm if a check flaps: the repeat interval limits each alert, and a cleared alert is sent again only when its
  problem returns.
