# Security policy

[Version française](SECURITY.fr.md)

## Supported versions

Only the latest release receives security fixes. Update with `tidholdctl update`, which checks the release signature first.

## Report a vulnerability

Do not open a public issue. Use **Report a vulnerability** in the **Security** tab of the repository, which keeps the report private between you and the maintainer.

Please give:

- the version (`tidholdctl status` or the release archive name);
- what an attacker can do, and what they need first (an account, a public link, access to the local network);
- the steps or a request that shows it.

Tidhold is maintained by one person on their own time. Reports are read within a week. A fix comes in a new release, and the advisory is published with it, crediting you unless you prefer otherwise.

## Scope

In scope: the server, the interface, `tidholdctl`, `get-tidhold.sh`, the release archives and their signature.

Out of scope: the reverse proxy, the operating system and LibreOffice themselves, and attacks that need root on the server. Reports on how Tidhold runs them, the files it ships for them included, are in scope.

## How Tidhold is tested

Each release passes the automated security test suite (OWASP ZAP, Nuclei, Schemathesis and a WebDAV fuzzer) described in [Run the security tests](docs/operations/security-tests.md), on top of the unit, integration and browser tests. The results are in [Results of the security tests](docs/operations/security-results.md).
