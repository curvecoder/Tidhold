# ADR-0024: Settings edited from the administration, stored in the database, locked where they open the server

**Date**: 2026-12-21
**Status**: accepted. Settings are locked one by one, and the sensitive ones need a new confirmation, since ADR 0037
**Deciders**: maintainer

## Context

Every value of Tidhold is a setting (charter Rule 18), but changing one means editing a JSON file in the container and
restarting the service. The maintainer asked to change them from the interface, and per user where it makes sense: a
family member who uploads ten thousand photos hits the request limit that suits everyone else. Some settings must not be
reachable from a browser: an administrator session taken over must not be able to widen who reaches the administration,
trust another proxy, point the data folder elsewhere or choose a command the server runs.

## Decision

Values set in the administration are stored in a `ServerSettings` table and applied to the settings classes after every
file and environment variable (an options post-configuration step): the interface wins, and
`Tidhold:Settings:IgnoreStored=true` in the settings file sets every stored value aside, as the way back when a change
stops the start. The Settings tab lists every setting the server declares (the same reflection over the classes with a
`SectionName` as the configuration reference test), with its default, its current value and where it comes from. A setting
is refused when it is on the locked list: listening, reverse proxy, administration networks, storage and database,
Data Protection, security headers, HSTS, the interface and API document, the security log, passkeys, accounts and
sessions, sign-in protection, the block list, previews and thumbnails, the destinations and credentials of the
notifications, the rate limit exemptions and IPv6 prefix, the password and unlock settings of public links, and every
setting whose name ends in `Path`, `Directory`, `Command` or `File`. A security review showed that a narrower list let a
stolen administrator session keep its session after revocation, switch off brute-force protection, widen the files sent
to LibreOffice, or send the stored ntfy token and SMTP password to its own server. Each value is checked with the same validation as at start
before it is saved. Secrets (`AccessToken`, `Password`) are stored encrypted with Data Protection and never sent back.

Rate limits, quotas, trash retention, public link lifetimes and notifications apply at once. Other settings say "applies
after restart", and a Restart button stops the server with exit code 75 so that systemd (`Restart=on-failure`) starts it
again. The request limit can be set per user: authenticated requests are counted per account with the account's own
limit, or the global one, and anonymous requests per address. The limiter therefore runs after authentication.

## Alternatives Considered

### A configuration source between the files and the environment variables
- **Pros**: environment variables would still win.
- **Cons**: the source has to read the database while the host is being built, before migrations and Data Protection.
- **Why not**: applying the values to the settings classes reads them when the services exist, and `IgnoreStored` gives the
  same way back.

### Write the changes into the JSON settings file
- **Pros**: one place for every value.
- **Cons**: the service user would need write access to its own configuration in `/etc/tidhold`, which the hardening
  removes on purpose.
- **Why not**: a compromised process could rewrite the locked settings too.

### A fixed catalogue of a few editable settings
- **Pros**: each one tested by hand.
- **Cons**: every new setting needs code in two places. Rule 18 asks that all of them be reachable.
- **Why not**: reflection over the declared settings, with a locked list, keeps the two in step.

## Consequences

### Positive
- No shell access is needed for day-to-day tuning. The source of each value is visible.
- A wrong value is refused with the message of the start validation.

### Negative
- Authentication runs before rate limiting: a flood of forged cookies costs one decryption each before being limited.
- Settings read once at start still need a restart.

### Risks
- A value that passes validation but breaks the server: `IgnoreStored` in the settings file restores the file's values
  without losing the stored ones, and resetting the setting in the interface removes it.

## Note (T37)

The request limit no longer uses the framework's rate limiting middleware. That middleware also builds a limiter for
endpoint policies and never disposes it, and the timer of that limiter kept every stopped server in memory. The test
suite, which starts one server per test class, grew past 40 GB. Tidhold uses no endpoint policies, so
`RequestLimitMiddleware` applies the same partitioned limiter, owned and disposed by the container, with the same 429
answer, `Retry-After` header and security event.

## Note (T69)

Returning a setting to its default is checked like a new value, together with the settings that depend on it. An invalid result is refused, where it used to stop the server at its next start.
