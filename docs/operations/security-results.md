# Results of the security tests

[Documentation](../README.md) · [Version française](security-results.fr.md)

This page shows what the security tests of Tidhold found, and what they cannot tell. To run them yourself, see
[Run the security tests](security-tests.md).

**Last version tested: 0.21.0, on 31 December 2026.** No known flaw of medium severity or above is left open.

## The server attacked from outside

These tools attack a throwaway copy of Tidhold, with the rights of a signed-in administrator. All of them ran on version
0.21.0.

| Tool | What it does | Result |
|---|---|---|
| OWASP ZAP | Attacks the API routes, the interface and the page of a public link | Nothing medium or above |
| Nuclei | Looks for known flaws and configuration mistakes | Nothing medium or above |
| Schemathesis | Sends unexpected requests, valid or not, to each API route | Nothing medium or above |
| WebDAV fuzzer | Sends malformed requests to files, calendars, contacts and the routes of Tidhold Sync | 36,970 requests, no defect |

Before 0.13.0, the scan of Nuclei could stop halfway without saying so, and its results were then incomplete. It now goes
to the end, and an empty report makes the test fail.

The scans of 0.12.0 had found an error with a folder shared while it was being moved. The share could stay on the old name, and a new
folder of that name was then open to the same people. The review of the fix found two similar defects. All three need two
requests of the same account at the same moment. They are in the versions before it, and are **fixed in 0.12.0**.

Schemathesis sometimes gives a false alert about the API tokens of an account. Once all of them are revoked, Tidhold answers with
an empty list, where the tool expected an error. On 0.19.0, ZAP took the list of the earlier versions of a file for an SQL injection:
it had met a file named like its attack, then a name that no file had. A test now replays the attack with such file names. Every alert set aside is listed with its reason in
[`security/accepted-findings.json`](../../security/accepted-findings.json).

The HTTPS setup of a real server behind Nginx Proxy Manager scored 96 out of 100 with testssl.sh. This measurement dates
from 20 December 2026 and version 0.2.0. It depends mostly on the proxy: test yours.

## The data of another user

A test calls each route of the server to reach the files, shares and settings of another account. It tries from an
ordinary account, with an API token, as a mere reader of a share, then without signing in. That makes about 14,000
requests, and **none gave access to what it was after**. This test runs at each check of the code, and a new route is
tested without being asked.

## Malicious files and messages

AFL++ makes malformed inputs and keeps those that reach a new part of the code. It worked two hours on each of the 20 entry
points of Tidhold: calendars, contacts, WebDAV headers, backups, update archives and so on. No input made it hang. The
crashes it found are fixed:

| Where | What happened |
|---|---|
| WebDAV and CalDAV requests | An invalid XML header caused an internal error |
| Registering a device for notifications | An invalid address caused an internal error |
| Update archives | A damaged archive crashed `tidholdctl update` |
| Backups | An incomplete description crashed the list of backups |

Each faulty input is kept and replayed at each check of the code.

## Reading the code

- **CodeQL** reports no flaw, in the server, in Tidhold Sync or in the interface. Its one remark recommends comparing the
  XML of a WebDAV request with a schema, which the protocol does not allow. Up to 0.12.0 it recognised only two thirds of
  the C# code. It now follows a real build.
- **Semgrep** reports eight points. They are false alerts, explained in
  [`security/accepted-sast.json`](../../security/accepted-sast.json).
- **Dependencies** are compared with published flaws at each check of the code.
- **Stryker** changes the code on purpose to see whether the tests notice. They caught the 107 changes to the check of
  paths and the 24 to the counter of tries on links with a password. Two more, in the detection of symbolic links, can be
  checked on Linux only.

## Flaws found by review

Reviews look for a way in, one area at a time. AI agents make them, and a test confirms each finding before it is fixed.
The one of 24 December 2026 found thirteen flaws, **all fixed in version 0.11.0**. The main ones:

- Changing a password or disabling an account did not end its app passwords and API tokens.
- **Sign out everywhere** did not act at once.
- A folder restored from the trash could be reachable again through an old share.
- Writing a user name differently went partly around the lock after several failures.
- During a return to the previous version, a symbolic link planted by an attacker could be followed.

Before 0.15.0, six reviewers who knew nothing of the project read all of its code. They found mostly failures at the
wrong moment, such as an update or a restore left half done. One finding was about access: an administrator session left open was
enough to name another administrator. Tidhold now asks for the password again. All the confirmed defects are
**fixed in version 0.15.0**, except a few limits kept on purpose and listed in the [progress note](../progress.md).

Before 0.17.0, a reviewer who did not know the project looked for any way Tidhold Sync could lose data. It found one serious
flaw: when an external or network disk went away during a synchronisation and lost its last writes, an older version of a
file could replace the newer one on the server. It is **fixed in version 0.17.0**. The rest of the code was not read again
that way for this version.

Before 0.18.0, the whole code was read again by an AI that knew nothing of the project, and a second reviewer looked at
requests that arrive at the same moment. The defects about access:

- The sessions of a disabled account could stay open for a while, live discussions included.
- A sign-in waiting for its second factor stayed valid for up to five minutes after a change of password.
- A drop link that closed while files were arriving still took them.
- Tidhold Sync could send files the user had left out, when a file on the server took the name of their folder.

The confirmed defects, these and those about failures, are **fixed in version 0.18.0**, except a few limits kept on purpose
and listed in the [progress note](../progress.md).

For 0.19.0, only what had changed was read again. The trial of the update had shown that after a restore stopped half-way, the
server could start again with files missing, which Tidhold Sync would have taken for deleted. The review found more ways to get there,
such as a restart of the machine. All of them are **closed in version 0.19.0**.

Before 0.20.0, the whole code was read again by an AI that knew nothing of the project. It looked at requests that arrive at the same
moment and at operations that stop halfway. The defects about access and availability:

- An account deleted while its session was still open could stop the server by turning notifications on. The server then
  restarted by itself.
- An administrator whose role was taken back during an emergency lockdown kept their open session and app passwords.
- Many passwords sent at once to a public link could pass the limit of tries.

The others could make files unavailable or spoil a backup, for example after a restore that stopped halfway. The confirmed defects
are **fixed in version 0.20.0**, except the limits listed in the [progress note](../progress.md). One of them let an
account hold up to about twice its quota with unfinished uploads. It is fixed in version 0.21.0.

If your files are on such a disk and you run Tidhold Sync older than 0.17.0, update it.
If you run a version older than 0.20.0, [update your server](installation.md).

## What these results do not tell

- **There was no outside audit.** No company or independent researcher has examined Tidhold.
- **No alert does not prove there is no flaw.** Tools find what they know how to look for.
- **Your installation matters as much as the software.** The proxy, the system and the backups are yours to protect. See
  [Harden a Tidhold server](hardening.md).
- **Tidhold Sync is covered in part only.** The routes it uses on the server are tested as the others, and its code was
  read by the same tools. The application itself is still on trial.

If you find a flaw, the [security policy](../../SECURITY.md) explains how to report it in private.
