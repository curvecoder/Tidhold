# ADR 0043: Argon2id password hashes, a bound on their computations, and leaked passwords refused

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Account passwords were hashed by ASP.NET Core Identity's default hasher, PBKDF2-HMAC-SHA512 with 100,000 iterations
(ADR 0006), and link passwords by the same hasher (ADR 0010). PBKDF2 needs almost no memory, so a graphics card tries
guesses against a stolen database at a rate no server can match. OWASP now recommends Argon2id, whose memory cost removes
that advantage.

Memory is also the risk on the server side. The reference installation has one virtual CPU and 512 MB. Each Argon2id
computation fills its memory while it runs, so a burst of sign-ins could exhaust the server if nothing bounds them.

Finally, a slow hash does not help a password that attackers try first. Tidhold had only a minimum length (12 characters
for accounts, 8 for links), which `qwertyuiop123` or the user's own name pass.

## Decision

**Algorithm and library.** Account and link passwords are hashed with Argon2id through libsodium, used by the `Geralt`
package 4.5.1 (MIT, maintained, .NET 10) over the official `libsodium` package 1.0.22 (ISC), which ships the native
library for Windows and for Linux x64, arm64 and musl. libsodium implements Argon2id version 0x13 of RFC 9106 and writes
the PHC string format `$argon2id$v=19$m=19456,t=2,p=1$<salt>$<hash>`, with a 16-byte random salt and a 32-byte hash. It
compares hashes in constant time. A test verifies a hash made by an independent implementation that reproduces the
reference vector of the Argon2 authors. No shared framework holds a password hasher.

**Cost as settings.** `Tidhold:Passwords:HashMemoryMegabytes` (19) and `HashIterations` (2) are the OWASP minimum for
Argon2id. Parallelism is 1, the only value libsodium computes, and the right one on one CPU. Each hash carries its own
cost, so changing the settings never breaks an existing hash.

**Conversion at the next sign-in.** The hasher verifies three kinds of hash. A current Argon2id hash answers `Success`.
An Argon2id hash with less memory or fewer passes than the settings, or a PBKDF2 hash written by Identity, answers
`SuccessRehashNeeded`. Identity then stores a new hash in the same sign-in, in `UserManager.CheckPasswordAsync`. A hash
stronger than the settings is kept: lowering the settings does not weaken existing hashes. Link passwords are converted
the same way after a successful unlock, by an update that applies only if the stored hash did not change meanwhile.

**Bound on computations.** `PasswordHashingGate` lets `MaximumConcurrentHashes` (2) computations run at once, about
40 MB with the default cost. The sign-in, the check of a current password, the password change, the setup, the
invitation and reset links, and the link pages take a computation asynchronously before calling Identity. The wait ends
with the request and lasts `MaximumHashWait` (5 seconds) at most. The hasher itself takes a computation when it is called
by any other path, with the same bounded wait, so the bound holds everywhere. The sign-in takes it inside the address and
account locks, so parallel guesses at one account hold one computation at most.

The wait counts from the start of the check, not from the moment the check reaches the gate: the time a sign-in spends
in the address and account locks is taken from the same `MaximumHashWait`. Load tests showed why (see
`docs/operations/capacity.md`). With the wait counted only at the gate, the account locks let at most one sign-in per
account reach it, so the queue at the gate never lasted 5 seconds. Bursts of 160 and 320 sign-ins per second on one
processor then queued in the account locks for up to 11 and 27 seconds, and no request was ever answered busy.

The computation itself runs on a thread started for it, outside the thread pool. Identity calls the hasher
synchronously, and Argon2id holds its thread for tens of milliseconds of processor work. On one processor the pool keeps
two or three threads under such a load, so two computations on pool threads left every other request queued behind
them: the same tests measured up to 3,500 queued work items, and a folder listing took 9 to 15 seconds during the burst.
Only the part of the work before its first asynchronous wait runs on that thread, which is where Identity checks the
password. What follows goes back to the pool.

