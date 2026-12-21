# ADR 0038: People one can write to, presence, and the states of a group membership

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

The chat (ADR 0026) asked for a name and searched the accounts, so a person had to know whom to look for, and nothing
told them whether the other one was there. ADR 0036 replaced leaving with hiding, which suits a conversation between two
people but not a group: someone who no longer wants to follow a group discussion kept it forever, and nobody could take
out a member who did not belong there. New people could only join by starting a new conversation.

The family asked for the list of the people one can write to, a presence they can hide, leaving a group with a notice
to the others and coming back after a mistake, removal reserved to the person who started the conversation, and
invitations.

## Decision

- **Directory**: `GET /api/chat/people` returns the people the caller can write to, as id, display name and presence,
  never an e-mail address, with the caller's own groups. `Tidhold:Chat:Directory` decides who appears: `Everyone`, the
  default, lists every active account. `SharedGroups` lists only the people who share at least one group with the
  caller. Disabled and deleted accounts never appear. The list stops at `MaximumListedPeople`. Creating a conversation
  or inviting someone outside the directory is refused with `400`, whatever the client sends. The setting is
  sensitive (ADR 0037), since `Everyone` makes every name known to every account.
- **Presence**: a visible page posts `POST /api/chat/heartbeat` every `PresenceHeartbeatInterval`, an interval the
  server returns, and stops while the page is hidden. The server keeps the last time per account in memory. A person is
  online within `PresenceOnlineWindow`, away within `PresenceAwayWindow`, and offline after it or when never seen. The
  state is computed when it is read, so no timer runs. Presence is shown only to the people in the viewer's directory,
  in the list and in the members of a conversation. A member outside it shows no state. Each account can hide its own
  presence (`HidesPresence`, `PUT /api/chat/presence`): others then see no state at all. Hiding does not stop the
  person from seeing the others.
- **Group conversation**: a conversation without a direct key, which means one created with a name, with several people
  or with a group. A conversation between two people stays one, and only offers Hide (ADR 0036).
- **Membership states**: a membership is `Active`, `Left` or `Removed`. The row is kept with `LeftAt`, so that the
  person can come back and the notices keep a name. Only active members read, write, hide, invite or receive events.
  For anyone else every route of the conversation answers `404`, like a conversation that does not exist, so a former
  member cannot tell whether it still exists.
  - **Leave** (`POST .../leave`) is offered only in a group conversation, and is confirmed first. The conversation
    moves to the caller's "Left conversations" (`GET /api/chat/conversations/left`).
  - **Rejoin** (`POST .../rejoin`) brings back a member who left, never one who was removed, and only while at least
    one active member is still in their directory, since the setting may have changed since they left. Otherwise it
    answers `404`. They see the whole history, including what was written while they were away: the family shares one record, and hiding part of it
    would be the only case where a member sees less than the others.
  - **Remove** (`POST .../members/{userId}/remove`) is reserved to the creator, recorded in `Conversation.CreatorId`,
    and answers `403` to any other member. The creator cannot remove themself, they leave instead. The right does not
    pass to anyone: while the creator is not an active member, nobody removes anyone. Passing it on would let the
    earliest member take a power the family gave to someone else, and a family can always start a new conversation.
    Conversations started before this decision have no creator, so nobody can remove a member from them.
  - **Invite** (`POST .../members`) is open to every active member, only in a group conversation, with people and
    groups from the directory. A group is expanded into its active members at that moment, and later changes to the
    group do not reach the conversation. Any member can bring back a person who left. A person who was removed comes
    back only when the creator names them: another member naming them gets `403`, and inviting a group leaves its
    removed members out without saying so, since banning stays the creator's decision. New members see the whole
    history, and what was written before counts as read.
- **One change at a time**: leaving, coming back, a removal and an invitation each read the conversation and change it
  in one SQLite write transaction, opened with `BEGIN IMMEDIATE` as in ADR 0036. Two changes at the same moment run one
  after the other, and the second sees what the first did: a rejoin cannot undo a removal committed a moment before,
  the same person invited twice is added once, and two invitations cannot pass `MaximumMembers` together. The notices
  reach the open pages only once the change is committed.
- **Notices**: leaving, coming back, a removal and an invitation each post a message of their own kind (`left`,
  `rejoined`, `removed`, `invited`) with an author and, for the last two, a subject. No text is stored: each page
  writes the sentence in its reader's language from the two names. Notices count as unread and bring back a hidden
  conversation like any message. The person who left or was removed also receives the event, so that their other open
  pages drop the conversation.

## Alternatives Considered

### Keep typing a name
- **Pros**: nothing to change, and no account is listed to people who do not search for it.
- **Cons**: one has to know the exact name, and nothing shows whether the person is there.
- **Why not**: the family asked for the list. The `SharedGroups` setting covers the instance where accounts should not
  see each other.

### Presence from every authenticated request
- **Pros**: no new route.
- **Cons**: a tab left open on the files screen makes no request and would show its owner offline, while automatic
  requests, such as a WebDAV client syncing at night, would show them online.
- **Why not**: a heartbeat from a visible page is the closest signal to "the person is in front of Tidhold", and costs
  one small request a minute per open tab.

### The right to remove passes to the earliest member
- **Pros**: a group whose creator left can still remove someone.
- **Cons**: the right goes to someone the creator did not choose, and is lost again as soon as that person leaves.
- **Why not**: the family's rule names the initiator only, and starting a new conversation is always possible.

### Members who rejoin see only what was written while they were there
- **Pros**: matches what someone who left might expect.
- **Cons**: needs a range of hidden messages per member, and makes the history differ from one member to the other.
- **Why not**: a family conversation has nothing to hide from one of its members, and coming back after a mistake
  should give the conversation back as it was.

## Consequences

### Positive

- Starting a conversation is a matter of ticking names, and the presence tells whether an answer can be expected.
- A group conversation can be left and found again, and grows without starting over.
- The administrator decides how far each account sees the others.

### Negative

- Presence resets when the server restarts, and someone who signs out still shows online, then away, until the windows
  pass.
- Conversations started before this decision can never have a member removed.

### Risks

- With `Everyone`, any account learns the names of all the others. The setting is sensitive, so loosening it from the
  interface asks for a new confirmation and is reported to the other administrators.
