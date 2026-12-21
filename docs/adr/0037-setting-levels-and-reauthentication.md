# ADR 0037: Three levels of settings, and a new confirmation for the sensitive ones

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

ADR 0024 lets administrators change settings from **Administration > Settings** and keeps some in the settings file, so
that a stolen administrator session cannot weaken them. The lock was decided per section: all of `Accounts`, `Passkeys`,
`Security`, `SignInProtection`, `BlockList`, `Previews` and `Thumbnails` were read-only. An administrator could not change
the length of a display name or the lifetime of an invitation, which protect nothing, while the reason a setting was
locked was not shown. The suffix rule also caught `Versions:MaximumPerFile`, a number whose name happens to end in
`File`.

The settings screen showed a name and a value with no word on what the setting does.

## Decision

- **Descriptions**: each setting has a short description in every locale file of the interface, under
  `settings.description.<full key>`. The screen shows it under the name, in the interface language, and the filter
  searches it. An architecture test fails when a setting of the catalog has no description in a locale file, when a
  description is empty, or when a locale file describes a setting the server no longer has.
- **Three levels, decided per setting** in `SettingsCatalog`:
  - **Settings file only**, shown read-only with one of five reasons:
    - *where data lives*: `Storage`, `Database`, `DataProtection`, `Files:DefaultLocationFolder`, and every text setting
      whose name ends in `Directory` or `File`. Pointing them elsewhere loses or exposes data.
    - *who reaches the server*: `ReverseProxy`, `Administration`, `SecurityHeaders`, `Hsts`, `Interface`, `ApiDocument`,
      `Accounts:CookieNamePrefix`, `Passkeys:ServerDomain`, `RateLimiting:ExemptPaths`, `RateLimiting:Ipv6PrefixLength`
      and `PublicLinks:RobotsTag`. A stolen session could open the administration to the Internet, trust a forged client
      address, publish the API or exempt paths from every limit. Changing the cookie prefix or the passkey domain signs
      everyone out or voids every passkey.
    - *which programs the server runs*: `MediaTypes`, `Thumbnails:Loaders`, `Thumbnails:Extensions`,
      `Previews:ConvertedExtensions`, `Previews:PdfExtensions`, and every text setting whose name ends in `Path` or
      `Command`. They decide which program runs and which hostile file it parses.
    - *where alerts and digests go*: `Notifications:Ntfy`, `Notifications:Email`, `Activity:NtfyServer`, and every
      password or token. A stolen session could send the alerts to itself.
    - *how this screen works*: the `Settings` section, including `ReauthenticationLifetime`.
  - **Sensitive**, changed from the interface after a new confirmation: a setting that weakens a protection when it is
    loosened.
    - `SignInProtection`, all six.
    - `RateLimiting:PermitLimit` and `Window`.
    - `Accounts`: password lengths, request body limit, session lifetime and validation interval, recovery code count,
      second factor timeout, invitation and reset link lifetimes.
    - `PublicLinks`: password lengths, unlock failures, lockout and lifetime, tracked links, unlock form size and
      maximum lifetime.
    - `Thumbnails` and `Previews`: size limits, pixel limit, concurrency, waiting queue, timeouts, libvips threads and
      cache sizes, which bound what a hostile file can make the server spend.
    - `BlockList` limits, the four limits of the security log, the four limits of the search for people,
      `Chat:RequestBodyLimit`, the confirmation of a new e-mail address and the ntfy topic length.
    - `Notifications` check interval, repeat interval, error threshold and window: raising them silences the alerts
      that would reveal an attack.
    - How long users' data is kept: `Trash:RetentionDays`, `Versions:RetentionDays`, `Versions:MaximumPerFile`,
      `Versions:Enabled`, `Chat:RetentionDays` and `Activity:RetentionDays`. Shortening one deletes every user's trash,
      older versions, messages or activity at the next purge, within the hour, and nothing on the screen shows it. Other
      destructive actions of an administrator touch one account or one file at a time and are visible to its owner. These
      settings wipe the data of everyone at once, so they need the same proof as a weakened protection.
  - **Plain**: everything else, such as purge intervals and batch sizes, display limits, the chat, WebDAV, quotas,
    `Notifications:Language` and the passkey timeout, count and name length.
- **A pinning test** (`SettingLevelsTests`) states the level of the security-critical settings and the reason of the
  file-only ones, so that a change of the catalog cannot silently make them editable.
- **Confirmation by a short-lived stamp**: `POST /api/admin/reauthentication` takes the password and either the code of
  the authenticator app or a passkey assertion from `POST /api/admin/reauthentication/passkey-options`. A passkey of the
  same account is accepted in every case, since sign-in already accepts a passkey alone as two factors (ADR 0006), even
  for an account that also has the authenticator app. Without a passkey assertion, the code is required, and an account
  without the authenticator app is asked for its passkey. On success the session
  cookie is issued again with a `tidhold:reauthenticated-at` claim. Changing or resetting a sensitive setting within
  `Tidhold:Settings:ReauthenticationLifetime` (5 minutes by default) of that time is accepted. Otherwise it gets `403`
  with the problem type `reauthentication-required`, and the interface opens the confirmation dialog, then retries.
- **Failures count**: the password goes through the same check as a sign-in, the code through `AccessFailedAsync` and
  the account lockout, and each check runs behind the address lockout of `SignInProtection`. A wrong password writes
  `sign-in-failed`, a wrong code `second-factor-failed`, a failed passkey `passkey-failed`, so fail2ban counts them
  without a new filter line. A right password alone does not clear the escalating lockout of the account: only the full
  sign-in or re-authentication does.
- **Every change is traced, every sensitive change is reported**: each change or reset made from the screen, at any
  level, writes a `setting-changed` line in the security log with the administrator, the setting, the old and the new
  value, with secrets never written. The filter leaves it out. For a sensitive setting, each other active administrator
  also gets a `setting-changed` entry in their activity feed, which reaches their digests by e-mail or ntfy. That entry is
  written once the value is stored, whatever the client does next: dropping the connection does not stop it.

## Alternatives Considered

### Send the password and code with each change
- **Pros**: no state, each change proves itself.
- **Cons**: a reset is a `DELETE`, which carries no body in every client, and an administrator changing three limits in
  a row types the code three times, and a passkey asks for the phone three times.
- **Why not**: the stamp covers a series of changes, lives in the data-protected cookie of one session and survives the
  periodic validation of the session, which carries it over like the second factor claim.

### Keep locking whole sections
- **Pros**: short lists, no confirmation dialog.
- **Cons**: harmless settings stay out of reach, and the reason is never shown.
- **Why not**: the user asked to change from the interface every setting that does not open the server.

### Tell the other administrators by ntfy or e-mail directly
- **Pros**: immediate.
- **Cons**: the alert addresses are a server-wide channel, not one per administrator, and a second sending path would
  duplicate the activity digests.
- **Why not**: the activity feed already reaches each administrator, in the screen and in their chosen digests.

## Consequences

### Positive
- Most settings can be changed from the interface, each with a description in the interface language.
- A stolen session alone can neither open the server nor loosen a protection without the password and second factor,
  and every other administrator sees what changed.

### Negative
- Adding a setting needs a description in each locale file and, when it weakens a protection, a line in the sensitive
  list. The tests point at both.
- The confirmation dialog adds a step to the first change of a sensitive setting.

### Risks
- A setting added later and left plain while it weakens a protection. The pinning test only covers the settings known
  today, so a review of each new setting stays needed.
