# ADR 0041: API tokens, a stable API, and service accounts

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

The family wants to write small tools around Tidhold and to plug it into Home Assistant: read the health of the server,
receive alerts, and let Home Assistant send a message to someone in a Tidhold conversation. The API of the interface
needs a session cookie, an anti-forgery header and often a second factor. A script can do none of that, and its routes
change whenever the interface changes.

App passwords (ADR 0027) already let a program reach `/dav/`, and nothing else. The server sits on the Internet, so a key
given to a script must open as little as possible, end on its own, and be refused from the wrong place.

## Decision

**Tokens.** Each account makes its own API tokens on the Account page: a name, one or more rights, a lifetime in days
(always, at most `MaximumLifetimeDays`), and optionally the networks it may come from. The current password is typed
again, and a second factor is asked when the account has one, as for app passwords. The token is shown once. It reads
`tdh_<public id>_<secret>`: 16 and 52 base32 characters, 260 random bits in all. The server keeps the public id, for the
lookup, and the SHA-256 of the whole token, compared in fixed time. An unknown id is compared against a dummy hash, so it
takes as long as a wrong secret.

**Rights.** `files:read`, `files:write`, `shares:read`, `chat:read`, `chat:write` and `status:read`. Each route says
which right opens it (`RequireScope`) or that it is cookie only (`CookieOnly`). A test fails when an `/api` route says
neither. The gate refuses a token on a route without a right, so a new route stays closed until someone opens it.
Administration, the account itself (password, factors, passkeys, app passwords, tokens), sign-in and setup are refused
to every token, whatever a route says.

**Checks.** A token is sent as `Authorization: Bearer`, under `/api/v1/` only, and never with a cookie. Without a cookie
the anti-forgery check has nothing to guard, and it is skipped. A wrong, expired or revoked token, a token of a disabled
account, or a token from outside its networks answers 401. It counts against the address like a wrong sign-in, is logged
as `api-token-rejected`, and the shipped fail2ban filter reads it. A token request then goes through the allowed
networks of the signed-in area (ADR 0039), and through the request limit of its account (ADR 0024). The last use is
written at most every `LastUsedUpdateInterval`. The lockdown (ADR 0040) deletes every token, administrators' included.

**Revocation.** Whatever ends the app passwords of an account also ends its tokens: signing out everywhere, a password
set with a reset link, and the recovery of an administrator (ADR 0027, ADR 0040). Disabling an account deletes its
tokens too, so enabling it again brings no script back to life. The recovery refuses a service account, which has no
password and is never an administrator.

**Wrong tokens and the request limit.** The gate answers a wrong token before the request limiter, which counts per
account and so knows no account for it. Guessing is held back by the address lockout instead. Each wrong token counts
as a failed sign-in of the address, and once the address reaches `AddressMaxFailures` every token from it is refused
before its hash is looked up, until the lock ends. The secret holds 256 random bits, so the lockout is there to stop
the noise and feed fail2ban, not to protect a guessable value.

**Stable API.** `/api/v1/x` reaches the route `/api/x`, rewritten before routing, so both run the same code. The
interface keeps calling `/api`. The OpenAPI document of the routes open to tokens is served at `/api/v1/openapi.json`,
without sign-in: it names routes and fields, never a secret or a user, and the source code says as much. Its copy is
kept in `docs/api/openapi-v1.json`. A test compares the served document with it and fails when a route, a method, a
parameter, an answer or a field is gone, when a type changes, or when an input becomes required. Additions pass, and the
copy is written again with `TIDHOLD_API_SNAPSHOT_UPDATE=1`.

**Status.** `GET /api/v1/status` needs `status:read`, an account that is an administrator now, and a client inside the
administration networks. It gives the version, the uptime, each health check, the free and used space of the data disk
and of each storage location, the number of accounts, and the alerts not yet ended. It names no folder. `status:read`
is given by administrators only, and alone: a "monitoring token" stolen from a Home Assistant box opens nothing else.

**Service accounts.** An administrator makes one with a display name only. It has no password, no second factor, no
files and no group. It never signs in to the interface, cannot become an administrator, and gets no reset link. It
appears in the chat directory of everyone, marked "Service", even when the directory is limited to shared groups (ADR
0038). It is left out of the file sharing directory and grants. An administrator gives it tokens from its details panel,
with `chat:read` and `chat:write` only. It writes only in conversations a person started with it or added it to. It
cannot start a conversation or invite anyone, and the rules of ADR 0038 apply: the person who started the conversation
can remove it.

## Alternatives Considered

### OAuth 2 with client registration
- **Pros**: standard, scopes and refresh built in.
- **Cons**: an authorization server, consent screens and refresh tokens to run and secure for a family server.
- **Why not**: personal tokens with a fixed end cover the scripts and Home Assistant with far less to get wrong.

### Tokens on every `/api` route
- **Pros**: no path rewrite.
- **Cons**: scripts would be tied to the routes of the interface, which change at will.
- **Why not**: `/api/v1` gives a promise that the interface does not have to keep.

### A private OpenAPI document
- **Pros**: hides the list of routes.
- **Cons**: a script writer needs it before having a token, and the routes are in the published source anyway.
- **Why not**: hiding it protects nothing.

## Consequences

### Positive
- Home Assistant reads the status with a token that opens nothing else, and writes in the family chat through a service
  account that cannot reach any file.
- A new route is closed to tokens until it is given a right, and a test makes the choice visible.

### Negative
- A token is a bearer secret: whoever holds it acts as its account within its rights until it ends or is revoked.
- Routes of the stable API cannot lose a field without a `/api/v2`.

### Risks
- A right given to a route by mistake opens it to tokens. The closed prefixes and the route test limit the damage.
