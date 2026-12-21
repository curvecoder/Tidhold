# ADR 0036: An active administrator is always kept, and chat messages leave only by retention

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Two gaps showed up once the instance was in use.

An administrator cannot disable, demote or delete their own account, but nothing stopped the last other administrator
from being disabled, demoted or deleted. Two administrators who demote each other at the same moment both pass the access
check, since each still holds the role when the request starts, and the instance is left with no administrator. Getting
one back then means editing the database by hand.

In the chat (ADR 0026), leaving a conversation removed the membership. In a conversation between two people the other one
kept writing, and the person who left never received anything again, without either of them knowing. A family member
who only wanted a tidier list lost the conversation. Members could also decide alone what the others keep, which a family
expects to be the administrator's choice.

## Decision

- **Last administrator**: an active administrator is an account that holds the role and is not disabled. Disabling an
  account, removing its role or deleting it is refused with `409` and a translated message when it is the only active
  administrator. The rule is checked on the target, whoever asks, in addition to the refusal of these actions on oneself.
- **Atomic check**: `LastAdministratorCheck` counts the active administrators inside the SQLite write transaction that
  makes the change. Entity Framework begins it with `BEGIN IMMEDIATE`, which takes the database's write lock at once, so a
  second change waits for the first to be committed and counts without it. A lock in the server process would not cover
  `tidholdctl`, which writes the same file from another process.
- **Hide, not leave**: a member hides a conversation (`POST /api/chat/conversations/{id}/hide`). A flag on the membership
  takes it off that member's list and marks it read. The membership stays, so messages still reach the member, and the
  next message clears the flag for every member. Asking again for a conversation with the same single person also shows
  it again. The route that removed a membership is gone. Leaving, coming back, removing someone and inviting people in a
  group conversation come with T34 (ADR 0038).
- **No deletion by members**: no route deletes a message or a conversation, for its author or anyone else.
- **Retention**: `Tidhold:Chat:RetentionDays`, 0 by default, keeps every message. Above 0, a background pass every
  `RetentionInterval` deletes the messages older than that, `RetentionBatchSize` at a time. The setting is editable from
  the administration, like the other chat settings: the choice is the administrator's, and the user asked to make it from
  the interface. A conversation whose messages all expired stays: its members still hold it, its name and members still
  describe it, and the next message fills it again.

## Alternatives Considered

### A lock in the server process around role changes
- **Pros**: simple, no dependency on how SQLite opens transactions.
- **Cons**: `tidholdctl` and a second server on the same file would not see it.
- **Why not**: the write transaction covers every writer of the file for the same cost.

### An emergency mode that lets the last administrator be removed
- **Pros**: an administrator account taken over could be shut at once.
- **Cons**: a way back to an administrator is needed, which the server cannot give without trusting the console.
- **Why not**: disabling the taken-over account is done by another administrator, and `tidholdctl` on the server already
  covers what needs a console. An emergency mode can come later with that way back.

### Keep leaving, and send the others a notice
- **Pros**: closer to group messaging applications.
- **Cons**: in a conversation between two people, the one who stays writes to nobody.
- **Why not**: hiding covers the wish for a tidier list. Leaving, with a notice and a way back, belongs to group
  conversations and comes with T34 (ADR 0038).

### Delete a conversation once its last message expires
- **Pros**: the list holds only conversations with content.
- **Cons**: members would lose a conversation they did not choose to leave, and a conversation between two people would
  be created again at the next message.
- **Why not**: an empty conversation costs a row and keeps its members together.

## Consequences

### Positive
- The instance cannot be left without an administrator from the interface or the API.
- Hiding a conversation loses nothing, and the other person's messages are not written into the void.
- How long messages stay is one setting, chosen by the administrator.

### Negative
- An administrator who wants to step down must first make someone else an administrator.
- A member cannot remove a message written by mistake.

### Risks
- An administrator session taken over can set a short retention and delete the history. The settings changed in the
  administration are logged, and a backup of the database keeps the messages.
