# ADR-0069: Exclusion filters in Tidhold Sync

**Date**: 2026-12-28
**Status**: accepted
**Deciders**: maintainer

## Context

A link leaves out files and folders by their path (ADR 0061), chosen one by one. Folders that programs make again in every project, such as `node_modules` or `.sonarqube`, and files such as `*.tmp` need one rule for all of them. The setting `IgnoredNames` is about every link, does not tell a file from a folder, and is only in the settings file.

A change in a folder that was left out also started a round. A program writing there all day had both sides compared again and again.

## Decision

- A link has filters beside its paths. Each is about files or about folders, never both, and is a name or a path where `*` and `?` stand for characters.
- A name is looked for at any depth. A pattern with a `/` is a path from the top of the linked folder, and `/build` is only about the first level. The case does not count.
- What a filter matches is treated as a cleared entry: it stays on both sides, nothing at or below it is sent, received or deleted, and the folders above it stay.
- What was agreed on for it is forgotten when the filter comes, and again when it goes. Both sides are then compared as new, and nothing is deleted.
- A folder kept out by a filter is not read at all.
- A pattern with a path follows the folders above it when they are renamed, as cleared paths do. The round adds the same choice under the new name, whether or not something matches it then. It knows the folder by the files it holds, since the old name may be used again at once.
- A folder renamed on the computer moves as a whole in Tidhold even when part of what it holds is left out, provided that Tidhold holds none of that part.
- A new link starts with the filters by name of the main one. Taken out of it, its folder would otherwise send what the main one leaves out.
- Once more is left out, by a filter or by a path, the application counts what Tidhold still holds of it and asks whether to put it in the trash there. It never does so by itself: the user may leave files out to have them in Tidhold only. What was left out before the change, what another link synchronises and what others share are not part of it. A folder goes whole only when Tidhold still holds in it exactly what the user was told of. Otherwise its known files go one by one. What changed or came meanwhile stays, and so does everything once the link goes with another folder. A failure or a stop keeps the question, to go on with the rest.
- Changes in what is left out, by a filter or by a path, no longer start a round.

## Alternatives Considered

### The syntax of `.gitignore`
- **Pros**: known by developers, very expressive.
- **Cons**: the last rule wins, `!` takes back, and a slash at the end is what tells a folder.
- **Why not**: it is easy to get wrong, and a wrong rule here sends private files or leaves out wanted ones.

### Regular expressions
- **Pros**: match anything.
- **Cons**: `.tmp` matches `atmp`, and some patterns take very long on some names.
- **Why not**: the same reason, for users who are not developers.

## Consequences

### Positive
- One rule covers every project, also those made later.
- Rounds are shorter when large folders are filtered, and fewer.

### Negative
- Another computer that synchronises the files sent to the trash deletes its copies. The question says so.
- A renamed file or folder that no longer matches is synchronised, and one that now matches is deleted from the other side, into the trash there.
- A version of Tidhold Sync older than 0.15.0 ignores the filters. Going back to one would send what they left out.
