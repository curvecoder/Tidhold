# Chat

[← Activity](12-activity.md) · [User guide](../user-guide.md) · [Your account →](14-account.md) · [Version française](13-chat.fr.md)

![The chat screen with numbered markers](../images/screens/chat-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **New conversation** | Opens the list of people you can write to. Tick one person for a conversation between the two of you, or several people and groups for a group conversation. A name is optional. |
| <kbd>2</kbd> | **People** | The people you can write to, with their presence. Type in **Filter by name** to find someone. |
| <kbd>3</kbd> | A conversation | Opens it. The number of unread messages shows next to it. |
| <kbd>4</kbd> | **Members** | The other members of the conversation and their presence. The person who started a group conversation sees a button to remove each one. |
| <kbd>5</kbd> | **Invite** | Adds people or a whole group to a group conversation. They see everything written before. |
| <kbd>6</kbd> | **Hide** | Takes the conversation off your list and puts it under **Hidden conversations**. You stay in it: its next message brings it back, with everything written before. **Show again** brings it back at once. |
| <kbd>7</kbd> | **Leave** | Leaves a group conversation. The others see that you left, and you no longer receive its messages. |
| <kbd>8</kbd> | A notice | Tells everyone who left, came back, was invited or was removed, and by whom. |
| <kbd>9</kbd> | **Message** | Type here. <kbd>Enter</kbd> sends, <kbd>Shift</kbd>+<kbd>Enter</kbd> starts a new line. |
| <kbd>10</kbd> | **Send** | Sends the message. |

## Group conversations

- **Leave** asks for confirmation first. The conversation then moves to **Left conversations**, under your list. Select
  **Come back** there if you left by mistake. You find every message again, including those written while you were away.
- Only the person who started a group conversation can remove someone, and only they can invite that person back.
  Inviting a whole group leaves out its members who were removed. Nobody can remove the one who started it, and while
  they are out of the conversation nobody can remove anyone or bring back someone who was removed.
- **Come back** stays possible only while you can still write to at least one member. The administrator may have
  changed who appears in the list since you left.
- A conversation between two people cannot be left, and nobody can be invited into it. Hide it instead, or start a group
  conversation with everyone.

## Presence

A dot and a word next to each name tell whether the person is **online**, **away** or **offline**. A person is online
while a Tidhold page of theirs is open and visible, and away for up to 15 minutes after. Someone who chose to hide their
presence on their [account page](14-account.md) shows no state. You see the presence only of the people you can write to.

## Programs in the chat

A name marked **Service** is a program, such as Home Assistant, that an administrator added. It shows no presence. Start
a conversation with it, or add it to a group conversation, to receive its messages there: it writes only where someone
brought it. It cannot start a conversation or invite anyone, and the person who started a group conversation can remove
it like any member. See [Service accounts](16-admin-users.md#service-accounts).

## Notes

- New messages arrive without reloading the page. The **Chat** entry of the side bar shows how many are unread.
- The administrator decides who appears in the list: every account, or only the people who share a group with you.
  Disabled accounts never appear.
- A message holds at most 4,000 characters, and a conversation at most 50 people. See
  [Chat](../configuration.md#chat) in the configuration reference.
- Nobody can delete a message or a conversation, not even its author. Messages are kept until the administrator sets a
  retention, after which the server deletes the older ones. See `Tidhold:Chat:RetentionDays` in
  [Chat](../configuration.md#chat).
- The chat is shown only while the administrator keeps it on.

---

[← Activity](12-activity.md) · [User guide](../user-guide.md) · [Your account →](14-account.md)
