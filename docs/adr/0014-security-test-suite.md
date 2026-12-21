# ADR-0014: Security test suite against a throwaway local instance

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

ADR 0005 asks for OWASP ZAP, Nuclei and testssl.sh before each release. The integration tests already prove the
authorization rules one by one. The scanners add what they cannot: the attack payloads nobody thought of, misconfigured
headers and pages, and the TLS set-up of the real front. Scanners need a server they may attack, an account with two
factors to reach the administration (ADR 0006), and the list of API routes, which the interface hides behind a URL
fragment (ADR 0007). Their findings must turn into a pass or a fail that a release cannot ignore.

## Decision

- `scripts/Test-Security.ps1` starts a throwaway instance on `127.0.0.1` (HTTPS with the .NET development certificate, a
  data folder under the artifacts folder, limits raised so that the scanners are not locked out, and the caller's own
  Tidhold, Kestrel and ASP.NET Core variables set aside), seeds it, runs the scanners in Docker
  containers, which reach the host loopback through `host.docker.internal`, then stops the instance and deletes its data.
  It never attacks anything else: only testssl.sh, given `-TlsHost`, connects to the owner's own deployed front.
- A console tool, `tools/Tidhold.SecurityScan`, does the parts that need logic, so that they are tested and analysed like
  the rest: `seed` creates the administrator with an authenticator app, signs in with two factors, adds a folder, a file, a
  share and a public link, and writes the session headers and the API document for the scanners. `evaluate` reads the
  reports of the three scanners and fails when a finding at or above a chosen risk is not in `security/accepted-findings.json`,
  where each accepted finding carries its reason and may be limited to a location (the throwaway instance's development
  certificate must not hide the same defect on the real front). A scanner that ran without writing its report makes the
  run fail as incomplete.
- The server publishes its OpenAPI document at `/api/admin/openapi.json` only when `Tidhold:ApiDocument:Enabled` is true
  (false by default), behind the same checks as the administration. ZAP's API scan reads it to reach every route.
- ZAP runs an API scan (active) and baseline scans (passive) of the interface and of a public link page. Routes that end
  the scanner's own session are excluded, or the rest of the scan would run signed out, and so are storage locations and
  home moves, which take any folder of the machine: the instance runs as the developer's own account. The excluded routes
  live in `security/excluded-routes.json` with their reasons. The seeding removes them from the API document, because
  ZAP's API scan did not honour its exclusion list and renewed the scanner's security stamp mid-run. After the scans,
  the script checks that the session still works and that no storage location outside the data folder exists. Nuclei
  runs its templates except denial of service, without its interaction server, so that nothing leaves the machine. testssl.sh
  runs only with `-TlsHost`, against the deployed front (Nginx Proxy Manager terminates TLS, not Kestrel).
- The suite stays out of `verify.ps1`: it needs Docker, takes several minutes and downloads scanner templates. It runs
  before each release and after changes to authentication, headers or public pages.

## Alternatives Considered

### Scanning the deployed server
- **Pros**: tests the real proxy and settings.
- **Cons**: attacks a server holding real files. Lockouts and blocks hit the owner's network. Findings depend on the state.
- **Why not**: only testssl.sh needs the real front. The rest runs on a throwaway copy.

### Evaluating the reports in PowerShell
- **Pros**: one file.
- **Cons**: no tests, no analysis, three report formats parsed by hand.
- **Why not**: the pass or fail of a release deserves the same checks as the server.

### Spidering the interface instead of publishing the API document
- **Pros**: no change to the server.
- **Cons**: the API routes are only reachable from script code. A spider finds a fraction of them.
- **Why not**: the document is off by default and behind the administration checks when on.

## Consequences

### Positive
- Every route is attacked signed in with two factors, on a copy that can be damaged.
- Accepted findings are listed with their reason and reviewed in the diff.

### Negative
- Docker and a few gigabytes of images are needed on the machine that runs the suite.
- Raised limits mean the scanners do not test rate limiting and lockout. Integration tests cover them, as they cover the
  excluded storage and home move routes.
- The session cookie is passed to ZAP on its command line, visible to other local users while it runs. The instance and
  the cookie die with the run, and `session.json` is deleted.
- Docker Engine on Linux cannot reach the loopback-bound instance from its containers. The suite needs Docker Desktop.

### Risks
- A scanner update can bring new findings and fail a release: they are fixed or accepted with a reason, never ignored.
