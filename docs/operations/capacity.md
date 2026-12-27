# Performance and hardware sizing

[Documentation](../README.md) · [Version française](capacity.fr.md)

This page tells what a Tidhold server can carry on a given machine, and which part of the machine runs out first. The
figures come from load tests run on Tidhold 0.7.1-alpha.0.13 (commit c104263, with the fixes described at the end) on
22 December 2026. They are measured, not estimated. The way they were measured, and what they leave out, is described
below so that you can judge how far they apply to your machine.

## In short

- **A container with 1 processor and 512 MB of memory is enough for a family.** On the reference profile (1 processor,
  512 MB, a disk limited to 30 MB/s), 25 people browsing photos at the same time get their pages in less than half a
  second, 40 sign-ins per second pass without waiting, 400 open chat tabs receive each message in less than 10 ms, and
  200 WebDAV clients that check for changes every 5 seconds get their answer in less than 300 ms.
- **The disk runs out first, well before the processor.** On that profile the processor stays below 20 % while people
  browse. The photos they open come from the disk once they no longer fit in memory, and a 30 MB/s disk serves about ten
  full-size photos per second.
- **Memory beyond what Tidhold needs becomes a disk cache.** The Tidhold process itself uses about 240 MB, and at most
  450 MB at the heaviest load on one processor (520 MB on four, which run more requests at once). The rest of the memory holds recently read files, so that a second look at a photo does
  not touch the disk. With 1 GB instead of 512 MB, 100 people browse in less than 300 ms instead of 8 seconds.
- **The processor sets the limit for sign-ins and for files sent from memory.** One processor accepts about 45 sign-ins
  per second (Argon2id) and sends about 780 MB/s of a file it already holds in memory.
- **The machine the tests ran on has much more memory, but each server was limited.** Every server ran in a container
  with its own memory limit, checked before each run. The memory of the test machine does not show in these figures.

## How it was measured

### The test machine

