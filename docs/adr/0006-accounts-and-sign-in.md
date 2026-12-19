# ADR-0006: Accounts, sign-in and protection against guessing

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Tidhold is reachable from the Internet and holds other people's files. Accounts are created for known people (family first, other users later), there is no mail server in the first versions, and the owner must be able to set up the first administrator without a default password. ADR 0005 already requires passkeys, TOTP, a second factor for administrators, progressive lockout and a block list.

## Decision

- ASP.NET Core Identity on the SQLite database, schema version 3 (passkeys), password hashing left to Identity.
- Sign-in with an HttpOnly, Secure, SameSite=Strict cookie; every request that changes state carries an anti-forgery token in a header. Changing a password or using "sign out everywhere" renews the security stamp, which ends the other sessions within a configurable interval.
- No self-registration. An administrator creates an account and receives a single-use invitation link to hand over; a forgotten password is handled the same way with a reset link. Links carry at least 128 random bits, are stored hashed and expire.
- First administrator: while no account exists, the server creates a setup code, writes it to the application log and to `setup-code` in the data folder, and requires it to create the first account. The file is deleted once used.
- Passwords: a minimum length only (12 by default), no composition rules, as NIST SP 800-63B recommends.
- Second factors: TOTP with single-use recovery codes, and passkeys. A passkey sign-in counts as two factors. Administration answers only to a session that signed in with two factors.
- Guessing: failed sign-ins lock the account for a duration that doubles at each new lockout up to a maximum, and the same applies to the client address, counted in memory. Every failure goes to the security log, so fail2ban bans the address at the proxy. The answer and its timing are the same whether the account exists or not.
- Block list: networks entered by an administrator, kept in the database and in memory, refused before any other processing.
- Groups are their own table, used for sharing; Identity roles hold only the administrator right.

## Alternatives Considered

### Self-registration with email confirmation
- **Pros**: no work for the administrator.
- **Cons**: needs a mail server, and opens the instance to anyone.
- **Why not**: accounts are for known people.

### Fixed default administrator password
- **Pros**: simplest first start.
- **Cons**: a forgotten change leaves the instance open.
- **Why not**: the setup code only works on the machine that holds the data folder.

### External identity provider (OpenID Connect)
- **Pros**: single sign-on with other services.
- **Cons**: one more service to host, against the single-process goal.
- **Why not**: can be added later as an option; Identity stays the default.

## Consequences

### Positive
- No mail server, no default secret, phishing-resistant sign-in available from the start.
- Guessing is slowed in the application even without fail2ban.

### Negative
- The administrator hands over invitation links by hand.
- Repeated failures can lock a real user out for a while; the duration is a setting and an administrator can unlock.

### Risks
- A setup code left in an old log: it stops working as soon as the first account exists.
- Lockout as denial of service: anyone who knows a user name can keep that account locked, with about five wrong passwords each time a lockout ends, up to `Tidhold:SignInProtection:MaximumLockoutDuration`. Accepted for a small instance whose users trust each other: the attacker's addresses reach fail2ban, an administrator can unlock the account (T2c), and passkeys (T2d) give the owner a way in that does not depend on the password.
- Address guard full: an attacker with many IPv6 /64 networks can fill `Tidhold:SignInProtection:TrackedAddresses` with locked entries, after which new addresses are no longer counted in memory. Their failures still reach the security log, so fail2ban keeps banning them.
- Parallel guessing: password checks run one at a time per address and per account, so a burst of parallel requests is counted like the same requests sent one after the other.
