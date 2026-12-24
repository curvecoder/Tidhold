# ADR 0055: Notifications on the phone with Web Push, encrypted and signed by Tidhold itself

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T49 lets the installed app (ADR 0035) tell a person about a new message, a folder shared with them or files received
through a drop link, the way a phone application does. Digests by e-mail and ntfy (ADR 0034) arrive every few minutes and
need an address or a topic. Browsers and phones receive Web Push: the browser gives the page an address at its push
service (Google, Mozilla, Apple or Microsoft) and two keys, and the server posts an encrypted message to that address.
The push service sees who receives, never what (RFC 8291). The server signs each request with its own key (VAPID,
RFC 8292). The service unit only lets the server reach the local network (ADR 0023).

## Decision

- **Our own code, on the .NET cryptography**: `PushPayloadEncryptor` writes the `aes128gcm` body of RFC 8291 with
  `ECDiffieHellman`, `HKDF` and `AesGcm`, and `VapidSigner` the ES256 token of RFC 8292 with `ECDsa`. The worked example
  of RFC 8291 is a unit test. No other library.
- **One key pair per server**, made at the first need. The private key is kept in the database protected by Data
  Protection, as the second factor secrets are (ADR 0022).
- **One subscription per device** (`PushSubscriptions`), owned by an account, at most `Tidhold:Push:MaximumDevicesPerUser`.
  An address the push service answers 404 or 410 for is deleted, and so is one that failed `MaximumFailures` times in a row.
- **Only addresses of known push services**: the endpoint must be `https`, without user name or port other than 443,
  and its host must match `Tidhold:Push:AllowedServiceHosts`. A user cannot make the server post anywhere else.
- **Sent at once, in the background**: the event is put in a bounded queue and a worker sends it. A full queue drops
  the notification, never the change that caused it.
- **What is pushed**: a message to the members of a conversation who have no page of Tidhold open (no chat stream), a
  share and files added to a shared folder, files received through a drop link. Each kind can be turned off per account.
  The text is in the account's language. `MessagePreviewLength` sets how much of a message is shown, 0 shows none.
- **Off until set**: Web Push needs `Tidhold:Push:Subject`, the contact the push services may use (`mailto:` or an
  `https` address). The unit's address filter must then let the server reach the Internet, through a drop-in or an
  HTTP proxy (`Tidhold:Push:Proxy`). The operations guide explains both.

## Alternatives Considered

### The WebPush or Lib.Net.Http.WebPush packages
- **Pros**: written already.
- **Cons**: one pulls BouncyCastle, both bring code we do not read into the path of every message. The .NET cryptography
  covers both RFCs in a few hundred lines, checked against the RFC example.
- **Why not**: a dependency for something the base library already does.

### Push through ntfy only
- **Pros**: nothing new on the server.
- **Cons**: needs the ntfy application on the phone and a topic per person. Messages arrive in another application.
- **Why not**: the installed app should notify on its own.

### A notification only when the app is open (Notification API)
- **Why not**: a phone stops the page, so nothing arrives when it matters.

## Consequences

### Positive
- A person sees a message on the phone within seconds, with Tidhold's icon, and a tap opens the right screen.
- The push services never read the content.
- A device keeps the security stamp of its account. Signing out everywhere or a new password forgets every device, and
  signing out of one browser unsubscribes it first. A device moves to another account only with the same keys, and an
  account sends one test per `TestInterval`.

### Negative
- The server must reach the push services on the Internet, which the default unit forbids. The administrator chooses
  between a drop-in and a proxy.
- On an iPhone, Web Push only works in the app added to the home screen (iOS 16.4 and later).

### Risks
- A subscription address chosen by a user could aim the server at another host. The host list, `https` and the port
  rule hold it, and the HTTP client follows no redirect.
