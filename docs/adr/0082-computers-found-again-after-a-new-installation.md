# ADR-0082: Computers found again after a new installation

**Date**: 2027-01-01
**Status**: accepted
**Deciders**: the maintainer

## Context

The linked folders, the exclusions and the settings are only on their computer. After a new installation the user had to
link each folder again. A copy of the configuration folder does not help: a link only works with its state, which must not
be copied. The application refuses to synchronise that folder, since an old version could replace the one in use.

## Decision

The application writes its linked folders, exclusions and window settings on the server, for its account, after each change
and at each exchange of the exclusions. The sign-in page offers them. Each folder the user keeps is linked as a new one.

- One line for each computer, under a random number. The server checks that the content is a JSON object of a limited size,
  and does not read it: it need not know each setting of the client.
- The app password is never in it. A test reads what is sent.
- An app password limited to one folder is answered 404. The content names other folders.
- A restored link compares both sides, deletes nothing and keeps both versions of a file that differs.
- A restored computer takes a new number. Its former line stays for the time of the exclusions: written over, a folder the
  user left aside that day would be lost for good.
- Disconnecting keeps the line too, as many do so just before they install the system anew. The user can delete it from the
  sign-in page, and switching the setting off deletes it.
- Only the settings of the window are kept. Those of the file alone belong to one computer. The limits of deletions are
  shown before they are taken: a server must not loosen them unseen.
- A path of another system is not used. It would be taken for one below the current folder.
- The account, its password and what to keep are read together. Read again for the request, they could be those of another
  account the user had just signed in to.
- The main link is restored as the main one, and first. Added like the others, it would refuse a folder below it.
- A folder that is not linked, by choice or by failure, is left out of the folders that hold its place. On the former
  computer it had its own link, and nothing in the saved exclusions tells it.
- The settings are written at once, before a linked folder runs, also when the user gives up half way.
- A folder that cannot be linked does not stop the others, and the page stays until the user has read why.

## Alternatives Considered

### Alternative 1: a file in the user's files
- **Pros**: no table, visible to the user.
- **Cons**: it would be synchronised, edited and deleted like any file, and seen by whoever shares the top folder.
- **Why not**: a file that changes the configuration of a computer must not be a file others can write.

### Alternative 2: the state of each link kept too
- **Pros**: no comparison after a new installation.
- **Cons**: large, and wrong as soon as a file changed since: files would be taken for deleted.
- **Why not**: it puts files at risk to save one comparison.

## Consequences

### Positive
- A new installation takes one page instead of one form for each folder.
- The folders of a computer can be used to prepare another one.

### Negative
- The server knows where the folders are on each computer. Its administrator can read it in the database.
- A computer restored several times appears several times until the older lines expire.