When the wait runs out, the server answers `503` with `Retry-After` and "The server is busy. Try again in a moment.", and
the link page shows the same in HTML. An overload is not an authentication failure: the password was not checked, so
nothing is counted against the account or the address, and nothing is written to the security log that fail2ban reads.
A warning goes to the server log instead. It is written once per `BusyWarningInterval` (1 minute) at most and
reports how many requests were refused since the previous one, because a flood of sign-ins would otherwise write a
journal line per request to a slow disk.

**Bound on the cost of a stored hash.** A hash read from the database carries its own memory and passes. A corrupted or
tampered row with `m=4194304` or `t=1000000000` would hold a computation for minutes at each attempt, or take the process
down on 512 MB. The hasher refuses to compute a stored hash above 1024 MB of memory or 16 passes, the upper bounds of
`HashMemoryMegabytes` and `HashIterations`, which the start-up validation of the settings now also enforces. It answers
`Failed` and logs a warning that names the account or link and never the hash. The owner then needs a reset link.

**Decoy.** The check that hides unknown and locked accounts (ADR 0006) verifies a decoy Argon2id hash of the current cost,
made again when the cost settings change, through the same bound.

While some accounts still hold a PBKDF2 hash, which costs 80 ms against 14 ms, that decoy alone would show which user
names exist: an account not yet converted would answer slower than an unknown name. Tidhold therefore counts the
accounts whose hash is not an Argon2id one, by reading only the start of each hash. The count is read at the first use,
then again every `LegacyHashCheckInterval` (5 minutes). While it is not zero, a share of the user names equal to the
share of those accounts is answered with a PBKDF2 decoy instead of the Argon2id one. The choice is a keyed hash of the
user name with a key drawn at each start, so a name always gets the same kind of answer, as a real account does, and the
unknown names cannot be listed. When the last such hash is replaced, the next reading ends the extra work. The count only
goes down, so a reading that is too old costs a little more decoy work and never leaks. Choosing among the two kinds of
hash by name, rather than always spending both costs, keeps an unknown name from being slower than every real account,
which would be a signal of its own.

The decoy does not cover the opposite case. When an administrator raises `HashMemoryMegabytes` or
`HashIterations`, accounts that have not signed in since still hold a cheaper Argon2id hash and answer a little faster
than the decoy, until their owners sign in. This is accepted. The gap is a few milliseconds against the 80 ms of the
former hash, the setting is sensitive and rarely changed, and each account leaves the gap at its next sign-in. Following
the slowest stored cost would need a decoy per cost found in the database for a difference this small.

**Session kept when a check replaces a hash.** Replacing a hash goes through Identity, which renews the security stamp.
A sign-in issues its session after the check, so it is unaffected. A check of the current password under a session, such
as a password change, a second-factor change or a re-authentication, would end that very session at its next
validation. After such a check replaced the stored hash, the session is issued again with the new stamp, keeping its
lifetime, its two-factor mark and its re-authentication time. The account's other sessions still end, once.

**Leaked passwords.** Tidhold ships the 100,000 passwords found most often in leaks, the file
`100k-most-used-passwords-NCSC.txt` of SecLists (MIT), embedded in the server. Its source and licence are in
`src/Tidhold.Server/Passwords/leaked-passwords.NOTICE.md`, copied next to the server. The list is read on the first
password chosen and kept as a sorted array of 64-bit fingerprints of the lower-case entries, searched by bisection. The
comparison ignores case: a leaked password in capitals falls to the same attacks. An Identity password validator refuses
such a password, and one equal to the account's user name or display name, wherever a password is chosen: setup,
invitation, reset link, administrator recovery and change. The link creation refuses a leaked link password.
`RefuseLeakedPasswords` (true) turns the list off. No outside service is ever asked.

All six settings are sensitive (ADR 0037): each one weakens a protection when lowered or raised.

**Measurements** on the development machine (Windows, .NET 10, Release), default cost:

