# If the server was compromised

[Documentation](../README.md) · [Version française](emergency.fr.md)

This guide is for the moment you think someone got into your Tidhold server: a sign-in you do not recognise in the
security log, a setting changed that nobody touched, a file shared that nobody shared, an administrator who can no
longer sign in. It needs a shell on the server, as root, and takes a few minutes.

The steps, in order:

1. [Lock the server down](#1-lock-the-server-down), which shuts everybody out but the administrators.
2. [Find out what happened](#2-find-out-what-happened) in the security log and the activity feed.
3. [Take back an administrator account](#3-take-back-an-administrator-account) if yours was lost or taken over.
4. [Lift the lockdown](#4-lift-the-lockdown) once the server is clean.

## 1. Lock the server down

```sh
tidholdctl lockdown
```

The command restarts the server. When it comes back:

- Everybody is signed out, administrators included. Each session ends on its next request.
- App passwords are revoked, so WebDAV clients and phone apps stop syncing.
- API tokens are revoked, administrators' included, so scripts and Home Assistant lose access.
- Invitation and password reset links that were not used yet stop working.
- Public links and drop links answer as if they did not exist. They are not deleted, and they work again once the
  lockdown is lifted. Their owners see them marked as suspended.
- Only administrators can sign in. Everybody else is told the server is temporarily closed.

The lockdown survives restarts and updates. It lasts until you lift it.

The server accepts the request only from root. A request file that is a link, that root does not own, or that other
accounts can change is refused, and `journalctl -u tidhold` says why.

## 2. Find out what happened

Sign in as an administrator. A red banner at the top of the administration says the server is in lockdown.

- Read the security log, `logs/security.log` in the data directory (`/var/lib/tidhold` by default). Look for
  `setting-changed`, `allowed-networks-changed` and sign-ins from addresses you do not know. Its format is described in
  [fail2ban](fail2ban.md).
- Read the activity feed. It shows the settings and network lists other administrators changed.
- In **Administration > Users**, check the list of administrators, and disable any account you do not recognise.
- Check **Administration > Blocked networks** and **Allowed networks**, then **Settings**.
- Look at the server itself too: `journalctl -u tidhold`, the system users, and the proxy in front of Tidhold.

If the intruder got a shell on the server, a lockdown is not enough. Rebuild the server from a clean system and restore
your data from a backup made before the intrusion (see [Harden a Tidhold server](hardening.md)).

## 3. Take back an administrator account

Use this when an administrator lost their password and second factors, or when someone else took the account over:

```sh
tidholdctl recover-admin <user-name>
```

The command restarts the server. The account is then signed out everywhere, and its password, authenticator, passkeys,
app passwords and API tokens are removed. It is enabled again if it was disabled. The command prints a link that works once, for
30 minutes (`Tidhold:Releases:RecoveryLinkLifetime`, one day at most):

```
https://cloud.example.org/#/link/Q2hhbmdlIG1lIHRvIGEgcmVhbCB0b2tlbiwgcGxlYXNl
```

If `Tidhold:Releases:PublicAddress` is not set in `/etc/tidhold/tidholdctl.json`, the link starts with `/#/link/`: put the
address you open Tidhold with in front of it. Open the link in a browser, choose a new password and sign in. Then set up
the authenticator app or a passkey again in **Your account**, since administration asks for a second factor.

Give the link only in person. Anyone who has it can take the account.

To give the administrator role to an account that does not have it, for example when the only administrator account is
gone, add `--make-administrator`:

```sh
tidholdctl recover-admin <user-name> --make-administrator
```

If the server cannot apply the request, for example because no account has that name, the command says so and the reason
is in `journalctl -u tidhold`. Nothing is changed in that case.

The other administrators see the recovery in their activity feed, and the security log records `admin-recovery-requested`
and `admin-recovery-used`.

## 4. Lift the lockdown

Once you trust the server again, click **Lift the lockdown** in the banner of the administration. Tidhold asks for your
password and second factor first. You can also run:

```sh
tidholdctl lockdown --lift
```

Everybody can sign in again, and public links work again. App passwords and API tokens stay revoked: each person makes new
ones in **Your account** for their devices and scripts. Ask everybody to change their password if you think passwords leaked.

The security log records `lockdown-started` and `lockdown-lifted`, and every administrator sees both in the activity feed.
These events are left out of the ready-made fail2ban filter.

## See also

- [Install, update and roll back](installation.md#other-commands): every `tidholdctl` command.
- [Configuration reference](../configuration.md#emergency): the request files.
- [ADR 0040](../adr/0040-lockdown-and-administrator-recovery.md): why it works this way.
