# ADR-0080: Exclusions known to the other computers

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: the maintainer

## Context

What a link leaves out is only written on its computer. A second computer linked to the same folder sent all that the first
one left out, and the user had to type the same filters again.

## Decision

Each computer writes the exclusions and filters of a link on the server, for its account and that folder. A computer that
links the same folder is offered those of the others before its first comparison, and the user takes all, some or none. A
later change made elsewhere is told with a button. It is only applied alone when the user ticked "Keep the same exclusions
on my computers", which is off at first: then the latest change wins, among the computers where it is ticked. A computer that joins them adds its own list to theirs. The
others go on with their own list, so a laptop with a small disk imposes nothing on a desktop.

- One line for each link, under a random identifier and the name of the computer. It holds names of files, and only the
  account that wrote it can read it, even in a share.
- The number of lines and their size are limited by settings. A line goes with its link, with its account, and after a time
  without a word from its computer.
- Only the application exchanges them. The command line leaves out what it is told to.
- An older server does not know the route. The client then offers nothing, and tells nothing.
- Leaving out more deletes nothing on either side, whoever decided it.
- A computer that takes the list of another one tells it with the date of that change, not its own. Told late, after a lost
  connection, it cannot pass for newer than a change made meanwhile and undo it.
- Joining keeps both lists. Replaced by the common one, the list of the computer would let files come back without a
  question, all of them when the others leave nothing out.
- The list of another computer is only taken if the link is still what it was when the list was read, and is written with its
  origin in one step. A link that goes to another folder of Tidhold forgets what it had in common there.
- The answers of the server are written in the profile under the same lock as the changes of the user. A link removed during
  an exchange would otherwise come back.

- **Added on 2027-01-01.** The page of a folder compares the lists both ways, and says when they are the same. Told only what
  another computer leaves out in addition, the user took a difference for a repeated message. It also gives the date each
  list was last confirmed, and says so when the server cannot tell: silence looked like equality.
- A list taken from another computer goes away when another folder of Tidhold is chosen before the link is made. It would
  otherwise go with a folder it is not about.

## Alternatives Considered

### A hidden file in the synchronised folder
- **Pros**: no change of the server.
- **Cons**: visible to everyone a folder is shared with, and in conflict with itself when two computers change it.
- **Why not**: it would tell others what the user leaves out.

### One list for all computers
- **Why not**: a laptop with a small disk leaves out what the desktop keeps.

## Consequences

### Positive
- The same choices are made once.

### Negative
- One more table, and one request at each opening of a link.

### Risks
- With the box ticked, an exclusion removed on one computer brings the files back on the others. They come from both sides
  and are compared, never deleted.
