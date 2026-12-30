# Running the security test suite

[Documentation](../README.md) · [Version française](security-tests.fr.md)

`scripts/Test-Security.ps1` attacks a throwaway copy of Tidhold with OWASP ZAP, Nuclei, Schemathesis and a WebDAV,
CalDAV and CardDAV fuzzer, and, when asked, checks the TLS set-up of your deployed front with testssl.sh. Run it before each release and after changes to sign-in,
headers or public pages. The decisions are recorded in ADR 0014 and ADR 0053. `scripts/Test-Fuzz.ps1` fuzzes the parsers
themselves (see [Fuzzing the parsers](#fuzzing-the-parsers)). The tests of access rights, the static analysis and the
mutation testing are described in [Access tests, static analysis and mutation testing](#access-tests-static-analysis-and-mutation-testing).

## What it does

1. Publishes the server and starts it on `https://localhost:<free port>` with a data folder under
   `<ARTIFACTS_ROOT>/Tidhold`. The instance listens on the loopback address only. Docker containers reach it through
   `host.docker.internal`. Variables of your shell that would reconfigure it (`TIDHOLD_SETTINGS`, `Tidhold__*`,
   `Kestrel__*`, `ASPNETCORE_*`) are set aside for the run and restored afterwards.
2. Seeds it: an administrator named `scanner` with an authenticator app, signed in with two factors, a `Documents` folder,
   a file, a share and a public link. The OpenAPI document is turned on (`Tidhold:ApiDocument:Enabled`) so that ZAP knows
   every route.
3. Runs the scanners:
   - **ZAP API scan**: active attacks on every route of the OpenAPI document, signed in as the administrator. Excluded:
     routes that would end the scanner's own session (sign-out, password, authenticator, recovery codes, passkeys), the
     restart of the server, which would end every scan, and storage locations and home moves, which accept any folder of the machine and would let the attacks write outside the
     throwaway data folder. The integration tests cover those routes. The list, with a reason for each route, is in
     `security/excluded-routes.json`: the seeding removes those routes from the API document ZAP imports, since ZAP's own
     exclusion list does not reliably stop its API scan, and the same list keeps ZAP's spiders off them.
   - **ZAP baseline scans**: passive checks of the interface and of the public link page.
   - **Nuclei**: its templates, except denial of service, against the interface and the public link page, without the
     interaction server (`-ni`), so that nothing leaves the machine.
   - **Schemathesis**: requests generated from the same API document, valid and invalid, signed in as the administrator.
     Its checks report server errors, invalid data accepted, authentication not enforced, one user's object returned to
     another, and answers that do not match the document. WebDAV routes are left out: the document gives their paths
     without their parameters, and the WebDAV fuzzer, the integration tests and litmus cover them.
   - **WebDAV fuzzer**: requests generated from a seed against WebDAV, CalDAV and CardDAV, signed in with app passwords
     (see [Fuzzing WebDAV, CalDAV and CardDAV](#fuzzing-webdav-caldav-and-carddav)). It runs on the host, not in Docker.
   - **testssl.sh**, only with `-TlsHost`: protocols, ciphers, certificate and known TLS flaws of the given host.
4. Checks that the administrator session still works, so that the scans did not test only the sign-in wall, and that no
   storage location outside the data folder was registered. Either failure stops the run.
5. Stops the instance, deletes its data folder, and deletes `session.json`, which holds the scanner's session cookie and
   password.
6. Evaluates the reports: the run fails when a finding at or above `-FailOn` is not listed in
   `security/accepted-findings.json`.

The instance raises the rate limit and the sign-in lockout so that the scanners are not locked out. The integration tests
check those protections.

## Prerequisites

- Docker Desktop, running, unless ZAP, Nuclei and Schemathesis are all skipped and `-TlsHost` is not given. The containers reach the instance on the host's loopback address through
  `host.docker.internal`, which Docker Desktop provides. Docker Engine on Linux cannot reach a server bound to the loopback
  address from its containers: the run then stops when the first scanner cannot connect.
- The .NET SDK and Node.js, as for building the server.
- The .NET development certificate, trusted: `dotnet dev-certs https --trust`.
- The images `zaproxy/zap-stable`, `projectdiscovery/nuclei`, `schemathesis/schemathesis:stable` and
  `ghcr.io/testssl/testssl.sh:3.2`. Docker downloads them on the first run (about 5 GB). Nuclei also downloads its templates from GitHub on its first run and keeps them in the Docker
  volume `tidhold-nuclei`.

## Running it

```powershell
./scripts/Test-Security.ps1
```

With the TLS check of your own deployment:

```powershell
./scripts/Test-Security.ps1 -TlsHost cloud.example.com
```

Only give `-TlsHost` a host you own: testssl.sh sends many TLS handshakes to it. `-TlsHost local` tests the throwaway
instance itself, which checks the script and Kestrel's own TLS defaults. Behind Nginx Proxy Manager, the front is what
visitors reach.

| Parameter | Default | Effect |
|-----------|---------|--------|
| `-FailOn` | `medium` | Lowest risk that fails the run when not accepted: `info`, `low`, `medium`, `high` or `critical`. |
| `-TlsHost` | empty | Host, with an optional `:port`, tested by testssl.sh. Empty skips testssl.sh. `local` tests the throwaway instance. |
| `-ReportDirectory` | `<ARTIFACTS_ROOT>/Tidhold/security/<date-time>` | Folder of the reports. |
| `-StartTimeoutSeconds` | `90` | Time allowed for the instance to answer `/health/ready`. |
| `-RequestTimeoutSeconds` | `100` | Time allowed for each request of the seeding. |
| `-ZapMaxScanMinutes` | `30` | Longest active scan. ZAP stops attacking after it. |
| `-ZapImage` | `zaproxy/zap-stable` | ZAP image. |
| `-NucleiImage` | `projectdiscovery/nuclei` | Nuclei image. |
| `-TestsslImage` | `ghcr.io/testssl/testssl.sh:3.2` | testssl.sh image. |
| `-NucleiVolume` | `tidhold-nuclei` | Docker volume that keeps the Nuclei templates between runs. |
| `-SchemathesisImage` | `schemathesis/schemathesis:stable` | Schemathesis image. |
| `-SchemathesisMaxExamples` | `50` | Requests Schemathesis generates for each operation and phase. |
| `-SkipZap`, `-SkipNuclei`, `-SkipSchemathesis`, `-SkipDavFuzz` | off | Leave a scanner out. |
| `-DavFuzzSeconds` | `600` | Time the WebDAV fuzzer sends requests. |
| `-DavFuzzSeed` | random | Seed of the WebDAV fuzzer. The script prints it: give it again to send the same requests. |
| `-DavFuzzTimeoutSeconds` | `30` | Time after which a request of the WebDAV fuzzer without an answer counts as a hang. |

## Reading the result

The script ends with a summary, also written to `summary.md` in the report folder:

- **PASSED** (exit code 0): no finding at or above `-FailOn` is left unaccepted.
- **FAILED** (exit code 1): the **Blocking** table lists the findings to fix or to accept.
- **INCOMPLETE** (exit code 1): a scanner ran but wrote no report, or Nuclei an empty one, so what it covers was not
  tested.
- **NOT RUN** (exit code 3): no report was found, for example with `-SkipZap`, `-SkipNuclei`, `-SkipSchemathesis` and
  `-SkipDavFuzz`.
  Nothing was scanned.

The full reports stay beside it: `zap-api.html`, `zap-baseline.html`, `zap-public.html` (open them in a browser),
`nuclei.jsonl`, `schemathesis.xml`, `dav-fuzz.json` with the requests to replay in `dav-fuzz/`, `testssl.json`, and
`server.log` and `security.log` from the instance.

## Accepting a finding

When a finding is not a flaw in Tidhold (a scanner rule that does not apply, a header set by the proxy), add it to
`security/accepted-findings.json` with the reason, and review it in the commit like code:

```json
{
  "accepted": [
    { "tool": "zap", "id": "10049", "reason": "Why this finding does not apply to Tidhold." }
  ]
}
```

`tool` is `zap`, `nuclei`, `schemathesis`, `dav-fuzz` or `testssl`. `id` is the ZAP plugin id, the Nuclei template id,
the Schemathesis check code (`ST101` and so on), the kind of finding of the WebDAV fuzzer (`dav-500` and so on) or the
testssl.sh check id, as shown in the summary. Schemathesis findings
are rated by what the check means: authentication not enforced or another user's object (`ST401`, `ST402`) critical,
server errors (`ST101`, `ST102`, `ST121`) and a server that stopped answering high, invalid data accepted (`ST201`,
`ST203`, `ST301`) medium, and answers that differ from the document low. An optional `where` limits the acceptance to findings whose location contains it. Use it for what
only concerns the throwaway instance, such as its development certificate (`"where": "host.docker.internal"`), so that the
same finding on your real front still fails the run. The shipped file accepts that way the four testssl.sh findings of
`-TlsHost local` that come from the development certificate and Windows' TLS library: `cert_chain_of_trust`,
`cert_revocation`, `overall_grade` and `FS_KEMs`. Acceptances that no finding matches any more are listed at the end of the summary, so that the file
does not keep stale entries.

## Fuzzing WebDAV, CalDAV and CardDAV

Schemathesis only knows the routes of the API document, and that document says too little about WebDAV for it to test it. The step "WebDAV protocol fuzzing"
fills that gap with the `dav-fuzz` command of `tools/Tidhold.SecurityScan`, run from the host against the throwaway
instance:

1. With the scanner's session and password, it creates two app passwords, one for the files and one for the calendars and
   contacts, and a calendar and an address book for its reports and uploads to aim at.
2. It writes a canary file, holding a random token, into `dav-fuzz/` of the report folder.
3. For `-DavFuzzSeconds`, it sends one request at a time, generated from `-DavFuzzSeed`:
   - the methods of WebDAV, CalDAV and CardDAV (`PROPFIND`, `PROPPATCH`, `MKCOL`, `MKCALENDAR`, `REPORT`, `LOCK`,
     `UNLOCK`, `COPY`, `MOVE`, `PUT`, `DELETE` and the others), and unknown ones.
   - paths below `/dav`, `/dav-shares/<share>`, `/dav-calendars`, `/dav-contacts`, `/dav-principal` and the
     `.well-known` addresses, now and then changed to leave them: `..` and `%2e%2e`, `%2f`, backslashes, `%00`, doubled
     slashes, very long segments, unicode and invalid UTF-8, names of other shares.
   - one request in five goes to the routes of Tidhold Sync (`/dav-sync`): listings, changes and uploads in parts, with wrong
     sizes, offsets, digests and dates. The stream of events is left out, since it stays open on purpose.
   - the headers `Depth`, `Destination`, `Overwrite`, `If`, `Lock-Token`, `Timeout`, `Range`, `If-Match` and
     `If-None-Match`, valid or not, with the lock tokens the server handed out during the run.
   - XML bodies of every report and property request, iCalendar and vCard objects, and random bytes, valid first, then
     truncated, nested deeply, with invalid UTF-8, huge text, unknown namespaces, an entity that expands, or an external
     entity that names the canary file. Most bodies stay below the server's limits and a few go above.
   - mostly with the right app password, sometimes with the other one, a broken `Authorization` header, or none.
4. At the end, it checks that the instance still answers `/health/ready`, and that nothing appeared at the top of the
   data folder that the server does not create itself, nor anywhere near it under a name the fuzzer gave.

Every 250 requests, the fuzzer puts the seeded folder and file back, since its own `DELETE` and `MOVE` remove them.

| Id | Risk | Raised when |
|----|------|-------------|
| `dav-500` | high | The server answered 500. |
| `dav-5xx` | high | The server answered another 5xx that its code does not give on purpose. 502 to a `COPY` or `MOVE` towards another WebDAV place, 507 when the space is full, 503 to a `LOCK` beyond the account's lock limit and 503 with `Retry-After` are expected answers. |
| `dav-hang` | medium | No answer came within `-DavFuzzTimeoutSeconds`, or the connection was lost. A connection lost while a body larger than 16 KiB, the smallest limit of a route, was being sent is expected: the server may refuse the request before reading its body. |
| `dav-xxe` | critical | An answer held the token of the canary file: an XML entity read a file of the server. |
| `dav-unready` | high | The instance no longer answered `/health/ready` after the run. |
| `dav-bounds` | high | The run wrote outside the account. |

A finding is listed once for each kind, method, status and route, with the number of requests that raised it. The first of
them is kept as `dav-fuzz/<id>-<number>.http`, with its body beside it in `<id>-<number>.body`. The server's own record of
the error, with its stack trace, is in `server.log` of the report folder.

To replay a request, start an instance as the script does, or keep the one of a run, and open the `.http` file in Visual
Studio, Rider or VS Code with the REST Client extension. Set `@origin` to the address of the instance, and replace
`[redacted]` with the word `Basic`, a space, and the Base64 of `scanner:<app password>`, using an app password of the
scope the file names. The files never hold an app password or a cookie. With curl, send the method, the path, the headers
and `--data-binary @<id>-<number>.body` as the file lists them, and add `--path-as-is` so that curl does not resolve the
dot segments the fuzzer sent. To send the whole run again, give the script the same `-DavFuzzSeed`. The requests come
in the same order. Only the addresses of the calendar and the address book and the lock tokens differ, since each
instance chooses its own, and how many requests fit in `-DavFuzzSeconds` depends on the machine.

## Fuzzing the parsers

`scripts/Test-Fuzz.ps1` feeds the parsers of Tidhold with inputs that AFL++ generates and mutates, guided by the code each
input reaches. The targets are the parsers that read bytes chosen by others: calendar objects and contacts (`icalendar`,
`vcard`), calendar and contacts files (`calendar-file`, `contacts-file`), CalDAV and WebDAV request bodies (`pim-xml`,
`dav-xml`), paths (`relative-path`), the request files tidholdctl hands the server (`recovery-order`, `nextcloud-order`),
what the server answers to tidholdctl (`nextcloud-result`), backups (`backup-status`, `backup-manifest`), version
numbers (`release-version`), the push address and keys a browser gives (`push-device`), the WebDAV credentials and
the `Destination` and `If` headers (`dav-credentials`, `dav-destination`, `dav-if`), language tags (`language`), the
values an administrator types in the settings (`admin-values`), the address of a Nextcloud server (`nextcloud-address`)
and release archives, extracted into a throwaway folder and failing when an entry lands outside it (`release-archive`).

```powershell
./scripts/Test-Fuzz.ps1
./scripts/Test-Fuzz.ps1 -Target vcard,icalendar -Seconds 900
./scripts/Test-Fuzz.ps1 -Seconds 7200 -Parallel 7
```

The default five minutes per target suit a check after a change to a parser. Before a release, run a campaign of
several hours per target: the last command gives each target two hours, seven at a time, in about four hours.

The script publishes `fuzz/Tidhold.Fuzz` for Linux, builds the image of `fuzz/Dockerfile` (AFL++ with .NET and SharpFuzz,
about 11 GB the first time), then fuzzes each target in turn, starting from its seeds in `fuzz/corpus/<target>`.

| Parameter | Default | Effect |
|-----------|---------|--------|
| `-Target` | every target | Targets to fuzz. |
| `-Seconds` | `300` | Time spent on each target. |
| `-Parallel` | `1` | Targets fuzzed at the same time, each in its own container limited to one processor. |
| `-TimeoutMilliseconds` | `5000` | Time after which an input counts as a hang. |
| `-Image` | `tidhold-fuzz` | Name of the image built from `fuzz/Dockerfile`. |
| `-OutputDirectory` | `<ARTIFACTS_ROOT>/Tidhold/fuzz/<date-time>` | Folder of the AFL++ output. |

An input that made a parser throw an exception it does not handle, or run past the time limit, is copied to
`fuzz/findings/<target>` and the script exits with 1. `tests/Tidhold.Fuzz.Tests` replays every seed and every finding in
each build, so a finding fails `verify.ps1` until its parser is fixed. Keep the file once the parser is fixed: it stays
as the regression test. A seed that reaches a part of a parser the others do not can be added to `fuzz/corpus/<target>`.

## Access tests, static analysis and mutation testing

Scanners and fuzzers see what an outsider sees. They do not know that a file belongs to one account and not to another.
Four more checks cover that ground (ADR 0057).

**Authorization matrix.** `tests/Tidhold.Server.Tests/Authorization` runs in `verify.ps1`. It reads every route of the
running server and calls it with the identifiers and paths of another account, as another signed-in account, with an
API token, as a reader of a share and without a session, about 14,000 requests in all. No answer may show or change
what the owner has, and none may be a server error. Two more tests check that a token lacking a right is refused on
every route that needs it, and that a token never reaches a route kept to the interface. A third sends the twelve
WebDAV methods to the files, shares, calendars and address books of another account. A new route is tested the day it
is added, without editing the tests.

**Static analysis.** `scripts/Test-StaticAnalysis.ps1` runs Semgrep CE in Docker and CodeQL with its
`security-extended` queries, on the C# and on the TypeScript of the interface. Run it before each release.

```powershell
./scripts/Test-StaticAnalysis.ps1 -CodeQL <path to codeql.exe>
```

CodeQL is not installed by the script. Download the bundle from the releases of `github/codeql-action`, check its
SHA-256 against the published checksum, and give the path of `codeql.exe` (`codeql` on Linux). A result is fixed, or
listed in `security/accepted-sast.json` with the tool, the rule, the file and the reason. Anything else makes the script
exit with 1. CodeQL does not read Svelte components, so `tests/Tidhold.Architecture.Tests` forbids raw HTML in the
interface (`{@html}`, `innerHTML`, `eval` and the like).

| Parameter | Default | Effect |
|-----------|---------|--------|
| `-CodeQL` | `codeql` | Path of the CodeQL command. |
| `-SemgrepImage` | `semgrep/semgrep:latest` | Image of Semgrep CE. |
| `-SemgrepConfig` | `p/csharp`, `p/typescript`, `p/javascript`, `p/secrets`, `p/owasp-top-ten`, `p/dockerfile` | Rule sets of Semgrep. |
| `-SkipSemgrep`, `-SkipCodeQL` | off | Leave one tool out. |
| `-OutputDirectory` | `<ARTIFACTS_ROOT>/Tidhold/sast/<date-time>` | Folder of the reports and the CodeQL databases. |

Semgrep runs with its metrics turned off and reads the sources from a read-only mount. Nothing about the code leaves the
machine, apart from the download of the rule sets.

**Mutation testing.** Stryker.NET changes the code of the files that decide access (path checks, file access, shares,
public links, token rights), one change at a time, and runs the tests that cover it. A change that no test notices
shows a check the tests do not hold. Run it before each release, alone, since it uses the build outputs, from the server test project so that the browser tests stay out:

```powershell
cd tests/Tidhold.Server.Tests
dotnet tool run dotnet-stryker --config-file ../../stryker-config.json --output <folder>
```

The files are listed in `stryker-config.json`. Open `reports/mutation-report.html` in the output folder and look at the
surviving mutants first. Stryker links a mutant to the tests that run its code in the test process. Code that only the
test server runs, such as `FileRequestResolver` or `ShareAccessReader`, shows as "no coverage" although the
authorization matrix calls it on every route: read those as not measured, not as untested.

**Adversarial review.** Before each release, independent reviews each read one area (sign-in, files and shares, public
links, WebDAV, installation and updates) with one brief: find a way in. Each finding becomes a test that fails before
the fix.

**Blind review.** Before each major release, another AI model than the one that writes the code reads all of it, without
the documentation. Before a minor release, it reads what has changed. The angle changes each time: security, data loss, requests at the same moment, failures of the
disk or the network. Each finding is checked in the code before anything is changed.

## Testing WebDAV with a real client

`scripts/Test-WebDavClient.ps1` runs rclone, a real WebDAV client, against a throwaway server in Docker. It covers what the
integration tests can only imitate: the requests a client really sends and how it reacts to the answers (ADR 0044). It is
not part of `verify.ps1`. Run it after any change to the WebDAV routes, the entity tags, the conditional writes or the
folder limit of app passwords.

```powershell
./scripts/Test-WebDavClient.ps1
```

The script publishes the server, starts it on a private Docker network in a container limited to 1 processor and 512 MB,
and creates an account, a folder `Phone`, a file outside it, and two app passwords: one for the whole account and one
limited to `Phone`. Then it starts rclone (image `rclone/rclone`) on the same network, with the remote given by the
environment variables of the `webdav` backend (`vendor` set to `other`, password obscured). The credentials are generated
for each run and never printed. The containers, the volume and the network are removed at the end, also when a check
fails. The exit code is 1 when a check fails.

| Part | What it checks |
|------|----------------|
| Basic operations | `copyto` uploads a file, `lsjson` lists it with its size, `cat` returns the same bytes, `moveto` renames it, `deletefile` deletes it and the file reaches the trash. |
| Large file | A file of 50 MB (`-LargeFileMegabytes`) comes back with the same SHA-256, and `rclone check --download` finds no difference. |
| Folder limit | With the limited password, `lsf` at the root shows only the content of `Phone`. A write lands in `Phone`. `../`, encoded `..` segments and a file outside the folder are refused. `/dav-shares/` answers 404, while it answers 207 to the full password. |
| Entity tags | `HEAD` and `PROPFIND` give the same strong tag. A `PUT` or a `DELETE` with the tag of an older version answers 412 and changes nothing. `If-None-Match: *` on an existing file answers 412. A `PUT` with the current tag succeeds. The same is done through rclone with `--header-upload "If-Match: <tag>"`. |
| Detached password | Once `Phone` is deleted through the API, the limited password gets 404 and rclone fails. Creating `Phone` again does not bring it back, and the account lists the password as detached. |

What rclone does is worth knowing. It sends no `If-Match` of its own when it overwrites a file, so a plain `rclone copy`
replaces a newer version and the replaced content stays among the versions. With `--header-upload` it carries the tag it
is given. On a 412 it retries the upload twice, then fails with exit code 1, and after each failed attempt it deletes the
destination, without any precondition. The newer version then goes to the trash. The script checks that and logs it.

| Parameter | Default | Effect |
|-----------|---------|--------|
| `-Cpus`, `-MemoryMegabytes` | `1`, `512` | Limits of the server container. |
| `-ClientCpus`, `-ClientMemoryMegabytes` | `0.5`, `256` | Limits of the rclone container. |
| `-LargeFileMegabytes` | `50` | Size of the large file. |
| `-SmallFileBytes` | `100000` | Size of the small file. |
| `-HostPort` | `0` | Port of the host where the server answers. `0` takes a free port. |
| `-Instance` | `tidhold-webdav` | Prefix of the names of the containers, the network and the volume. |
| `-Subnet` | `172.31.251.0/24` | Address range of the test network, also given to the server as a known proxy network. |
| `-ServerImage` | `tidhold-load-server` | Image of the server, built by `scripts/Test-Load.ps1`. |
| `-RcloneImage` | `rclone/rclone:latest` | Image of rclone. |
| `-StartTimeoutSeconds` | `120` | Time the server has to answer after it starts. |
| `-CommandTimeoutSeconds` | `600` | Time each rclone command has to finish. |
| `-SkipPublish` | off | Reuse the publication of the previous run. |
| `-OutputRoot` | `<ARTIFACTS_ROOT>/Tidhold/webdav-client` | Folder of the log (`run.log`), the results (`results.json`) and the headers rclone sent (`rclone-*.dump.txt`, without credentials). |

The script downloads nothing. It needs Docker, the .NET SDK, the image `rclone/rclone` and the image
`tidhold-load-server`, which `scripts/Test-Load.ps1` builds from `tests/load/server/Dockerfile` (the server itself is
mounted over it, so the image does not have to be rebuilt after a change).
