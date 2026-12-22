# ADR-0048: Calendars and address books in the trash, and a page for plain HTTP

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Deleting a calendar or an address book from the interface removed it at once with all its events or contacts (ADR 0045),
while a deleted file waits in the trash for 30 days (ADR 0019). One wrong click lost a family's agenda for good.

Opening the server straight on its port, such as `http://192.168.1.20:5000/`, showed the interface and then the bare error
"An error occurred while processing your request". The session and anti-forgery cookies are sent over HTTPS only
(`SecurePolicy Always`), and a request that does not come from a declared proxy keeps the scheme it arrived with, plain
HTTP. ASP.NET Core then refuses to issue the anti-forgery token, which answers 500. Nothing told the person why, nor the
administrator that the proxy was not declared.

## Decision

**A deleted collection stays in the database, marked.** `PimCollection.DeletedAt` holds the time of the deletion. Every
query that lists, opens or shares collections leaves out the marked ones: the homes of CalDAV and CardDAV, the address of the
collection and of its objects (`404`), reports, the account's list, renaming, grants and the count of collections an account
holds. The objects, their removals and the grants stay as they are. The deletion also clears `IsDefault`, so that an account
left without a calendar gets a new one at its next use, as before. Collections are still deleted from the interface only.
`DELETE` on a collection over CalDAV keeps answering `403`.

**The trash lists them with the files.** `/api/trash` merges the files and the collections, newest first, each with a
`kind` (`file`, `folder`, `calendar`, `addressbook`) and, for a collection, the number of its objects in `count` and their
bytes in `size`. Restore, delete for good, empty and the purge take a collection id as they take a file entry id, under the
same rules: only the owner, the retention `Tidhold:Trash:RetentionDays`, the batch `Tidhold:Trash:PurgeBatchSize`. No setting
is added.

**A restore brings everything back.** The collection comes back with its objects and its grants, so shares work again. If its
name is now taken by another collection of the same kind, it takes the first free name with " (2)", " (3)"… as a file does.
An account already at `MaximumCollectionsPerAccount` is answered `409`. The restore raises the revision of the collection
and moves its pruned revision there, and forgets its removals: every sync token given before is then refused with
`valid-sync-token`, and a client that knew the collection reads it whole again, as RFC 6578 expects after a collection
left its home and came back.

**Bytes still count.** The quota already summed the objects of every collection of the account, so a collection in the
trash keeps counting, as a file in the trash does. A delete for good drops the cached usage, as for files.

**Plain HTTP answers a page that says what to do.** A middleware placed after the rate limits and before the interface files
answers `400` when the request is not HTTPS once the forwarded headers are applied and it needs the cookies:

- a page a browser opens (`GET` or `HEAD` that accepts `text/html`), outside `/api` and `/health`: an HTML page, in the
  language of `Accept-Language` from the server's translation files, built by the renderer of the public link pages, with no
  script and no inline style;
- a write of the API, or the route that hands out the anti-forgery token, from a caller without an API token: a
  `problem+json` with the same text.

The text tells the person to open the HTTPS address, and the administrator, if the request comes from the proxy itself, to
declare the proxy in `Tidhold:ReverseProxy:KnownProxies` and to make it send `X-Forwarded-Proto`. It never lists the declared
proxies nor any path. The health routes, the interface's files, WebDAV and CalDAV, the public link downloads, the API with a
token, and the API without a session still answer as before: tidholdctl checks `/health/ready`, `/` without `text/html`
and `/api/account/security` expecting `401` on the server's own address, and monitoring reads `/health/live`.

**Why 400.** `400 Bad Request` is what nginx answers to a plain HTTP request sent to an HTTPS port, and browsers show its
body as they show any page. `421 Misdirected Request` means that the connection reached a server that does not serve that
authority, and RFC 9110 lets a client retry it on another connection, which would only repeat the same request. `403`
would read as a missing right, and `426 Upgrade Required` asks for a protocol upgrade on the same connection, which HTTPS is not.

## Alternatives Considered

### Collections as rows of `TrashItems`

- **Pros**: one table for the whole trash.
- **Cons**: a trash entry holds a storage location and a path, which a collection has not. The objects would have to move
  to another table and back, or the row would only point at the collection anyway.
- **Why not**: a mark on the collection keeps the objects, removals and grants where they are, and the restore is one update.

### An EF Core global query filter

- **Pros**: no query could forget the mark.
- **Cons**: the quota, the trash and the purge need the marked collections. EF Core warns about a filter on the required
  side of the relations of objects, removals and grants, and a filter hides which queries see what.
- **Why not**: the queries on collections are few and in one module. Each names the mark, and the tests check every way in.

### Refusing every plain HTTP request

- **Pros**: no password would ever cross the network in clear, WebDAV included.
- **Cons**: tidholdctl and monitoring check the server on its own plain address, and some setups run WebDAV clients on the
  local network on purpose.
- **Why not**: this lot replaces an error that people meet in a browser. Refusing WebDAV in clear is a separate decision.

## Consequences

### Positive

- A deleted calendar or address book can be restored for the retention period, with its events or contacts and its shares.
- A server opened in plain HTTP says what is wrong and how to fix it, in the reader's language.

### Negative

- A collection in the trash takes room in the database and in the quota until it expires or the trash is emptied.
- Clients that synced a restored collection download it whole again.
- A collection restored after the account's default one was made again comes back with a number, such as "Calendar (2)".

### Risks

- A new query on `PimCollections` that forgets `DeletedAt == null` would show a collection of the trash. The tests of
  `CalendarTrashTests` cover the homes, the addresses, reports, the list, sharing and management.
- A browser that does not send `text/html` in `Accept` on a navigation would still get the interface and the old error. Every
  current browser sends it.
