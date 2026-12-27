# ADR-0065: The checks of `verify.ps1` run on GitHub too

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: maintainer

## Context

Every change went through `verify.ps1` on the maintainer's computer and nowhere else. A pull request had no automatic
answer, and nothing proved that the repository builds and passes its tests on another machine. GitHub runs workflows of
public repositories at no cost.

## Decision

**One workflow, one script.** `.github/workflows/verify.yml` runs `./verify.ps1 -SkipSonar` on Ubuntu for each push to
`main` and each pull request. The steps are written once, in the script, so the two places cannot drift apart. It also
exercises the server on Linux, where it is used.

**The quality gate stays local.** SonarQube runs on the maintainer's network. The script says that it was skipped, and a
green workflow is never enough for a release.

**The workflow can only read.** Its token reads the code and the packages of the shared frameworks. No secret of the
repository is used. The actions are pinned by commit, and Dependabot proposes their updates.

## Alternatives Considered

### SonarQube Cloud
- **Pros**: the quality gate on each pull request.
- **Cons**: an account and a second set of rules beside the local instance.
- **Why not**: two judges may disagree on the same change.

### Steps written in the workflow
- **Pros**: parallel jobs, a faster answer.
- **Cons**: the same steps kept in two places.
- **Why not**: the script is the reference, and half an hour is acceptable for a check nobody waits for.

## Consequences

### Positive
- A contributor sees whether a change passes, without the maintainer's computer.
- A test that only works on Windows is found.

### Negative
- The shared frameworks are public, but GitHub Packages asks for a token even to read them. A contributor still needs one
  to build on their own computer.

### Risks
- The browser tests may be slower on a shared machine. A failure keeps its reports for a week.
