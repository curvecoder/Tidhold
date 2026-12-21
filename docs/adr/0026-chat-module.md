# ADR-0026: Chat module over server-sent events, in the same process

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

The roadmap plans a chat between the accounts of one server, as the first optional module (ADR 0002). Messages must
reach the other members' open pages within a second, through Nginx Proxy Manager, on a server with little memory. The
interface is a Svelte application under a strict Content Security Policy. Sending requests already carry the
anti-forgery token and pass the per-account rate limit (ADR 0024).

## Decision

Messages are sent and read over the REST API under `/api/chat`. New messages reach the pages through one stream of
server-sent events per open page (`GET /api/chat/events`), fed from memory by the process that saved them. A
conversation has members. One that someone is not in answers 404 to them. A conversation between two people is unique.
A group adds its active members when the conversation is created, and only a member of the group can use it, as in the
directory search (ADR 0009). An open stream checks the session again every `SessionValidationInterval`, as the cookie
check does for each request, and ends at once when the account is disabled or the session was ended elsewhere. The server
also closes each stream after `StreamLifetime`, and the page opens a new one. When the module is switched off, no route is mapped and the sign-in state does not list it.

## Alternatives Considered

### Alternative 1: SignalR
- **Pros**: two-way, falls back to long polling, groups and reconnection built in.
- **Cons**: a client library of about 50 kB in the interface, a protocol negotiation and a WebSocket upgrade to configure in the proxy, more memory per connection.
- **Why not**: messages only flow from the server to the page. Sending is a normal request that already has the anti-forgery check and the rate limit. Server-sent events need nothing in the browser or the proxy.

### Alternative 2: Polling every few seconds
- **Pros**: nothing to keep open.
- **Cons**: a request per page every few seconds even when nobody writes, and a delay before each message.
- **Why not**: the delay is visible in a conversation, and the requests count against the rate limit.

### Alternative 3: Encrypt messages end to end
- **Pros**: the server could not read them.
- **Cons**: keys to create, back up and share between devices. Groups whose members change. No search.
- **Why not**: the server is the user's own, as for the files (ADR 0022 keeps encryption to the disk).

## Consequences

### Positive
- No client library, no proxy option: nginx is told by the `X-Accel-Buffering: no` header not to hold the stream.
- A message reaches the open pages as soon as it is saved, with a few kilobytes of memory per open page.

### Negative
- Streams live in one process: a second server process would not see the other's messages. Tidhold runs one process by design.
- Each open page holds a connection. `MaximumStreamsPerUser` bounds them per account. Over HTTP/1.1 a browser opens at most six
  connections per site, so many tabs can stall the other requests: the proxy keeps HTTP/2 on, and a refused stream is opened
  again by the page after a growing delay instead of never.

### Risks
- A page that reads slowly could fill memory: each stream keeps at most `StreamBufferSize` messages, drops the oldest, and the page reloads the conversation when it reconnects.
- A deleted account leaves its messages with no author, so the others keep the history. The account disappears from the members.
