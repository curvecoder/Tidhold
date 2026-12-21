# ADR-0013: Moving a user's home between storage locations

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Administrators add disks over time (ADR 0008) and must be able to move a user's files to another one from the interface,
with any amount of data, without losing a file when the server restarts, a disk fills up or a copy is damaged. A home is a
location and a relative folder (`UserHome`), and shares and public links name paths relative to the home, so a move changes
one row once the files are in place. The two locations are usually on different disks, so a rename is not possible.

## Decision

- **A persisted job.** An administrator asks for a move (`POST /api/admin/users/{id}/home/move` with the target location).
  It is stored in a `HomeMove` row (state, target, progress, error) and run by a background worker, one move at a time. The
  worker sleeps until a move is asked for, since only this process queues moves. The administration lists moves with their
  progress and can cancel one that has not switched yet. A filtered unique index allows one running move per user.
- **Read-only during the move.** From the moment the move is queued until it ends, the access point (`FileAccessPolicy`)
  refuses writes to the home and its shares with a dedicated refusal (HTTP 423). Reading and downloading keep working from
  the old copy. Every write also holds a lease on the owner's home until its response ends. Before copying, the worker
  blocks new leases and waits for the running ones, so an upload authorised just before the move publishes its file before
  the copy starts.
- **Copy, verify, copy what changed.** The worker checks that the target keeps `Tidhold:Storage:MinimumFreeSpaceMegabytes`
  free once the home is copied, then copies every file into
  `.moves/<move id>` in the target location, writing each first to a temporary file in `.moves/<move id>.parts` (outside the
  copied tree, so no temporary name meets a user's file) and checking its SHA-256 against the source.
  It then lists the source again: a write that started before the move (an upload already running) may have changed it, so
  changed or new files are copied again, up to a configured number of passes. A link or an unreadable entry in the source
  stops the move with an error that names it. Links are checked on the home folder itself, on the folders the move creates
  or renames in both locations, and again on each file once it is open.
- **One switch.** The copy is renamed to its final folder (`homes/<user id>`, same disk), then the `UserHome` row is updated
  to the target location. The old home is renamed into `.moved/<move id>` in its location, on the same disk, and kept until
  an administrator removes it from the moves list. Returning to it is a move back.
- **Locations.** A location named by a running move cannot be removed. Removing a location removes the history of the moves
  from or to it.
- **Restart.** A move found in progress at start is restarted from the beginning: its partial copy is removed first, and so is
  a copy already renamed to its final folder when the database had not recorded the switch. A move that had switched is
  finished (the old home set aside) rather than repeated. A database error during the switch puts the copy back and fails
  the move, leaving the home where it was.

## Alternatives Considered

### Copy while the home stays writable, then a short lock
- **Pros**: users are not limited during a long copy.
- **Cons**: every write path would have to record changes for a final catch-up. A delete during the copy is hard to replay.
- **Why not**: a move is rare and planned by an administrator. Read-only for its duration is simple and safe. The second pass
  only covers writes that were already running.

### Move the files on the request
- **Pros**: no job table.
- **Cons**: hundreds of gigabytes cannot be copied within a request. A restart loses all progress and state.
- **Why not**: the move must survive a restart and report progress.

### Delete the old home at once
- **Pros**: frees the space immediately.
- **Cons**: a copy problem found later could not be undone.
- **Why not**: the old copy is the way back. The administrator removes it when satisfied.

## Consequences

### Positive
- Moves of any size, with progress, cancellation and a way back.
- Shares, public links and previews keep working, since they name paths relative to the home.

### Negative
- The home is read-only for the whole copy.
- The old copy uses space until it is removed.

### Risks
- A disk that lies about written data is not detected beyond the SHA-256 read-back of each file.
- A long upload running when the move is asked for delays the copy until it ends. The move shows as copying without
  progress meanwhile, and the administrator can cancel it.
- Two names that differ only by case collide on a target disk that ignores case (exFAT, some SMB shares). The copy does not
  detect it. Such disks are not suited to storage locations.
- Someone who can write in the location folders on the server can still race the link checks. That access already exceeds
  what Tidhold protects against.