An AMD Ryzen 7 5700X (8 cores, 16 threads) with 32 GB of memory and an NVMe disk, under Docker Desktop on Windows 11
(WSL 2, Linux 6.18, cgroup v2). The server ran in a Debian 12 container built from the self-contained Linux archive, the
way `get-tidhold.sh` installs it. The load came from [k6](https://k6.io) 2.4.0 in another container, on other processors
than the server's, so that the load generator never took processor time from the server. Chat was measured by a small
Node.js program, because k6 cannot read server-sent events without an extension.

### The data

Before each run, 100 accounts were created through the API. Each one holds 30 small notes and 6 photos of 4000 × 3000
pixels (about 3 MB each, with their thumbnails already made). Ten accounts also hold a 100 MB file. Every run starts from
the same copy of this data, with the system's file cache emptied, so that no run benefits from the previous one.

### The scenarios

Each scenario raises the load by steps of 30 to 45 seconds. A step passes when 95 % of the answers arrive within the
target (500 ms for pages, 1 second for chat delivery) and less than 1 % of the requests fail.

| Scenario | What each simulated person does |
|----------|--------------------------------|
| Browsing | Every 5 seconds, one page out of four: the home folder, the photo folder with its 6 thumbnails, a full-size photo, or the notes folder with one note. |
| Sign-ins | A new sign-in at a fixed rate per second, from a new address each time. |
| Uploads | Sends a 64 MB file, again and again, as the web interface does (one request per file). |
| Downloads | Downloads one of the 100 MB files, again and again. |
| Sharing | Alternately downloads the photo folder as a ZIP archive, or opens a public link to it as a visitor: the page, the thumbnails, one photo and the archive. |
| WebDAV | Asks for the content of two folders every 5 seconds, the way a sync client watches for changes. |
| Chat | Keeps a chat tab open and writes a message every 20 seconds in a group of 5 people. Each message is timed from the moment it is sent to the moment every member's tab receives it. |
| Mixed | A realistic mix: everyone browses and has the chat open, half of them sync by WebDAV, one in ten uploads a photo every 20 seconds and one in twenty downloads a large file every 30 seconds. |
| Endurance | The mixed scenario with 20 people for one hour, to see whether memory keeps growing. |

### The limits, and how each one was checked

| Limit | How it was applied | How it was checked before the figures were kept |
|-------|-------------------|-----------------------------------------------|
| Processors | `docker run --cpus` and `--cpuset-cpus`, on separate physical cores | `cpu.max` of the container, and `openssl speed` with 1 then 4 processes: 4 processes reach the speed of 1 |
| Memory | `docker run --memory`, without swap | `memory.max` and `memory.swap.max` of the container |
| Disk | `docker run --device-read-bps` and `--device-write-bps` on the data disk | `io.max` of the container, then `dd` with direct I/O on the data directory: 31 MB/s written and 32 MB/s read for a 30 MB/s limit |
| Network | `tc` token bucket on the network interface of the server and of the load generator | Download of a 100 MB file through a public link, timed with `curl` |

A limit that could not be checked would have been left out of this page. All four applied.

### What differs from a real server

- **No TLS.** The load generator talks to Tidhold the way Nginx Proxy Manager does, in plain HTTP with the
  `X-Forwarded-Proto` header. The cost of encryption falls on the proxy, which was not measured. On a machine where the
  proxy runs on the same processor as Tidhold, count some processor time for it during large transfers.
- **A faster processor.** Limiting a container to one processor gives it one processor of the test machine, a recent
  desktop processor. It does not reproduce a slower processor. Compare your processor with the command below before you
  apply the processor figures to your machine.
- **A raised request limit.** All the simulated people come from a few accounts and addresses, so
  `Tidhold:RateLimiting:PermitLimit` was raised for the tests. With the default limit, a real person never comes close to
  it.
- **Thumbnails without a sandbox.** The test container has no bubblewrap, so thumbnails were made without it, which
  costs slightly less than with the sandbox.
- **Office previews not measured.** LibreOffice was not installed, so the conversions of
  [previews](previews.md) are not counted.

## Reference profile: 1 processor, 512 MB, disk at 30 MB/s

This is a Proxmox LXC container like the one Tidhold was designed for.

| Scenario | Within the targets | Beyond | First limit reached |
|----------|-------------------|--------|---------------------|
| Browsing | 25 people (21 requests per second), 95 % of the pages in 78 ms | 50 people: 0.7 to 4.3 s depending on the run | Memory used as file cache, then disk reads |
| Sign-ins | 40 per second, 95 % in 127 ms | 160 per second asked: 47 accepted, the others refused with 503 after 5 s | Processor (100 %) |
| Uploads | 1 to 8 at once, no error | | Disk writes: 33 to 36 MB/s in total, whatever the number of uploads |
| Downloads | The same file to 1 or 2 people: 780 MB/s | 4 to 16 different files at once: 30 to 35 MB/s in total | Processor for a file in memory, disk for the others |
| Sharing | 8 visitors at once: link page in 134 ms, ZIP archive of 19 MB in 2.5 s | 16 visitors: link page in 226 ms, archive in 4.9 s | None full: the archives wait on each other (processor at 43 %) |
| WebDAV | 200 clients, 95 % in 286 ms | 400 clients: 546 ms | Not reached: the processor stays at 21 % |
| Chat | 400 open tabs, 95 % of the messages delivered in 8 ms, none lost | Not reached | |
| Mixed | 5 people: pages in 298 ms. 10 people: 533 ms | 20 people: pages in 957 ms | Disk reads, taken by the large downloads |

During these runs the Tidhold process stayed at 260 to 450 MB of resident memory. The container used its whole 512 MB,
the rest being file cache that the system gives back when the process needs it. No request failed and the journal
showed no SQLite `database is locked` error.

The first WebDAV step (25 clients) answered in 840 ms for 95 % of the requests, slower than the next steps. WebDAV
answers give the space each account uses. The server measures it once per account after a start, which a 30 MB/s disk
makes slow, and keeps the result for the next requests.

### Endurance

20 people on the mixed scenario for one hour, on the reference profile: 64,040 requests, none failed. 95 % of the pages
arrived in 28 ms, the chat in 52 ms and the WebDAV answers in 23 ms, because the photos of 20 people fit in the file
cache. The processor stayed at 6 %. The resident memory of Tidhold was 240 MB in the first six minutes and 242 MB in the
last six, with a peak at 254 MB. The memory the process allocated itself grew from 128 MB to 154 MB in the first half
hour, then by 3 MB in the second: it levels off and does not leak.

## One parameter at a time

Each profile below changes one limit of the reference profile and keeps the others.

### Processors: 1, 2 or 4

| | 1 processor | 2 processors | 4 processors |
|---|---|---|---|
| Sign-ins accepted per second, at most | 47 | 106 | 122 |
| 40 sign-ins per second: 95 % accepted in | 127 ms | 19 ms | 19 ms |
| 80 sign-ins per second: 95 % accepted in | refusals begin | 27 ms | 23 ms |
| Folder listing during 320 sign-ins per second: 95 % in | 57 ms | 16 ms | 10 ms |
| Browsing: people with 95 % of the pages under 500 ms | 25 | 25 (50 people: 586 ms) | 50 |
| WebDAV, 400 clients: 95 % of the answers in | 546 ms | 295 ms | 190 ms |
| Chat, 400 open tabs: 95 % of the messages delivered in | 8 ms | 7 ms | 21 ms |
| ZIP archives for 16 visitors at once: 95 % ready in | 4.9 s | 5.1 s | 4.6 s |

![Browsing by processor count](../images/capacity/browse-by-cpu.svg)

![Sign-ins by processor count](../images/capacity/signin-rate.svg)

More processors help the work that is pure computation: sign-ins and the WebDAV answers. They do little for browsing,
because the photos still come from the same 30 MB/s disk. Sign-ins stop at 122 per second on 4 processors because
Tidhold computes at most 2 password hashes at once (`Tidhold:Passwords:MaximumConcurrentHashes`), which keeps a burst of
sign-ins within 512 MB.

Beyond these rates, the first runs refused no sign-in with 503. The sign-ins waited, up to 27 seconds at 320 asked per
second, and the other requests waited with them. This was fixed (see the end of this page). Since then, on the reference
profile, the sign-ins beyond what the processor can check are answered 503 with `Retry-After` once
`Tidhold:Passwords:MaximumHashWait` (5 seconds) has passed, and browsing goes on during the burst. One person listed a
folder every half second during each burst:

| Sign-ins asked per second | 40 | 160 | 320 |
|---|---|---|---|
| Accepted per second, before the fix | 40 | 63 | 38 |
| Accepted per second, after | 40 | 47 | 43 |
| Accepted: 95 % in, before the fix | 67 ms | 11 s | 25 s |
| Accepted: 95 % in, after | 127 ms | 5.0 s | 5.0 s |
| Refused with 503, after (none before): 95 % in | none refused | 5.0 s | 5.1 s |
| Folder listing during the burst: 95 % in, before the fix | 50 ms | 9.4 s | 6.9 s |
| Folder listing during the burst: 95 % in, after | 29 ms | 48 ms | 57 ms |

Under such a burst one processor now accepts about 45 sign-ins per second instead of 63. The rest of its time goes to the
refused sign-ins and to the other requests. The table of processors above was measured after the fix. On one
processor a sign-in takes longer at a calm rate
(127 ms at 40 per second), because each password check now runs on its own thread so that the rest of the server stays
responsive. With 2 processors or more this costs nothing visible.

### Memory: 256 MB, 512 MB, 1 GB, 2 GB

**256 MB is too little.** Light use works: 25 people browsing (232 ms), 40 sign-ins per second, 1 to 4 uploads, 10
people on the mixed scenario. Heavier load got Tidhold stopped by the system for lack of memory four times: at 100 people
browsing, at 8 uploads at once, at 8 downloads at once and at 40 people on the mixed scenario. The system restarts it,
but the requests under way fail. Give the server 512 MB at least.

| | 512 MB | 1 GB | 2 GB |
|---|---|---|---|
| Browsing, 100 people: 95 % of the pages in | 8.6 s | 263 ms | 338 ms |
| Browsing, 200 people: 95 % of the pages in | 18 s | 583 ms | 706 ms |
| 16 downloads of different 100 MB files at once, in total | 34 MB/s | 426 MB/s | 1,007 MB/s |
| Mixed: people with 95 % of the pages under 500 ms | 5 | 5 | 80 |
| Highest resident memory of Tidhold | 446 MB | 400 MB | 417 MB |

![Browsing by memory](../images/capacity/browse-by-memory.svg)

Tidhold itself does not use the extra memory: its resident size stays between 400 and 450 MB at the heaviest load. The
system fills the rest with the files read most recently. With 1 GB, most of the photos being viewed stay in memory and the
30 MB/s disk is hardly read. With 2 GB, the ten 100 MB files fit too, and downloads come from memory at the speed of the
processor.

### Disk: 30 MB/s, 100 MB/s, no limit

| | 30 MB/s | 100 MB/s | No limit (NVMe) |
|---|---|---|---|
| Browsing, 100 people: 95 % of the pages in | 8.6 s | 342 ms | 294 ms |
| Browsing, 200 people: 95 % of the pages in | 18 s | 924 ms | 680 ms |
| 8 uploads of 64 MB at once, in total | 36 MB/s | 84 MB/s | 258 MB/s |
| 16 downloads of different 100 MB files at once, in total | 34 MB/s | 107 MB/s | 699 MB/s |
| Mixed, 80 people: 95 % of the pages in | 25 s | 423 ms | 403 ms |

![Browsing by disk speed](../images/capacity/browse-by-disk.svg)

![Large files by disk speed](../images/capacity/transfer-by-disk.svg)

The disk is the first limit of the reference profile. At 100 MB/s, a single processor serves 100 people browsing and
80 people on the mixed scenario. Without a disk limit, uploads and downloads stop at the processor: one processor
receives about 250 MB/s and sends about 700 to 900 MB/s.

### Network: 10, 100 and 1000 Mbit/s

| | 10 Mbit/s | 100 Mbit/s | 1000 Mbit/s |
|---|---|---|---|
| Downloads in total (16 at once) | 1.4 MB/s | 13.6 MB/s | 34.5 MB/s (disk) |
| Uploads in total | 1.4 MB/s | 14.7 MB/s | 35.8 MB/s (disk) |
| A single download of a file in memory | 1.4 MB/s | 14 MB/s | 114 MB/s |
| Browsing, 10 people: 95 % of the pages in | 20.7 s | 120 ms | Not measured |

![Downloads by network speed](../images/capacity/download-by-network.svg)

The network limits only what it carries: transfers stop at the speed of the link, as expected. A full-size photo of 3 MB
takes 2.5 seconds on a 10 Mbit/s link, so browsing a photo folder feels slow over such a link whatever the server. The
shaper used for the tests drops packets as soon as its 50 ms queue is full, which is harsher than most real links. At
10 Mbit/s with 20 people or more on the mixed scenario, 1.5 to 5 % of the requests failed because their connection timed
out. The response times measured at 10 and 100 Mbit/s are therefore pessimistic, and the throughputs hold.

On a home connection, the upload speed of the connection is what visitors from outside get for downloads.

## Typical machines

Three machines from the same runs, each with every limit applied at once. The network was limited to 1 Gbit/s on the two
larger ones.

| | Proxmox LXC (reference) | Small VPS | NAS or mini PC |
|---|---|---|---|
| Processors, memory, disk | 1, 512 MB, 30 MB/s | 1, 1 GB, 150 MB/s | 4, 4 GB, 150 MB/s |
| Browsing: people with 95 % of the pages under 500 ms | 25 | 100 (339 ms) | 200 (359 ms) |
| Mixed scenario: 95 % of the pages for 80 people | 25 s | 480 ms | 464 ms |
| 8 uploads at once, in total | 36 MB/s | 125 MB/s | 118 MB/s |
| 16 downloads at once, in total | 34 MB/s | 146 MB/s | 146 MB/s |
| Chat, 400 open tabs: 95 % of the messages delivered in | 8 ms | 9 ms | 6 ms |
| Highest resident memory of Tidhold | 446 MB | 423 MB | 450 MB |
| First limit | Disk | Network (1 Gbit/s) for transfers | Network (1 Gbit/s) for transfers |

The VPS and the NAS move large files at the same speed: about 120 MB/s, which is what a 1 Gbit/s link carries. The four
processors of the NAS show in browsing, where they serve twice as many people. The sign-in, sharing and WebDAV scenarios
were not run on these two profiles, to keep the campaign short. The processor section above gives their figures.

Beyond 100 people on the VPS and 200 on the NAS, browsing slows down while the processor works a quarter of the time and
the disk hardly reads. These tests did not find which part waits. Below these numbers, the answers stay fast.

## What runs out first

| Machine | First limit | What to change |
|---------|-------------|----------------|
| Slow disk (30 MB/s) and 512 MB | Disk reads once the photos being viewed no longer fit in memory | 1 GB of memory, or a faster disk |
| Fast disk, 1 processor | The processor, for large transfers (about 250 MB/s received, 800 MB/s sent) and for sign-ins (about 45 per second) | More processors |
| Slow network | The network, for transfers and full-size photos | Nothing on the server |
| 256 MB of memory | Memory: the system stops Tidhold under load | 512 MB at least |

No run reached a SQLite lock: the journal showed no `database is locked` error in any profile whose journal was kept
(all but the endurance run and the 100 MB/s disk profile, whose journals were lost by a fault of the test script).

## Measure your own machine

### Processor

This command is in every Debian installation. It hashes with one processor core for 3 seconds:

```sh
openssl speed -seconds 3 -bytes 16384 sha512
```

Read the last number of the last line, in thousands of bytes per second. The test machine, limited to one processor, gives
about 815,000 (815 MB/s). A processor that gives half of it computes password hashes and archives about half as fast, so
divide the sign-in and transfer figures above by two. It does not change the disk and memory figures.

### Disk

Run these commands in the data directory (`/var/lib/tidhold` by default) when the server is quiet. They write then read
1 GB without going through the system's file cache, then delete the file:

```sh
cd /var/lib/tidhold
dd if=/dev/zero of=ddtest bs=1M count=1024 oflag=direct status=progress
dd if=ddtest of=/dev/null bs=1M iflag=direct status=progress
rm ddtest
```

`fio` gives a closer view of photo browsing, which reads many files of a few megabytes:

```sh
apt install fio
fio --name=photos --directory=/var/lib/tidhold --rw=randread --bs=1M --size=1G --direct=1 --runtime=30 --time_based
rm /var/lib/tidhold/photos.0.0
```

Then compare with the tables above. A disk at 30 MB/s matches the reference profile, a disk at 100 MB/s the 100 MB/s
profile.

## What was not measured

- **Encryption by the proxy**, as said above.
- **Office previews**, which need LibreOffice.
- **A slower processor.** The figures come from one recent processor core. See the processor command above.
- **Swap.** The containers had none. With swap, a server short of memory slows down instead of being stopped.
- **More than 100 accounts and 400 chat tabs.** The chat never slowed down within these numbers, so its limit is above.
- **Real phones and browsers.** k6 sends the same requests as the web interface, but it does not render pages or decode
  photos.

## Fixes made during these tests

- **Large uploads could get the server stopped for lack of memory.** On the reference profile, after people had browsed
  and signed in, two uploads of 64 MB at once filled the 512 MB with data waiting for the 30 MB/s disk, and the system
  stopped Tidhold. Tidhold now waits for the disk after every 8 MB of an upload
  (`Tidhold:Files:FlushToDiskBytes`), so an upload holds at most that much memory waiting for the disk. The same runs
  then completed without errors.
- **An interrupted upload was logged as a server error.** A client that left in the middle of an upload (a phone that
  loses its network, for example) produced an error in the journal, which counted towards the error alert of the
  administrator. It is now answered with 400 and no error is logged.
- **A burst of sign-ins was never refused and held up every other request.** There were two causes. The wait for a
  password hash computation started only once the sign-in held the lock of its account. These locks let one sign-in per
  account at a time reach the computations, so that wait never ran out, while the other sign-ins queued in the locks
  without limit. And the computations ran on the threads of the .NET thread pool, which keeps two or three threads on one
  processor. While both computed, every other request waited in its queue, up to 3,500 work items. The wait now counts
  from the arrival of the sign-in, and each computation runs on a thread of its own (ADR 0043).

## Run the tests again

`scripts/Test-Load.ps1` builds the server, starts it in a container with the chosen limits, creates the accounts,
checks that each limit applies, runs the scenarios of `tests/load` and writes the results under
`<ARTIFACTS_ROOT>/Tidhold/load/<profile>`. It needs Docker. For example, the reference profile, then a short check:

```powershell
./scripts/Test-Load.ps1 -ProfileName reference -Cpus 1 -MemoryMegabytes 512 -DiskMegabytesPerSecond 30
./scripts/Test-Load.ps1 -ProfileName smoke -Quick
```

`scripts/Render-CapacityCharts.ps1` draws the charts of this page from those results. Neither script is part of
`verify.ps1`: a full profile takes about 30 minutes.
