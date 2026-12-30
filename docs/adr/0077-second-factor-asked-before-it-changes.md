# ADR-0077: The second factor is asked before it changes

**Date**: 2026-12-30
**Status**: accepted
**Deciders**: the maintainer, and Claude for the design

## Context

A session opened with two factors and the password were enough to turn the authenticator app off, to remove a passkey or to
add another one. Someone at an open computer who knew the password could thus replace the factors of the owner. They could
then unlock the protected folders, since the unlock asks for the second factor the account has at that moment (ADR 0076).

## Decision

- Once an account has a second factor, **the password and a current factor are asked for again before any factor is added,
  removed or renewed**. The factor is the code of the authenticator app, or a passkey of the account.
- **A recovery code is accepted here in place of the app**, once, for someone who lost their phone. It is a second factor at
  sign-in already.
- It uses the confirmation of ADR 0037: `POST /api/account/reauthentication` marks the session, and the change is accepted
  within `Tidhold:Settings:ReauthenticationLifetime`. Otherwise the answer is 403 with the type `reauthentication-required`,
  and the interface opens its window, then sends the change again. The session the browser gets after a new passkey or a new app no longer has the mark.
- An account with the password alone gives the password with the change, as before.
- App passwords and API tokens keep their own rule: the password, in a session opened with two factors.

## Alternatives Considered

### The factor sent with each change
- **Pros**: a confirmation serves one change only.
- **Cons**: the browser holds one passkey exchange at a time, so a passkey cannot be proved and created in one request.
- **Why not**: a mark of a few minutes covers both steps, and the administration uses it already.

### No recovery code
- **Pros**: the owner must hold the device.
- **Cons**: a lost phone could only be replaced by an administrator.
- **Why not**: whoever has the code can sign in with it anyway.

## Consequences

### Positive
- The password and an open session no longer give the protected folders away.
- The account screen asks for the password once, in one window.

### Negative
- Someone who has only a passkey and loses it needs an administrator, who resets the second factors, or
  `tidholdctl recover-admin` for the last administrator.

### Risks
- For a few minutes after a confirmation, the same session can change the factors without another one.
- That mark is the one of the administration. A recovery code therefore also opens the sensitive settings, for an
  administrator. They could reach them with it anyway, by setting up a new app.
