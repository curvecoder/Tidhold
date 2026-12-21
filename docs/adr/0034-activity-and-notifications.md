# ADR 0034: Activity feed, and digests by e-mail or ntfy

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Users had no way to learn that a folder was shared with them, that someone added files to a folder they share, that a
visitor sent files through a drop link, or that one of their links was about to stop working, except by looking. The
server already sends alerts to the administrator by e-mail and ntfy (ADR 0023), but accounts had no address of their own.

## Decision

An `ActivityEntries` table holds one row per thing that happened, for one recipient: its kind (`shared`, `files-added`,
`drop-received`, `link-expiring`), the display name of the account that acted (none for a visitor or the server), the
folder or link it is about as the recipient knows it (the share's name for a grantee, the path in the owner's home for
the owner), a count, and when it was created, read and delivered. Entries are written where the change happens:

- A new grant adds a `shared` entry for the user, or for each group member but the actor and the owner, in the same
  `SaveChanges` as the grant. A change of right adds nothing.
- An endpoint filter on the upload routes, web and WebDAV, records `files-added` for the share's owner after a
  successful upload by someone else.
- A successful drop records `drop-received` for the link's owner.

Additions by the same actor to the same target within `GroupingWindow` raise the count of the latest entry that is
neither read nor delivered, instead of adding rows. A folder shared again with the same account within that window, after
the grant was taken back, adds no second `shared` entry. The writes after an upload or a drop have their own deadline,
`RecordTimeout`, rather than the request's token: a visitor who leaves once the files are in does not cancel the entry,
and a slow database loses the entry, logged, rather than failing a change that already went through. A background service scans every `ScanInterval`: it records
`link-expiring` once per link (the new `PublicLink.ExpiryNoticeAt` column), for links that still open and end within
`ExpiryNotice`, and deletes entries older than `RetentionDays`, a batch at a time.

`GET /api/activity` returns the caller's newest entries and their unread count. `POST /api/activity/read` marks them all
read, which the Activity screen does when it opens. A badge on the navigation item shows the unread count, and the interface
reads it at start and every few minutes.

Users choose where digests go in `PUT /api/activity/delivery`: an e-mail address (one bare address, at most 254
characters) and an ntfy topic (`^[A-Za-z0-9_-]{1,64}$`, at least `NtfyTopicMinimumLength` characters), stored on the
account. A new e-mail address is not used at once. The server mails it a six-digit code, kept only as a SHA-256 hash with
the account, valid for `EmailConfirmationLifetime` and for `EmailConfirmationMaximumAttempts` wrong tries, and the address
receives digests only once the user types the code in `POST /api/activity/delivery/confirm`. Until then, a confirmed
address the user had before keeps receiving them. An account can have at most `ConfirmationEmailsPerDay` codes sent a
day, so that the server cannot be used to fill a stranger's mailbox. A user never gives an address: digests
go to `Activity:NtfyServer` followed by the topic, a setting the administration screen cannot change, and e-mails go
through the administrator's mail server of `Notifications:Email`. Every `DeliveryInterval`, one digest per user and
channel lists the undelivered entries (at most `DigestMaximumEntries`, the rest counted in a last line) in the
account's language, through the server texts of ADR 0031, then marks them delivered. As with the alerts, a digest one
channel took is not sent again. One no channel took is tried at the next round, until every chosen channel has failed
`MaximumDeliveryAttempts` times in a row: its entries are then given up and the journal says so once. Each round serves
at most `UsersPerRound` accounts, those waiting longest first, `DeliveryParallelism` at a time, each send bounded by
`Notifications:SendTimeout`, so one account's slow channel does not hold up the others. A channel sends an account at
most `DigestsPerDay` digests a day, and entries past it wait for the next day. The counts live in an
`ActivityChannelStates` table, one row per account and channel. Entries of users who chose no channel, or whose channel the server cannot use, are marked delivered
without a send: a digest covers only what happened since the previous one, never a backlog from before the choice.

## Alternatives Considered

### Let users give an ntfy address
- **Pros**: users could use any ntfy server, including their own.
- **Cons**: the server would post to any address a user types, on the inside of the network: a request forgery tool.
  The topic alone, on a server the administrator chose, keeps the destinations under the administrator's control.

### Send each event as it happens
- **Pros**: no delay.
- **Cons**: a folder of 200 photos would send 200 messages. A digest every few minutes, with grouped entries, sends one.

### Reuse the administrator's alert channels as they are
- **Pros**: no new code for sending.
- **Cons**: their interface sends one alert to fixed recipients. The digests have one recipient per send, so they have
  their own senders. The SMTP exchange itself moved to `SmtpSubmitter`, behind `IMailSubmitter`, which both use.

### Use an e-mail address without confirming it
- **Pros**: one step less for the user.
- **Cons**: an account could send digests, with folder and people names, to any mailbox. The code proves the user reads
  the mailbox before anything else is sent there.

## Consequences

### Positive
- Users learn what happened in their shares without looking, in the interface and, if they wish, on their phone.
- No address a user types is ever contacted by the server, except an e-mail address: first with one code, and with
  digests only once that code is typed back.

### Negative
- Folder names and display names leave the server in the digests. On a public ntfy server, anyone who knows a topic
  reads it. A minimum length and a **Generate** button for a random topic make guessing one impractical, and the
  interface and the administrator's guide say so.
- A `shared` entry stays in the feed after the grant is taken back. The recipient already knew the folder's name, and
  the entry gives no access to it.
- A six-digit code stored as a hash can be found again from the hash by anyone who reads the database. Such a reader
  already holds everything the code protects, and the code expires.

### Risks
- A busy or slow database while an upload or a drop finishes loses its entry, logged as a warning, rather than failing a
  change that already went through.
