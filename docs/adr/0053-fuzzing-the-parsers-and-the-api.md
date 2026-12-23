# ADR 0053: Fuzzing of the parsers with SharpFuzz and AFL++, and of the API with Schemathesis

**Date**: 2026-12-23
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T51 adds fuzzing to the security tests of ADR 0014. Tidhold parses bytes chosen by others in many places: calendar
objects and contacts sent by devices, calendar and contacts files imported, WebDAV and CalDAV request bodies, paths, the
request files tidholdctl hands the server, the status and manifest of backups on a disk the service account can write,
and what a Nextcloud answers during an import. Unit tests check the inputs their authors thought of. ZAP and Nuclei
send known attack patterns but do not explore the API's own shapes. Neither finds the input nobody thought of.

## Decision

- **Parsers**: `fuzz/Tidhold.Fuzz` is a SharpFuzz harness with one target per parser. `scripts/Test-Fuzz.ps1` publishes it
  for Linux and runs AFL++ in a container built from `fuzz/Dockerfile`, on each target for a set time, starting from the
  seeds in `fuzz/corpus/<target>`. AFL++ is guided by the coverage SharpFuzz adds to `Tidhold.Server.dll` and
  `tidholdctl.dll`. An input that makes a target throw an exception the parser does not handle, or run past the time
  limit, is copied to `fuzz/findings/<target>`.
- The roadmap also named `Range` headers. Tidhold has no parser of its own for them: ASP.NET Core reads them, and the
  API scans send them like any other header.
- **Regressions**: `tests/Tidhold.Fuzz.Tests` replays every seed and every finding through its target in each build,
  without AFL++. A finding stays in the repository once its parser is fixed, so the failure cannot come back unseen.
- **API**: `scripts/Test-Security.ps1` runs Schemathesis against the throwaway instance, from the same API document and
  with the same session as ZAP. It generates valid and invalid requests from the document and runs all its checks:
  server errors, answers that do not match the document, invalid data accepted, and authentication ignored. The
  evaluation reads its JUnit report with the other scanners' reports and the same accepted findings.
- Fuzzing runs on demand, outside `verify.ps1`: a useful run takes minutes per target. Only the replay runs in each build.

## Alternatives Considered

### Property tests with FsCheck or CsCheck
- **Pros**: run in-process in the test suite, on Windows, with shrinking of failing inputs.
- **Cons**: random generation guided by generators someone writes, not by coverage. Reaching deep branches of a parser
  needs generators as detailed as the format itself.
- **Why not**: coverage guidance finds the inputs the authors did not think of, which is the point of this lot.

### libFuzzer through SharpFuzz on Windows
- **Pros**: no container.
- **Cons**: SharpFuzz's libFuzzer runner on Windows needs a separate native build and is less maintained than AFL++.
- **Why not**: the server runs on Linux, and the AFL++ image is maintained and self-contained.

### RESTler for the API
- **Pros**: infers dependencies between requests.
- **Cons**: heavier to set up, and it compiles its own grammar from the document.
- **Why not**: Schemathesis reads the OpenAPI document as it is and its checks map directly to findings.

## Consequences

### Positive
- The first replay of the seeds found a crash of `tidholdctl backup list` on a manifest without a `check` part. A
  manifest that lacks a part is now listed as missing.
- AFL++ found, in three minutes on `dav-xml`, bytes in an XML declaration on which .NET's reader throws
  `ArgumentOutOfRangeException` instead of `XmlException`. WebDAV and CalDAV answered 500 and the Nextcloud import
  stopped. All three readers now treat it as malformed XML.
- Schemathesis found that an empty passkey credential answered 500. It is now refused with 400.
- Every finding becomes a regression test without writing code.

### Negative
- The fuzzing image is large (AFL++ is about 11 GB) and downloads once per machine.
- A run of all targets takes about an hour at five minutes each.

### Risks
- Schemathesis sends invalid and destructive requests. It only ever targets the throwaway instance of
  `Test-Security.ps1`, with the routes of `security/excluded-routes.json` left out of the document, never a deployed server.
