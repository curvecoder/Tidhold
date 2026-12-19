# Running the security test suite

`scripts/Test-Security.ps1` attacks a throwaway copy of Tidhold with OWASP ZAP and Nuclei, and, when asked, checks the TLS
set-up of your deployed front with testssl.sh. Run it before each release and after changes to sign-in, headers or public
pages. The decision is recorded in ADR 0014.

## What it does

1. Publishes the server and starts it on `https://localhost:<free port>` with a data folder under
   `<ARTIFACTS_ROOT>/Tidhold`. The instance listens on the loopback address only; Docker containers reach it through
   `host.docker.internal`. Variables of your shell that would reconfigure it (`TIDHOLD_SETTINGS`, `Tidhold__*`,
   `Kestrel__*`, `ASPNETCORE_*`) are set aside for the run and restored afterwards.
2. Seeds it: an administrator named `scanner` with an authenticator app, signed in with two factors, a `Documents` folder,
   a file, a share and a public link. The OpenAPI document is turned on (`Tidhold:ApiDocument:Enabled`) so that ZAP knows
   every route.
3. Runs the scanners:
   - **ZAP API scan**: active attacks on every route of the OpenAPI document, signed in as the administrator. Excluded:
     routes that would end the scanner's own session (sign-out, password, authenticator, recovery codes, passkeys), and
     storage locations and home moves, which accept any folder of the machine and would let the attacks write outside the
     throwaway data folder. The integration tests cover those routes. The list, with a reason for each route, is in
     `security/excluded-routes.json`: the seeding removes those routes from the API document ZAP imports, since ZAP's own
     exclusion list does not reliably stop its API scan, and the same list keeps ZAP's spiders off them.
   - **ZAP baseline scans**: passive checks of the interface and of the public link page.
   - **Nuclei**: its templates, except denial of service, against the interface and the public link page, without the
     interaction server (`-ni`), so that nothing leaves the machine.
   - **testssl.sh**, only with `-TlsHost`: protocols, ciphers, certificate and known TLS flaws of the given host.
4. Checks that the administrator session still works, so that the scans did not test only the sign-in wall, and that no
   storage location outside the data folder was registered. Either failure stops the run.
5. Stops the instance, deletes its data folder, and deletes `session.json`, which holds the scanner's session cookie.
6. Evaluates the reports: the run fails when a finding at or above `-FailOn` is not listed in
   `security/accepted-findings.json`.

The instance raises the rate limit and the sign-in lockout so that the scanners are not locked out; the integration tests
check those protections.

## Prerequisites

- Docker Desktop, running. The containers reach the instance on the host's loopback address through
  `host.docker.internal`, which Docker Desktop provides. Docker Engine on Linux cannot reach a server bound to the loopback
  address from its containers: the run then stops when the first scanner cannot connect.
- The .NET SDK and Node.js, as for building the server.
- The .NET development certificate, trusted: `dotnet dev-certs https --trust`.
- The images `zaproxy/zap-stable`, `projectdiscovery/nuclei` and `ghcr.io/testssl/testssl.sh:3.2`. Docker downloads them on
  the first run (about 5 GB). Nuclei also downloads its templates from GitHub on its first run and keeps them in the Docker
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
instance itself, which checks the script and Kestrel's own TLS defaults; behind Nginx Proxy Manager, the front is what
visitors reach.

| Parameter | Default | Effect |
|-----------|---------|--------|
| `-FailOn` | `medium` | Lowest risk that fails the run when not accepted: `info`, `low`, `medium`, `high` or `critical`. |
| `-TlsHost` | empty | Host, with an optional `:port`, tested by testssl.sh. Empty skips testssl.sh; `local` tests the throwaway instance. |
| `-ReportDirectory` | `<ARTIFACTS_ROOT>/Tidhold/security/<date-time>` | Folder of the reports. |
| `-StartTimeoutSeconds` | `90` | Time allowed for the instance to answer `/health/ready`. |
| `-RequestTimeoutSeconds` | `100` | Time allowed for each request of the seeding. |
| `-ZapMaxScanMinutes` | `30` | Longest active scan; ZAP stops attacking after it. |
| `-ZapImage` | `zaproxy/zap-stable` | ZAP image. |
| `-NucleiImage` | `projectdiscovery/nuclei` | Nuclei image. |
| `-TestsslImage` | `ghcr.io/testssl/testssl.sh:3.2` | testssl.sh image. |
| `-NucleiVolume` | `tidhold-nuclei` | Docker volume that keeps the Nuclei templates between runs. |
| `-SkipZap`, `-SkipNuclei` | off | Leave a scanner out. |

## Reading the result

The script ends with a summary, also written to `summary.md` in the report folder:

- **PASSED** (exit code 0): no finding at or above `-FailOn` is left unaccepted.
- **FAILED** (exit code 1): the **Blocking** table lists the findings to fix or to accept.
- **INCOMPLETE** (exit code 1): a scanner ran but wrote no report, so what it covers was not tested.
- **NOT RUN** (exit code 3): no report was found, for example with both `-SkipZap` and `-SkipNuclei`. Nothing was scanned.

The full reports stay beside it: `zap-api.html`, `zap-baseline.html`, `zap-public.html` (open them in a browser),
`nuclei.jsonl`, `testssl.json`, and `server.log` and `security.log` from the instance.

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

`tool` is `zap`, `nuclei` or `testssl`; `id` is the ZAP plugin id, the Nuclei template id or the testssl.sh check id, as
shown in the summary. An optional `where` limits the acceptance to findings whose location contains it. Use it for what
only concerns the throwaway instance, such as its development certificate (`"where": "host.docker.internal"`), so that the
same finding on your real front still fails the run. The shipped file accepts that way the four testssl.sh findings of
`-TlsHost local` that come from the development certificate and Windows' TLS library: `cert_chain_of_trust`,
`cert_revocation`, `overall_grade` and `FS_KEMs`. Acceptances that no finding matches any more are listed at the end of the summary, so that the file
does not keep stale entries.
