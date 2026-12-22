# ADR 0040: Lockdown, and taking back an administrator account

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

A family that thinks its server was broken into needs to shut the intruder out at once, from a shell on the server, without
knowing how they got in: a stolen session, an app password, a public link handed around, an administrator account taken
over. Signing out one account from the administration is not enough when that administration may itself be in the wrong
hands.

An administrator who lost their password and second factors, or whose account someone else took and locked them out of,
had no way back but another administrator. A family often has only one.

ADR 0039 already lets `tidholdctl` act on the server without opening the database: it leaves a request file in the data
folder, restarts the server, and the server applies the request at its start through its own code and security log.

## Decision

### Lockdown

- **`tidholdctl lockdown`** writes `start` in the request file (`Tidhold:Emergency:LockdownRequestFile`) and restarts the
  server. At its start the server does the following in one write transaction.
  - It stores the lockdown in the `Lockdown` table, so a restart does not end it.
  - It renews the security stamp of every account, which ends every session and the re-authentication marks with it. It
    also stores the time on every account (`SessionsRevokedAt`). A session cookie issued before that time is checked on
    its very next request, whatever `Tidhold:Accounts:SessionValidationInterval` says, so a stolen session cannot outlive
    the lockdown by having raised the interval. The interval itself is capped at five minutes, at start and in the
    administration.
  - It revokes every app password. A stolen app password is a likely way in, and WebDAV does not ask for a second factor.
  - It revokes the invitation and password reset links, which a stolen administrator session could have issued. Recovery
    links come from `tidholdctl` only, and are kept.
- **While it lasts**:
  - Only administrators sign in. Any other account whose password, second factor or passkey is right gets `403` with
    "The server is temporarily closed. Contact your administrator.", in the language of the request. A wrong password
    still gets the usual answer, so the lockdown tells nothing about which accounts exist. The password is checked and
    counted as at a normal sign-in, without opening a session.
  - Every public link and drop link answers as an unknown link. The links are not deleted: their owners see them marked
    suspended, and they work again once the lockdown ends.
- **Lifting it** takes `tidholdctl lockdown --lift`, or the **Lift the lockdown** button of the red banner shown at the top
  of the administration. The button asks for the password and second factor again, as a sensitive setting does (ADR 0037):
  a stolen session alone must not end a lockdown started against it.
- **Told, not hidden.** `lockdown-started` and `lockdown-lifted` go to the security log with who did it, and an activity
  entry reaches every administrator (but the one who lifted it), and so their digests.

### Taking back an administrator account

- **`tidholdctl recover-admin <user-name> [--make-administrator]`** makes a random token of 256 bits itself and writes only
  its SHA-256 to the request file (`Tidhold:Emergency:AdministratorRecoveryRequestFile`), with the user name and the end of
  the link (`Tidhold:Releases:RecoveryLinkLifetime`, 30 minutes). Once the server took the request, it prints the link,
  `#/link/<token>`, after `Tidhold:Releases:PublicAddress` when set. The token never sits in the data folder, the database
  or the server's memory.
- **At its start**, in one write transaction, the server enables the account if it was disabled. It makes the account an
  administrator when `--make-administrator` was given, and refuses the request otherwise for an account that is not one.
  It removes the account's password, authenticator, passkeys and app passwords, renews its security stamp, stores the time
  as above so its sessions end on their next request, and replaces its account links by the recovery link. A request whose
  link would work longer than `Tidhold:Emergency:MaximumRecoveryLinkLifetime` (one day) is refused, and tidholdctl accepts
  one day at most for `Tidhold:Releases:RecoveryLinkLifetime`. Everything is removed at once rather than when the link is opened: whoever took the
  account over is out at that moment, and nobody can open the account until the link sets a new password.
- **The link** opens the usual page for account links, which shows it as a recovery. It sets the password once, lifts the
  account's lockout and writes `admin-recovery-used`. A wrong, used or expired token counts as a failure of the address,
  as for reset links. The account must then set up a second factor before it reaches the administration, as any
  administrator. The other administrators get an activity entry.
- **A request the server cannot apply** (unknown account, an account that is not an administrator, an expired or
  malformed request) is renamed with the `.refused` extension and the reason goes to the server log. `tidholdctl` sees the
  renamed file, deletes it and says to read `journalctl -u tidhold`. It never reads that file: it runs as root in a folder
  the server's account owns, which could have replaced the file with a link.

### Common to both

- Request files are written as in ADR 0039: the old file or link is deleted without being followed, and the new file is
  created with `CreateNew`, for root alone, then given the permissions `0644` once written. A file the server cannot read
  does not stop it from starting, and stays in place for `tidholdctl` to report.
- **Only root writes a request.** The data folder belongs to the server's account, so a flaw that lets someone write
  files as that account could otherwise plant a recovery with `--make-administrator`, or lift a lockdown. On Linux the
  server opens the request and checks, with `statx`, that the path is a plain file and not a link, that the opened file is
  the one the path names, that root owns it and that neither its group nor other accounts can change it. Anything else is
  renamed `.refused` with the reason in the log. .NET reads the permissions of a file but not its owner, so the check calls
  `statx` in libc, whose layout is the same on every Linux architecture, behind the `IRequestFileAuthorCheck` contract.
  On other systems, used for development and tests only, the server refuses links and cannot check the owner. The same
  check applies to the request of `tidholdctl allowed-networks clear` (ADR 0039). The server can still delete or rename a
  file root wrote, since the folder is its own.
- **Names, not paths.** `Tidhold:Emergency:LockdownRequestFile` and `AdministratorRecoveryRequestFile` must be plain file
  names, without a folder or `..`: the requests stay in the data directory.
- The fail2ban filter leaves out the four new events. They are records of what the operator did, not signs of abuse.

## Alternatives Considered

### Delete the public links and app passwords during a lockdown
- **Pros**: nothing to suspend or restore.
- **Cons**: every owner would have to send all their links again, for links that were probably never the way in.
- **Why not**: links are suspended and come back, app passwords are revoked since they are a likely way in and easy to make
  again.

### The server makes the recovery token and writes it to a file for tidholdctl
- **Pros**: the server issues the link as for any account link.
- **Cons**: the working link sits in the data folder, and root would read a file the server's account controls.
- **Why not**: tidholdctl makes the token and hands over its hash only, which the server stores as it stores every link.

### Remove the second factors when the link is opened
- **Pros**: nothing changes until the owner acts.
- **Cons**: until then, whoever took the account over keeps the password and their own second factor.
- **Why not**: the account is reset when the request is applied, so the intruder is out at once.

## Consequences

### Positive

- One command shuts everybody out but the administrators, without knowing how the intruder came in.
- A family with a single administrator can get its account back with a shell on the server.

### Negative

- Both commands restart the server. During a lockdown, the family can use nothing until an administrator lifts it.
- After a lockdown everybody signs in again, and makes their app passwords again.

### Risks

- The owner check calls libc directly. A Linux without `statx` (glibc older than 2.28, before Debian 10) refuses every
  request, with the error in the log.

- Anyone with root on the server can take any account. They could already read every file and the database, so this
  gives them nothing new, and `admin-recovery-requested` and the activity entries leave a trace.
- A recovery link copied by someone else works for them. It works once and for 30 minutes by default, and `tidholdctl`
  says not to send it by e-mail or chat.
