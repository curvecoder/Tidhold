# ADR 0057: Authorization matrix, static analysis, mutation testing and adversarial review

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

The scanners of ADR 0014 and the fuzzing of ADR 0053 find what an outsider can see: headers, injections, parsers that
break. They do not know that a file belongs to one account and not to another, nor that a lock, a quota or a revocation
must hold across two requests. Those flaws are found by reading the code, and they are now found that way by others too,
with language models. T53 adds the tests that cover that ground, with free tools only.

## Decision

Four layers are added.

- **Authorization matrix** (`tests/Tidhold.Server.Tests/Authorization`), run by `verify.ps1`. Every route of the API is
  read from the running server and called with the identifiers and paths of another account, as another signed-in
  account, with an API token, as a reader of a share and without a session. Nothing of the owner may be read or
  changed, and no answer may be a server error. Two more tests check that a token lacking a right is refused on every
  route that needs it, and that a token never reaches a route kept to the interface. A third sends the twelve WebDAV
  methods to the files, shares, calendars and address books of another account. A new route is covered without editing
  the tests.
- **Static analysis** (`scripts/Test-StaticAnalysis.ps1`), run before each release: Semgrep CE in Docker and CodeQL with
  its security-extended queries, both on the C# and the TypeScript. CodeQL follows a real build of the C# projects: without
  one it recognised 63% of the calls (changed on 2026-12-27). A result is fixed or listed with its reason in
  `security/accepted-sast.json`.
- **Mutation testing** of the files that decide access (`stryker-config.json`), run before each release: Stryker.NET
  changes the code of path checks, share and link access and token rights, and the tests must fail on each change.
- **Adversarial review**: before each release, independent reviews read one area each (sign-in, files and shares,
  public links, WebDAV, installation and updates) with the brief to find a way in. Each finding becomes a test that fails
  before the fix.
- **Blind review** (added 2026-12-27): before each minor or major release, another AI model than the one that writes the
  code reads all of it, without its documentation or an explanation of its choices. The angle changes each time: security,
  data loss, requests at the same moment, failures of the disk or the network. Reviews of one change or one area had
  missed defects that sit between two parts, and shared the assumptions of the author. Such a review also reports false
  defects, so each one is checked in the code before anything changes, and set aside in writing when it does not hold.
  Changed on 2026-12-30: the whole code is read before a major release or on request, and only the changes before a minor
  one. A complete review takes most of the weekly allowance of the reviewer.

## Alternatives Considered

### Alternative 1: GitHub code scanning in the CI
- **Pros**: runs on every push, results shown on the repository.
- **Cons**: public results on a public repository before the fix is released.
- **Why not**: the same queries run locally, and a finding stays private until its fix ships.

### Alternative 2: a hand-written list of routes per role
- **Pros**: precise expectations for each route.
- **Cons**: a route added later is not tested until someone adds it.
- **Why not**: the matrix reads the routes from the server, so a route that leaks fails the build the day it is added.

### Alternative 3: a paid audit or commercial analysers
- **Pros**: human experience of attacks.
- **Cons**: cost.
- **Why not**: the project uses free tools only. An outside audit stays possible later.

## Consequences

### Positive
- A route that hands one account's data to another fails `verify.ps1`.
- The first run found and fixed thirteen flaws, among them a password change that left app passwords working, a WebDAV
  copy race that went over the quota, a drop link accepted during a disk move and a restore that inherited a stale share.

### Negative
- The matrix makes about 14,000 requests and adds a few minutes to the test run.
- CodeQL and Semgrep run outside `verify.ps1`, so they depend on the release checklist.

### Risks
- A flaw that needs two accounts acting at once, or a timing, escapes the matrix. The adversarial review is there for
  those, and each one it finds gets its own test.
