# ADR-0047: Public links page and a link's expiry moved after creation

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

The links of an account were listed in a table of the **Shared** screen, and only those that still worked. An expired link
vanished from the interface although it stayed in the database until its owner made another link. An owner who wanted a link
to last longer had to make a new one and send the new address again. ADR 0010 fixed the expiry at creation.

## Decision

- A **Public links** item of the side bar opens a page with every link of the account, share links and drop links, expired
  ones included until the server removes them. The links table leaves the **Shared** screen, which points to the new page.
- The page reads `GET /api/links/overview`, a cookie-only route. Expired links have no bound of their own, so the answer holds
  at most `PublicLinks:MaximumListedLinks` links, those that expire last. Every working link expires after every expired one,
  so a cut never hides a working link. The answer says when links were left out. `GET /api/links`, part of `/api/v1`, keeps
  its meaning: the links that still work.
- `PUT /api/links/{id}/expiry` moves the expiry of one link of the caller, an expired one included. It applies the rule of a
  new link: in the future and within `PublicLinks:MaximumLifetime` from now. A link of another account answers the same 404
  as an unknown id. Opening an expired link again is refused when the account already has `MaximumLinksPerUser` working links.
  A link whose file or folder is gone from the disk is refused with 409. The expiry notice (ADR 0034) is sent again before the
  new expiry.
- The address of a link is still shown once, at creation (ADR 0010). The page cannot copy it again and says so.

### Background cleanup (T46)

Expired links were first deleted only when their owner made a new link, so an account that stopped making links kept
them forever. A background service now deletes, every `PublicLinks:ExpiredLinkCleanupInterval` (one hour), the share
and drop links expired for longer than `PublicLinks:ExpiredLinkRetention` (30 days), at most
`PublicLinks:ExpiredLinkCleanupBatchSize` (500) per statement. The retention is the time the owner has to extend an
expired link from the page. Making a link no longer deletes anything: one rule decides when an expired link goes. Expired
links do not count against `MaximumLinksPerUser`. Only the link row is deleted. A share link holds no file of its own,
and the files received through a drop link stay in the owner's folder. Shortening the retention deletes links at the
next pass, so the setting is sensitive (ADR 0037).

## Alternatives Considered

### Keep the token protected by Data Protection so the page can copy the address
- **Pros**: the owner copies an address again at any time.
- **Cons**: the keys and the database are often in the same backup, and a copy of both would open every link.
- **Why not**: ADR 0010 chose that a copy of the database opens nothing. Making a new link stays cheap.

### List expired links through `GET /api/links`
- **Pros**: one route.
- **Cons**: changes what the stable API returns to API token holders.
- **Why not**: `/api/v1` changes only by addition (ADR 0041).

## Consequences

### Positive
- One place to see, extend and delete every link, with the expired ones still visible.
- Expired links no longer pile up in the database: the page and its list stay bounded by the retention.
- A link sent to many people can last longer without sending a new address.

### Negative
- A link lives longer than its creator first chose. The longest lifetime still bounds it from the day it is extended.

### Risks
- Extending a link keeps an exposed folder public for longer. Only its owner can do it, from a signed-in session.
