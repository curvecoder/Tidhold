# ADR-0006: Accounts, sign-in and protection against guessing

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Tidhold is reachable from the Internet and holds other people's files. Accounts are created for known people (family first, other users later), there is no mail server in the first versions, and the owner must be able to set up the first administrator without a default password. ADR 0005 already requires passkeys, TOTP, a second factor for administrators, progressive lockout and a block list.

## Decision

- ASP.NET Core Identity on the SQLite database, schema version 3 (passkeys), password hashing left to Identity. Replaced by Argon2id in ADR 0043.
- Sign-in with an HttpOnly, Secure, SameSite=Strict cookie. Every request that changes state carries an anti-forgery token in a header. Changing a password or using "sign out everywhere" renews the security stamp, which ends the other sessions within a configurable interval.
- No self-registration. An administrator creates an account and receives a single-use invitation link to hand over. A forgotten password is handled the same way with a reset link. Links carry at least 128 random bits, are stored hashed and expire.
- First administrator: while no account exists, the server creates a setup code, writes it to the application log and to `setup-code` in the data folder, and requires it to create the first account. The file is deleted once used.
- Passwords: a minimum length only (12 by default), no composition rules, as NIST SP 800-63B recommends.
- Second factors: TOTP with single-use recovery codes, and passkeys. A passkey sign-in counts as two factors. Administration answers only to a session that signed in with two factors.
- Guessing: failed sign-ins lock the account for a duration that doubles at each new lockout up to a maximum, and the same applies to the client address, counted in memory. Every failure goes to the security log, so fail2ban bans the address at the proxy. The answer and its timing are the same whether the account exists or not.
- Block list: networks entered by an administrator, kept in the database and in memory, refused before any other processing.
- Groups are their own table, used for sharing. Identity roles hold only the administrator right.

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
- **Why not**: can be added later as an option. Identity stays the default.

## Consequences

### Positive
- No mail server, no default secret, phishing-resistant sign-in available from the start.
- Guessing is slowed in the application even without fail2ban.

### Negative
- The administrator hands over invitation links by hand.
- Repeated failures can lock a real user out for a while. The duration is a setting and an administrator can unlock.

### Risks
- A setup code left in an old log: it stops working as soon as the first account exists.
- Lockout as denial of service: anyone who knows a user name can keep that account locked, with about five wrong passwords each time a lockout ends, up to `Tidhold:SignInProtection:MaximumLockoutDuration`. Accepted for a small instance whose users trust each other: the attacker's addresses reach fail2ban, an administrator can unlock the account (T2c), and passkeys (T2d) give the owner a way in that does not depend on the password.
- Address guard full: an attacker with many IPv6 /64 networks can fill `Tidhold:SignInProtection:TrackedAddresses` with locked entries, after which new addresses are no longer counted in memory. Their failures still reach the security log, so fail2ban keeps banning them.
- Parallel guessing: password checks run one at a time per address and per account, so a burst of parallel requests is counted like the same requests sent one after the other.
- Authenticator codes can be replayed within their 30-second window: Identity does not remember used codes. The attacker would also need the password and to act within seconds. Passkeys are not affected.

## Notes on the implementation (lot T2c)

- A passkey sign-in lifts a lockout set by password guesses: the owner proves who they are without the password, so guessing cannot keep them out. This removes the denial of service above for users who registered a passkey.
- Turning the authenticator app on requires the current password, so a stolen session cannot lock the owner out with the thief's phone.
- A session opened with two factors carries the `amr=mfa` claim, as Identity writes it after a second-factor sign-in. Passkey sign-ins add the same claim.
- Once an account has a second factor (authenticator app or passkey), only a session opened with two factors may add, remove or renew one, and adding one also asks for the current password. The password alone, or a stolen password-only session, cannot plant the attacker's own factor or remove the owner's.
- The second step of a sign-in reads the account again inside the credential gate, so parallel wrong codes are each counted and lock the account like wrong passwords.
- Identity stores the authenticator key and the recovery codes in clear in the database. Reading them requires the database file, which already holds everything else. Backups (lot T4) must therefore be protected like the database itself.

## Notes on the implementation (lot T2d)

- Invitation and password reset links carry 256 random bits in base64url. Only their SHA-256 is stored. A new link of the same purpose replaces the previous one, a used link is deleted before the password changes, and a refused password leaves the link usable. Setting the password renews the security stamp, ends the other sessions and lifts a lockout, but signs nobody in: an account with a second factor still needs it at the next sign-in.
- An invited account has no password until its link is used. A sign-in attempt on it answers like a wrong password, with the same hashing time.
- A disabled account is refused at the password, second factor and passkey steps, and its sessions end at their next check.
- Administration (`/api/admin`) checks, in this order, the client network (`Tidhold:Administration:AllowedNetworks`), the administrator role read from the database, and the two-factor mark of the session. An administrator cannot disable themself, revoke their own role or reset their own second factors, so the instance cannot lose its last administrator by accident.
- Deleting an account is left to lot T3, which owns the user's files.
- The periodic session check also refuses a disabled account (`AccountSessionValidator`): an account action can renew the security stamp, so the stamp alone does not end the sessions of a disabled user.
- An administrator cannot issue a reset link for themself: a stolen administrator session would otherwise replace the owner's password without knowing it.
- Disabling an account deletes its links. Spending a link and changing the password happen in one transaction.
- `AllowedNetworks` is not enforced against a missing proxy declaration, because a server reached directly is a valid setup. The configuration reference warns about it. The user list is not paged yet: it is only open to administrators and family-sized instances are expected first.

## Notes on the implementation (lot T2e)

- Groups live in `Groups` and `GroupMembers`. Names are unique without regard to case. Deleting a group or an account removes its memberships. Users see the groups they belong to. Only administrators see the others.
- The block list is read from the database once and kept in memory. Any change through administration makes the next request read it again, and a read that overlaps a change is discarded. The check runs right after the forwarded headers and the exception handler, before the security headers and the rate limiter, and its answer is a bare 403. An entry may have a duration, bounded by a setting. Expired entries are removed when a new one is added. An administrator cannot block a network that contains their own address, the loopback or a declared proxy. A network written in IPv4-mapped IPv6 form is stored in IPv4 form, since clients are compared in that form.
- Group names are stored in Unicode composed form and refuse control and invisible characters, so two names that look the same cannot coexist. Two concurrent writes that pass the checks are settled by the unique index. Refused requests write `address-blocked`, throttled like the rate limit events, so fail2ban can ban the address at the proxy.
- A request body that is not valid JSON, or lacks a field, now answers 400 instead of 500.

## Note (T70)

- A second factor is judged on the account as it is once the request holds it, so that an answer sent while the account was recovered or disabled opens nothing.
- Recovery codes go with the last second factor. A code printed before `tidholdctl recover-admin` no longer signs in.
- Removing a passkey asks for the password, as removing the authenticator does.
