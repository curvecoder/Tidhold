# ADR-0027: WebDAV access to the home, signed in with app passwords

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

The roadmap plans to mount the files on a computer (Windows Explorer, macOS Finder, Linux file managers) and in phone
apps. These clients speak WebDAV with HTTP Basic authentication on every request; they cannot follow the sign-in page,
the anti-forgery token or a second factor. The account password must not be typed into them: it would be stored in
clear by the client and would open the whole account, administration included.

## Decision

Tidhold serves the signed-in account's home under `/dav/` with WebDAV class 1 and 2: OPTIONS, PROPFIND (depth 0 and 1),
GET, HEAD, PUT, DELETE, MKCOL, MOVE, COPY, PROPPATCH (accepted, nothing stored) and LOCK/UNLOCK (tokens handed out,
nothing locked), which Finder and Office need before they write. Each request goes through the same code as the
interface: path rules, quota, upload slots, write leases, deletion to the trash. COPY holds an upload slot, writes the
copy in the `.uploads` folder of the storage location, measures what it wrote against the quota (a folder can grow while
it is copied), and only then moves any entry it replaces to the trash and publishes the copy. MOVE and COPY refuse a
destination that holds the source, or a folder copied into itself.

The only credential `/dav/` accepts is an app password: 160 random bits shown once, stored as a SHA-256 hash, named by
the user, listed and revoked from the Account page. The session cookie is never accepted there, and an app password is
accepted nowhere else, so it opens the files and nothing else. Creating one needs the current password, and a session
opened with two factors when the account has them. A wrong app password counts against the address like a wrong
sign-in, is written to the security log (`app-password-failed`, in the fail2ban filter), and requests from a blocked
address are refused without a check. The hashes are read even for an unknown user name, so the answer time does not
tell which names exist. A disabled account is refused at once. Identity's lockout is not checked: it stops password
guessing, which 160 random bits do not need. App passwords survive a password change made by the user, but end with a
password reset and with "sign out everywhere", the two steps taken when a password may have leaked, and with the
account.

## Alternatives Considered

### Account password over Basic
- **Pros**: nothing to create.
- **Cons**: the password is stored by the client, skips the second factor and opens the administration.
- **Why not**: one stolen phone would give the whole account.

### Hashing app passwords with Identity's password hasher
- **Pros**: same storage as account passwords.
- **Cons**: about 100 ms of CPU per request, and WebDAV clients send dozens of requests per folder.
- **Why not**: a 160-bit random secret cannot be guessed from its SHA-256 hash, so the slow hash buys nothing.

### A WebDAV library (NWebDav, WebDav.Server)
- **Pros**: more of the protocol.
- **Cons**: its own file access, bypassing the quota, trash, leases and path rules; another dependency to watch.
- **Why not**: the protocol subset the clients use is small, and the file rules must stay in one place.

## Consequences

### Positive
- Windows, macOS, Linux and phone apps reach the files without a separate service or port.
- A leaked app password is revoked alone and never opens the administration.

### Negative
- Shared folders are not under `/dav/` yet; only the home is.
- Locks are not enforced: two clients writing the same file at once keep the last write, as in the interface. ADR 0029 enforces them and serves shared folders.
- Properties set by PROPPATCH are not kept; clients only use them for file times.

### Risks
- Browsers cache Basic credentials: a page elsewhere could make the browser send them. Writes need methods (PUT, DELETE,
  MOVE...) that a cross-site page cannot send without a CORS preflight, which Tidhold never allows, and POST is refused.
- Clients send many requests: an app password request counts against its account's rate limit, not the address's.
