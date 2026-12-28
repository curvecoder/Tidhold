# ADR-0063: Choices for pending deletions, and a main folder that goes with one folder

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

A round that would delete many files stops and asks (ADR 0059). The only answer was to delete them on the other side too. A
user who had deleted a folder of 60 000 entries in Tidhold, and wanted to keep it on the computer, had no way to say so. The
folder was no longer in the list of what can be left out either, and the synchronisation stayed stopped.

The main folder follows all the files the app password opens (ADR 0061). Each folder created in Tidhold is then downloaded
into it, unless the user leaves it out each time.

## Decision

**A pending deletion has three answers**, in the window and in `tidhold-sync`.

- **Delete too**: as before.
- **Keep without synchronising**: what the other side lost is left out, as if the user had unticked it. The files stay where
  they are.
- **Put back**: the agreement on these entries is forgotten. The next round takes them for new ones, and sends or downloads
  them again.

An answer holds for the number of deletions it was given for. When there are more by then, nothing is done and the question
is asked again, whatever the answer was. The user is told which folders are concerned, and which side lost them.

What is left out is the highest folder the other side lost, not each file, so that the list stays short. Above
`MaximumPlacesLeftOut` places, a folder emptied on that side stands for what it held. If there are still too many, or when a file followed alone is concerned, this answer is not offered: the list would no
longer be readable, or the link would be about nothing.

**The main folder may go with one folder of Tidhold**, as an added one does. By default it still follows everything.

- The paths of the added folders are told from the top of Tidhold, and those left out from the folder of the link. They are
  translated from one to the other each time.
- An added folder may lie below the folder of the main one, which leaves it out, or beside it. It may not hold it.
- What is left out keeps its paths when the link goes with another folder, as for an added one. The files of the computer
  the user kept private would otherwise be sent.
- The main link then no longer knows the rest of Tidhold. To choose a folder, the client lists it with a WebDAV `PROPFIND`
  of depth 1, which every server version answers.

**A linked folder of the computer may be inside another one.** The outer link leaves out what the inner one takes, worked
out from the links that exist each time one opens. It goes on leaving it out after the inner link is removed: a password
database followed alone must not be sent by the folder around it. Only the very same folder is refused, because each link
keeps its marks there. This replaces the refusal of ADR 0061.

**A changed link leaves out what the others took from it.** Its folder may still hold old copies, which would be sent to the
new place as new files. The user can select them again later.

**Only the difference is saved.** A page that stays open saves what the user selected and cleared, not a whole list: a round
may have left out more in the meantime.

**An answer goes with what was shown.** In the window, it carries the places and the side that lost them. Other deletions,
even as many, are asked about again. On the command line, only the number is known.

**Any folder may be removed, the first one too.** The main link then keeps the account and the password without a folder,
because the others were added to it. A new folder may then follow all the files and become the main one. The last folder cannot be removed alone: the account goes with it. A version before
this one cannot read such a link.

**What is left out is chosen before the first round**, from the files of both sides. The list showed only what Tidhold
held, so a private folder could not be left out before it was sent.

## Alternatives Considered

### Only close the message
- **Pros**: nothing to choose.
- **Cons**: the next round finds the same deletions and asks again.
- **Why not**: the difference between both sides has to be settled one way or the other.

### One answer for each folder
- **Pros**: finer.
- **Cons**: many rows, and the rest still waits after each answer.
- **Why not**: what is left out can be changed afterwards, folder by folder.

### Leave new folders of Tidhold out by default
- **Pros**: nothing arrives without being asked for.
- **Cons**: a user with one computer and one phone would not find new files on the computer.
- **Why not**: following one folder says the same thing once.

## Consequences

### Positive
- A deletion made on one side only no longer blocks the synchronisation.
- `D:\\Work` can go with `Work` without a second link.

### Negative
- Choosing a folder of Tidhold needs the server to answer.
- Adding or changing a folder pauses those that have to leave something else out for a moment (ADR 0061).

- An answer given during a round is applied by the next one. Until that round is over, the page shows the answer at work in
  the place of the buttons, with the number of deletions made (added on 2026-12-28).

### Risks
- A folder kept without being synchronised has no copy in Tidhold any more. The guide says so.