| What | Result |
|---|---|
| One Argon2id hash through libsodium | 12 ms, 19 MB of native memory freed at once, under 20 KB of managed memory |
| One Argon2id verification | 14 ms |
| One PBKDF2-HMAC-SHA512 hash, 100,000 iterations (former hasher) | 80 ms |
| One Argon2id hash with Konscious.Security.Cryptography (managed) | 105 ms, 19 MB of garbage per hash, process peak 324 MB after 23 hashes |
| List of leaked passwords, 97,747 distinct fingerprints | 779 KB |
| Same list as a `FrozenSet<string>` | 5.9 MB, plus 3.9 MB for the strings |

## Alternatives Considered

### Konscious.Security.Cryptography.Argon2 (managed)
- **Pros**: MIT, no native library, gives the reference vector.
- **Cons**: last release in 2024, nine times slower, and each hash leaves 19 MB on the large object heap. The garbage
  collector let the process reach 324 MB after a handful of hashes, more than half of the reference server.
- **Why not**: the memory pattern defeats the purpose of the bound.

### Isopoh.Cryptography.Argon2 (managed)
- **Pros**: CC0, writes the PHC format itself.
- **Cons**: last release in 2023, managed speed, and memory locking that fails under the low `RLIMIT_MEMLOCK` of a
  container.
- **Why not**: same cost as Konscious with less maintenance.

### Keep PBKDF2 and raise its iterations
- **Pros**: no new dependency.
- **Cons**: a graphics card keeps its advantage whatever the iterations, and each sign-in already costs 80 ms.
- **Why not**: does not address the threat.

### Ask Have I Been Pwned for each new password
- **Pros**: the full list of breached passwords, always current.
- **Cons**: a call to an outside service for each password, even anonymised by k-anonymity, and a server that must reach
  the Internet, which the service file forbids (hardening guide).
- **Why not**: Tidhold never needs the Internet.

### Keep the leaked passwords as strings, or in a Bloom filter
- **Pros**: strings need no hashing at load, a Bloom filter is smaller.
- **Cons**: strings cost ten times the memory. A Bloom filter of the same size gives more false refusals and needs its
  own code.
- **Why not**: 64-bit fingerprints are small enough, exact enough and simple.

## Consequences

### Positive
- A stolen database costs an attacker 19 MB per guess instead of a few bytes.
- Sign-in is faster than with PBKDF2, and its memory stays bounded under a burst.
- Existing hashes convert without any action, and the decoy keeps the same timing while they do.
- The most common passwords and the account's own names are refused without any outside service.

### Negative
- A native library joins the server. The release must keep the `runtimes/<rid>/native` folder of libsodium.
- Converting a hash at sign-in goes through Identity's own code, which renews the security stamp: the account's other
  browser sessions are asked to sign in again within `SessionValidationInterval`, once per account. App passwords and
  API tokens are not affected.
- A mixed population of PBKDF2 and Argon2id hashes cannot be matched exactly by a decoy. The share of names answered
  slowly follows the share of accounts, which hides each name but leaves an attacker who tries many names a picture of
  the proportion, which says nothing about any one name. It ends when the accounts are converted.
- Passwords chosen before this version are not checked against the list.
- Only about 1,300 entries of the list have 12 characters or more, so for accounts the list mostly matters when an
  administrator lowers the minimum length. It matters fully for link passwords, 8 characters by default.

### Risks
- The hashing gate can be kept busy. An attacker with several addresses can hold both computations with wrong guesses,
  and a real user then waits up to `MaximumHashWait` and may receive a `503`. This is accepted. Each address and each
  account holds at most one slot at a time, through the locks taken before the gate. Each attempt that does reach a
  computation still counts toward the address and account lockouts, so the attacker is slowed down and then locked out.
  A `503` checks no password, so it gives no free guess. On one virtual CPU the processor, not the gate, is the real
  limit of what an attacker can send, and the other defences of ADR 0006 and ADR 0039 apply to the same requests.
- A cost raised beyond the memory of the server makes sign-ins fail with an out-of-memory error. The memory setting is
  bounded to 1024 MB and is sensitive, and the configuration reference gives the memory taken by a burst.
- A rollback to a version before this one cannot read Argon2id hashes: accounts that signed in since the update would
  need a reset link. The database copy taken before the update holds the former hashes.
