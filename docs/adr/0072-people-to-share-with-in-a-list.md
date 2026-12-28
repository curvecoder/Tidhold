# ADR-0072: People to share with, in a list

**Date**: 2026-12-28
**Status**: accepted
**Deciders**: maintainer

## Context

Sharing a file, a folder, a calendar or an address book started with a search: the user had to type a name before seeing anyone (ADR 0009). The full list was refused then, to keep the accounts of an instance private. Since ADR 0038, discussions show a list of people to tick, and the administrator chooses who is in it with `Tidhold:Chat:Directory`. The search therefore hid nothing any more, and only cost time.

The panel also opened empty for several seconds. Opening it asks for the share, and that request waited for the lock of the home, which deletions sent by a computer hold one after the other.

## Decision

`GET /api/directory/people` lists the people and the groups to share with. It follows the rule of discussions, `Tidhold:Chat:Directory` and `Tidhold:Chat:MaximumListedPeople`, without the accounts of programs. Where discussions are off, it lists only people who share a group with the reader, since nobody saw the other names before.

The owner of a share is not offered to those who manage it, so the summary of a share now names its owner by id. When several people are ticked, each is asked for in turn: a refusal is shown with the name, and does not stop the others.

The search stays for the people the list leaves out. The interface offers it only when the list says it is not complete.

A share that exists already is answered before the lock of the home is asked for. Creating one still waits for its turn. The panel shows the name at once and says what it waits for.

## Alternatives Considered

### A setting of its own for sharing
- **Pros**: sharing and discussions could follow different rules.
- **Cons**: two settings that decide who sees whose name, and the wider one always wins.
- **Why not**: one rule is easier to understand and to check.

### Suggestions while typing
- **Pros**: no new route.
- **Cons**: still needs a first letter, and sends a request per key.
- **Why not**: it does not show who is there.

## Consequences

### Positive
- Several people get access in one go, with the same list in files, calendars, contacts and discussions.

### Negative
- On an instance with `Everyone`, turning discussions off shortens the list of sharing too.

### Risks
- A share may be removed between the early answer and the request that reads it. The panel then says that the share cannot be opened, as it did before.
