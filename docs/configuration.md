# Configuration reference

[Documentation](README.md) · [Version française](configuration.fr.md)

Every value an administrator may need to change is a setting. Tidhold reads them, in increasing priority, from:

1. `appsettings.json` next to the executable, which lists every setting with its default value;
2. `appsettings.<Environment>.json`, if present;
3. the file named by the `TIDHOLD_SETTINGS` environment variable, outside the releases so that updates keep it (`/etc/tidhold/tidhold.json` with the provided service). The server does not start if the variable names a missing file;
4. environment variables, with `__` in place of `:` (for example `Tidhold__Storage__DataDirectory=/var/lib/tidhold`);
5. command-line arguments (`--Tidhold:Storage:DataDirectory=/var/lib/tidhold`).

Tidhold checks the settings when it starts. A missing or invalid value stops the start with a message that names the setting.

Durations use the `[d.]hh:mm:ss` format: `00:01:00` is one minute, `365.00:00:00` is 365 days. In the administration, a
duration without a colon is refused, since `60` alone means 60 days, and an interval or a timeout cannot exceed 24 days.

## Storage

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Storage:DataDirectory` | none, required | Folder where Tidhold keeps its data. Created at start if missing. The start stops if it cannot be written. |
| `Tidhold:Storage:MinimumFreeSpaceMegabytes` | `1024` | Below this free space on the disk of the data folder, `/health/ready` reports `Degraded`. `0` turns the warning off. |

## Database

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Database:FileName` | `tidhold.db` | SQLite database file inside the data folder. A name only, without folder. If the file disappears while the server runs, `/health/ready` reports `Unhealthy` and no empty database is created in its place. |
| `Tidhold:Database:BackupDirectory` | `backups` under the data folder | Where the database is copied before an update changes its schema. Put it on another disk to survive the loss of the data disk. |
| `Tidhold:Database:BackupsToKeep` | `10` | Copies kept. The oldest are deleted after each new copy. At least `1`, since the copy is what allows a rollback. |

## Accounts

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Accounts:PasswordMinimumLength` | `12` | Shortest password accepted. No rule on digits or symbols: length protects better. At least `8`. |
| `Tidhold:Accounts:PasswordMaximumLength` | `1024` | Longest password accepted, which bounds the time spent hashing a hostile request. Cannot be lower than `PasswordMinimumLength`. |
| `Tidhold:Accounts:UserNameMaximumLength` | `64` | Longest user name accepted, from `1` to `256`. |
| `Tidhold:Accounts:DisplayNameMaximumLength` | `100` | Longest display name accepted. |
| `Tidhold:Accounts:RequestBodyLimit` | `16384` | Largest request body, in bytes, accepted by the sign-in, setup and account endpoints. A larger request gets `413`. At least `1024`. |
| `Tidhold:Accounts:SessionLifetime` | `14.00:00:00` | A session ends after this time without any request. Each request extends it. |
| `Tidhold:Accounts:SessionValidationInterval` | `00:01:00` | How often a session is checked against its account, so a password change or "sign out everywhere" ends the other sessions within this delay. `00:00:00` checks every request. At most five minutes, so a stolen administrator session cannot raise it to outlive "sign out everywhere". A session older than a lockdown or the recovery of its account is checked on its next request whatever this value is (ADR 0040). |
| `Tidhold:Accounts:CookieNamePrefix` | `__Host-tidhold` | Start of the cookie names. Two instances on the same host name (different ports) need different prefixes. Letters, digits, `-` and `_` only. Keep `__Host-` so browsers enforce secure cookies. |
| `Tidhold:Accounts:AuthenticatorIssuer` | `Tidhold` | Name the authenticator app shows next to the account. |
| `Tidhold:Accounts:RecoveryCodeCount` | `10` | Single-use recovery codes given when the authenticator app is turned on or the codes are renewed. |
| `Tidhold:Accounts:SecondFactorTimeout` | `00:05:00` | Time allowed between the password and the code of a sign-in. After it, the password is asked again. |
| `Tidhold:Accounts:InvitationLifetime` | `7.00:00:00` | How long the link that lets a new user choose their first password stays valid. |
| `Tidhold:Accounts:ResetLinkLifetime` | `1.00:00:00` | How long a password reset link stays valid. Issuing a new link cancels the previous one. |
| `Tidhold:Accounts:SetupCodeFile` | `setup-code` under the data folder | While no account exists, the server writes here the code required to create the first administrator, and also to its log. The file is deleted once the administrator exists. |

## Administration

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Administration:AllowedNetworks` | empty | Networks in CIDR form, such as `192.168.1.0/24`, that administration answers from. When set, this list wins over the administration list of the **Allowed networks** tab, which is then shown read-only. Empty leaves that tab in charge, and an empty tab allows every network. The address checked is the client address after the trusted proxies (see [Reverse proxy](#reverse-proxy)). Administration also requires an administrator signed in with two factors, whatever this setting. |
| `Tidhold:ApiDocument:Enabled` | `false` | Publishes the OpenAPI document of the server at `/api/admin/openapi.json`, behind the same checks as administration. Meant for test instances, where the [security test suite](operations/security-tests.md) turns it on. Leave it off in production. |

With the default empty list, administration is reachable from the Internet and protected by the administrator's two factors only. Behind a reverse proxy, this setting only works once the proxy is declared in the [Reverse proxy](#reverse-proxy) settings: otherwise every request seems to come from the proxy's own address, which is usually inside a private network, and the restriction lets everyone in.

## Block list

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:BlockList:MaximumEntries` | `10000` | Networks the block list may hold. Administrators add them from the administration screen. The list is kept in memory and checked before any other processing of a request. Expired entries are removed when a new one is added. |
| `Tidhold:BlockList:MaximumDuration` | `365.00:00:00` | Longest duration an administrator may give a block. A block without a duration lasts until it is removed. |
| `Tidhold:BlockList:PurgeInterval` | `01:00:00` | Time between two passes that delete the expired entries, automatic bans included. At least one minute. |

## Automatic bans

An address locked out by the [sign-in protection](#sign-in-protection) again and again is put on the block list for a
while, as an automatic entry. It shows in **Administration > Blocked networks**, marked automatic, with the lockouts
behind it. An administrator lifts it like any other entry. Each ban writes an `address-banned` event to the security log
and an entry in the activity feed of every administrator.

Tidhold never bans the loopback address, a declared proxy (see [Reverse proxy](#reverse-proxy)), or an address inside
one of the allowed networks lists. The address counted is the client address after the trusted proxies. These settings
apply at once.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:AutoBan:Enabled` | `true` | Bans an address on its own when it is locked out again and again. |
| `Tidhold:AutoBan:LockoutsBeforeBan` | `3` | Address lockouts, within `Window`, that ban the address. An IPv6 address is counted with its network, as the sign-in protection does. At least 1. |
| `Tidhold:AutoBan:Window` | `1.00:00:00` | Time within which the lockouts must happen. The count is kept in memory, so a restart starts it again. |
| `Tidhold:AutoBan:Duration` | `30.00:00:00` | How long an automatic ban lasts. The ban is kept in the database and survives a restart. |
| `Tidhold:AutoBan:TrackedAddresses` | `10000` | Addresses whose lockouts are remembered. Past it, the address whose last lockout is oldest is forgotten. |
| `Tidhold:AutoBan:MaximumEntries` | `2000` | Automatic bans the block list may hold at once. Strictly below `Tidhold:BlockList:MaximumEntries`, so that administrators always have room: a client with many addresses, such as a whole IPv6 /48, cannot fill the list. When it is reached, the security log gets one `automatic-ban-limit-reached` event and no more bans are added until some end or are lifted. |
| `Tidhold:AutoBan:QueueCapacity` | `1000` | Lockouts waiting to be counted. A lockout that finds the queue full is not counted, and the address stays locked out as before. Read at start. |

## Allowed networks

**Administration > Allowed networks** holds two lists, kept in the database:

- **Administration**: when not empty, administration answers only to these networks. `Tidhold:Administration:AllowedNetworks`
  wins over it when set.
- **Signed-in area**: when not empty, sign-in, the interface, the API and WebDAV answer only to these networks. Public
  link pages and drop links under `/s/`, the health checks and the files those pages load stay open to everyone. The
  server's own host also reaches `/` and `/api/account/security`, which `tidholdctl` checks after an update, but only
  when the request carries no forwarded header. A proxy on the same host that is not declared therefore gets no pass.

A list whose stored entries cannot be read, after a change made in the database by hand, stays closed to every other
network, and the server log names the entry. `tidholdctl allowed-networks clear` empties it.

A change asks the administrator for their password and second factor again, as a sensitive setting does. It is written
to the security log as an `allowed-networks-changed` event and appears in the activity feed of the other
administrators. A list that would leave out the administrator's own address is refused. An administrator locked out
from a new address runs `tidholdctl allowed-networks clear` on the server (see [Release control tool](#release-control-tool)).

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:AllowedNetworks:MaximumEntries` | `100` | Networks one list may hold. At least 1. |
| `Tidhold:AllowedNetworks:ClearRequestFile` | `clear-allowed-networks` | File that `tidholdctl allowed-networks clear` writes. At its start, the server empties the lists the file names, writes it to the security log, then deletes the file. A relative path is inside the data directory. |

## Emergency

`tidholdctl lockdown` and `tidholdctl recover-admin` leave a request in the data directory and restart the server, which
applies it at its start, then deletes it. A request the server cannot apply, such as a recovery for an account that does
not exist, is renamed with the `.refused` extension and the server log says why. On Linux, the server also refuses a
request that is a link, that root does not own, or that its group or other accounts can change. This applies to the
request of `tidholdctl allowed-networks clear` too. See [If the server was compromised](operations/emergency.md).

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Emergency:LockdownRequestFile` | `lockdown` | Name of the file that `tidholdctl lockdown` writes in the data directory. It holds `start` or `lift`. A file name only, without a folder. |
| `Tidhold:Emergency:AdministratorRecoveryRequestFile` | `recover-administrator` | Name of the file that `tidholdctl recover-admin` writes in the data directory. It names the account and holds the hash of the link and its end. A file name only, without a folder. |
| `Tidhold:Emergency:MaximumRecoveryLinkLifetime` | `1.00:00:00` (one day) | Longest time a recovery link may still work when the server reads its request. A longer link is refused. Longer than zero. |

## Migration from Nextcloud

`tidholdctl import-nextcloud` leaves a request in the data directory and restarts the server, which creates the account
and its invitation link, imports the calendars and address books the request carries, then writes what it did next to the
request, with the `.result` extension, and deletes the request. The server checks the request as it checks those of
`tidholdctl recover-admin`. See [Move from Nextcloud](guides/nextcloud-migration.md).

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Migration:NextcloudImportRequestFile` | `import-nextcloud` | Name of the file that `tidholdctl import-nextcloud` writes in the data directory. A file name only, without a folder. |
| `Tidhold:Migration:MaximumRequestBytes` | `67108864` (64 MiB) | Largest request the server reads, in bytes, with the calendars and address books it carries. A larger request is refused. Above zero. |

## Files

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Files:PortableNames` | `true` | Refuses file and folder names that Windows or an SMB share would refuse (`< > : " \| ? *`, a final dot or space, device names such as `CON`), so that data can move to any disk. On Windows the colon is refused even when this is `false`. |
| `Tidhold:Files:MaximumPathLength` | `1024` | Longest path inside a home, in characters, between 1 and 32767. Each name is also limited to 255 bytes. |
| `Tidhold:Files:MaximumUploadBytes` | `10737418240` | Largest file one upload may send, in bytes (10 GiB by default). Nginx Proxy Manager must accept bodies this large too (`client_max_body_size`). |
| `Tidhold:Files:TransferBufferBytes` | `81920` | Buffer that moves an upload from the network to the disk, between 4096 and 4194304 bytes. Each running upload holds one. |
| `Tidhold:Files:FlushToDiskBytes` | `8388608` | While an upload arrives, the server waits for the disk to hold each such number of bytes (8 MiB) before it reads more. Without this wait, a network faster than the disk fills the memory with data waiting for the disk, and a server with little memory is stopped by the system. Between 65536 and 1073741824. |
| `Tidhold:Files:FreeSpaceCheckBytes` | `67108864` | While an upload arrives, the free space of its disk is read again after each such number of bytes (64 MiB). An upload that would leave less than `Tidhold:Storage:MinimumFreeSpaceMegabytes` stops with 507. |
| `Tidhold:Files:MaximumConcurrentUploadsPerUser` | `4` | Uploads one user may run at the same time. More are refused with 429. |
| `Tidhold:Files:MaximumListingEntries` | `10000` | Most entries one folder listing returns, folders first then by name. The listing says when more exist. |
| `Tidhold:Files:DefaultLocationFolder` | `files` | Folder of the first storage location, created on first use. A relative path is taken from `Tidhold:Storage:DataDirectory`. Must name a folder inside the data directory. Used only while no storage location exists. |
| `Tidhold:Files:DefaultLocationName` | `Default` | Name shown for the first storage location. |
| `Tidhold:Files:LocationNameMaximumLength` | `64` | Longest storage location name, between 1 and 64. |
| `Tidhold:Files:HomeArchiveName` | `Files` | Name of the archive when a user downloads their whole home, without `.zip`. The archive of any other folder takes the folder's name. |
| `Tidhold:Files:ArchiveCompressionLevel` | `Fastest` | Compression of folder archives: `Fastest`, `Optimal`, `SmallestSize` or `NoCompression`. Photos and videos are already compressed, so `Fastest` gives nearly the same size for little processor time. |

## Text editor

The **Edit** button of a file opens it in the browser's text editor, for the extensions listed below (ADR 0044). The editor shows the file as plain text, and a Markdown file can be previewed. The preview never runs HTML or scripts. Saving sends the tag of the version that was opened: when someone changed the file meanwhile, the save is refused and the editor asks whether to reload the file or keep the text typed.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:TextEditor:Extensions` | `.txt`, `.text`, `.md`, `.markdown`, `.csv`, `.tsv`, `.log`, `.ini`, `.conf`, `.cfg`, `.json`, `.yaml`, `.yml`, `.toml`, `.xml` | Extensions of the files the editor opens, each starting with a dot. Only `.md` and `.markdown` get a preview. A new text file named without an extension gets the first one of the list. |
| `Tidhold:TextEditor:MaximumBytes` | `1048576` | Largest file the editor opens, in bytes (1 MiB), between 1 and 67108864. The whole file is held in the browser while it is edited. |

## Trash

A deleted file or folder goes to its owner's trash, in a `trash` folder of the storage location that held it (ADR 0019). Entries deleted by a user of a share go to the trash of the share's owner. A deleted calendar or address book stays in the database, marked, and appears in the same trash with the same retention and purge (ADR 0048).

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Trash:RetentionDays` | `30` | Days a deleted entry stays in the trash before it is deleted for good, between 1 and 3650. The trash takes disk space until then. |
| `Tidhold:Trash:PurgeInterval` | `01:00:00` | Time between two passes that delete the expired entries. At least one minute. |
| `Tidhold:Trash:MaximumListedItems` | `1000` | Most entries the trash lists, newest first, between 1 and 100000. The filter by name searches the whole trash, beyond this limit. Emptying the trash deletes all of them, in batches of this size. |
| `Tidhold:Trash:PurgeBatchSize` | `500` | Expired entries a pass of the purge reads from the database at a time, between 1 and 100000. |

## Search

The search field of the top bar finds files and folders whose name holds the text, whatever its case, in the user's home and in what is shared with them (ADR 0030). Links are not followed. The search reads the disk at each request. The limits keep one search from keeping it busy.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Search:MinimumQueryLength` | `2` | Fewest characters searched, between 1 and 255. |
| `Tidhold:Search:MaximumQueryLength` | `255` | Most characters searched, between the minimum and 255. Also the limit of the filter of the trash. |
| `Tidhold:Search:MaximumResults` | `200` | Most results returned, between 1 and 10000. The answer says when more were found. |
| `Tidhold:Search:MaximumScannedEntries` | `1000000` | Most files and folders read for one search, between 1 and 10000000. The answer says when the search stopped early. |
| `Tidhold:Search:MaximumConcurrentPerUser` | `3` | Searches one user may run at the same time, between 1 and 100. More are refused with 429. |

## Protected folders

The owner of a folder can protect it on the site. What it holds can then be neither changed nor deleted, whatever the way in, and new files are accepted (ADR 0076). Unlocking it asks for the password, and for the second factor when the account has one.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:ProtectedFolders:UnlockDuration` | `00:30:00` | How long a folder stays unlocked, between one minute and one day. |
| `Tidhold:ProtectedFolders:MaximumPerAccount` | `100` | Most folders an account can protect, between 1 and 1000. |

## Versions

When a file is replaced, by an upload with **Replace**, by WebDAV or by restoring a version, its previous content is kept as a version in the trash folder of its storage location (ADR 0028). The file panel lists the versions, downloads, restores or deletes them. A restore keeps the current content as a version too. Versions follow a file that is moved or renamed, are deleted with it, count in the storage of the file's owner, and are deleted by the same purge as the trash. A version that would not fit in the owner's quota is not kept: the file is replaced without one.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Versions:Enabled` | `true` | Whether replacing a file keeps its previous content. Versions already kept stay until they expire. |
| `Tidhold:Versions:RetentionDays` | `30` | Days a version is kept, between 1 and 3650. |
| `Tidhold:Versions:MaximumPerFile` | `10` | Most versions kept for one file, between 1 and 1000. The oldest goes when a new one is kept. |

## Quotas

An administrator can limit the storage of each account (ADR 0021). The usage of an account is its home plus its trash and the versions of its files. Files uploaded into a share count against the share's owner. An upload that would go over the limit is refused with `507`. The administration sets a limit per account, which replaces the default: a number of bytes, or 0 for no limit.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Quotas:DefaultBytes` | `0` | Limit in bytes of the accounts that have none of their own. 0 means no limit. Cannot be negative. |
| `Tidhold:Quotas:UsageCacheDuration` | `00:05:00` | How long the measured usage of an account is reused before its home is walked again. Uploads raise the cached value and deleting trash entries for good drops it, so the next check measures again. Files added on the disk outside Tidhold are counted once it expires. 0 measures on every upload. |

## Moving homes

An administrator can move a user's home to another storage location (ADR 0013). The home is read-only during the move. The target must keep `Tidhold:Storage:MinimumFreeSpaceMegabytes` free once the home is copied.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:HomeMoves:CopyBufferBytes` | `1048576` | Buffer used to copy each file and read it back for the SHA-256 check, between 4096 and 4194304 bytes. One move runs at a time, so one buffer is used. |
| `Tidhold:HomeMoves:MaximumPasses` | `3` | Copies of the home before the move gives up: after the first copy, the files changed meanwhile (by a write that started before the move) are copied again, until nothing changed. At least 1. |
| `Tidhold:HomeMoves:ProgressSaveInterval` | `00:00:02` | Shortest time between two saves of the bytes copied, which the administration screen shows. Greater than zero. |
| `Tidhold:HomeMoves:MaximumListedMoves` | `50` | Most moves the administration lists, newest first, between 1 and 1000. |

## Shares

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Shares:DirectoryQueryMinimumLength` | `2` | Fewest characters a user types to search for people and groups to share with, so that one request cannot list every account. |
| `Tidhold:Shares:DirectoryQueryMaximumLength` | `64` | Longest search text. Must be at least `DirectoryQueryMinimumLength`. |
| `Tidhold:Shares:DirectorySearchLimit` | `30` | Directory searches one user may run per `DirectorySearchWindow`. More answer 429. At least 1. |
| `Tidhold:Shares:DirectorySearchWindow` | `00:01:00` | Window over which `DirectorySearchLimit` is counted. Greater than zero. |
| `Tidhold:Shares:DirectoryMaximumResults` | `20` | Most accounts, and most groups, one search returns, between 1 and 1000. Disabled accounts and the person searching are never returned. |

## Public links

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:PublicLinks:DefaultLifetime` | `7.00:00:00` | Expiry the interface proposes for a new link. At least one day and at most `MaximumLifetime`. |
| `Tidhold:PublicLinks:MaximumLifetime` | `90.00:00:00` | Longest time a public link may stay valid. Its creator picks an expiry within it. Greater than zero. |
| `Tidhold:PublicLinks:PasswordMinimumLength` | `8` | Shortest link password, at least 1. |
| `Tidhold:PublicLinks:PasswordMaximumLength` | `128` | Longest link password, at least `PasswordMinimumLength`. |
| `Tidhold:PublicLinks:MaximumDownloadLimit` | `100000` | Highest download limit a link may carry, at least 1. |
| `Tidhold:PublicLinks:MaximumLinksPerUser` | `500` | Links one user may have at once, expired ones not counted. At least 1. |
| `Tidhold:PublicLinks:UnlockLifetime` | `01:00:00` | How long a correct link password keeps the link open in the visitor's browser. Greater than zero. |
| `Tidhold:PublicLinks:RobotsTag` | `noindex, nofollow` | Value of the `X-Robots-Tag` header on link pages, so that search engines do not list them. |
| `Tidhold:PublicLinks:UnlockMaxFailures` | `10` | Wrong passwords on one link, from any addresses, before the link refuses passwords for `UnlockLockoutDuration`. At least 1. |
| `Tidhold:PublicLinks:UnlockLockoutDuration` | `00:15:00` | How long a link refuses passwords after `UnlockMaxFailures`. Failures older than this are forgotten. Greater than zero. |
| `Tidhold:PublicLinks:MaximumListedLinks` | `1000` | Links the **Public links** page shows at most, expired ones included. Those that expire last are kept, so links that still work come first. At least 1. |
| `Tidhold:PublicLinks:TrackedLinks` | `10000` | Links whose password failures are counted at once in memory. Beyond it, new links are counted once others go quiet. At least 1. |
| `Tidhold:PublicLinks:MaximumDropMegabytes` | `10240` | Most a drop link may receive in all, in megabytes. Also what a drop link gets when its creator sets no amount. At least 1. |
| `Tidhold:PublicLinks:MaximumDropFiles` | `100` | Files a visitor may send through a drop link at once. At least 1. |
| `Tidhold:PublicLinks:MaximumDropFilesPerLink` | `1000` | Files a drop link may receive in all, whatever their size. At least `MaximumDropFiles`. |
| `Tidhold:PublicLinks:MaximumConcurrentDropsPerLink` | `2` | Sends one drop link receives at once. Visitors never use the owner's own upload slots. At least 1. |
| `Tidhold:PublicLinks:UnlockFormMaximumBytes` | `4096` | Largest password form a visitor may post, in bytes. At least 64. |
| `Tidhold:PublicLinks:ExpiredLinkRetention` | `30.00:00:00` | How long an expired link stays on the **Public links** page, where its owner can extend it, before the server deletes it. Between zero and 3650 days. Zero deletes a link at the first pass after it expires. Only the link goes: the files of the folder, those received through a drop link included, stay. |
| `Tidhold:PublicLinks:ExpiredLinkCleanupInterval` | `01:00:00` | Time between two passes that delete the links expired for longer than `ExpiredLinkRetention`. At least one minute. Read at start. |
| `Tidhold:PublicLinks:ExpiredLinkCleanupBatchSize` | `500` | Most expired links deleted in one statement, between 1 and 100000, so that a long backlog never holds the database for long. |

## Thumbnails

Thumbnails of images, made with libvips (ADR 0011).

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Thumbnails:Size` | `256` | Largest width and height of a thumbnail, in pixels. Smaller images are not enlarged. From 16 to 2048. |
| `Tidhold:Thumbnails:Quality` | `75` | WebP quality of the thumbnails, from 1 to 100. |
| `Tidhold:Thumbnails:Extensions` | `.jpg`, `.jpeg`, `.png`, `.webp`, `.gif`, `.tif`, `.tiff`, `.avif` | File name extensions the interface asks thumbnails for. Other files keep their icon. Each starts with a dot. |
| `Tidhold:Thumbnails:Loaders` | `VipsForeignLoadJpegSource`, `VipsForeignLoadPngSource`, `VipsForeignLoadWebpSource`, `VipsForeignLoadNsgifSource`, `VipsForeignLoadTiffSource`, `VipsForeignLoadHeifSource` | libvips loaders allowed to read a source. libvips picks the loader from the content, whatever the name: a file whose loader is not listed gets no thumbnail. |
| `Tidhold:Thumbnails:SourceMaximumBytes` | `104857600` (100 MiB) | Largest source file read for a thumbnail, in bytes. |
| `Tidhold:Thumbnails:MaximumPixels` | `40000000` | Largest source image read for a thumbnail, in pixels (width times height), checked before decoding. Progressive JPEG, interlaced PNG and some TIFF are decoded whole, about 3 bytes per pixel: this bounds the memory of one thumbnail (about 120 MB by default). |
| `Tidhold:Thumbnails:MaximumConcurrent` | `1` | Thumbnails made at once. Each costs a few MB of memory. At least 1. |
| `Tidhold:Thumbnails:MaximumWaiting` | `64` | Requests that may wait for a thumbnail. Beyond it the server answers 503 and the file keeps its icon. At least 0. |
| `Tidhold:Thumbnails:BusyRetryAfter` | `00:00:05` | Time a client is asked to wait (Retry-After) when every thumbnail slot is busy. |
| `Tidhold:Thumbnails:LibvipsThreads` | `1` | Threads libvips uses for one image. More is faster and uses more memory. |
| `Tidhold:Thumbnails:SandboxCommand` | empty | Full path of a program that runs the thumbnail process inside a sandbox, such as `/usr/local/bin/tidhold-thumbnail` (bubblewrap, set by `get-tidhold.sh` when the server can create sandboxes). It gets the server program and its arguments, the work folder last. Empty runs the thumbnail process directly, still apart from the server. The server does not start when the path names no file. |
| `Tidhold:Thumbnails:Timeout` | `00:00:30` | Time the thumbnail process of one image may take. Beyond it the process is stopped and the file keeps its icon. |
| `Tidhold:Thumbnails:OutputMaximumBytes` | `1048576` (1 MiB) | Largest thumbnail kept from the thumbnail process, in bytes. What the process leaves is checked as hostile: anything larger, not a regular file or not a WebP image is refused and the file keeps its icon. |
| `Tidhold:Thumbnails:CacheMaximumBytes` | `1073741824` (1 GiB) | Size the thumbnail cache is trimmed to, least recently used first, in bytes. |
| `Tidhold:Thumbnails:CacheTrimInterval` | `01:00:00` | Time between two trims of the thumbnail and document caches. |

## Previews

PDF previews of documents, shown by the browser's own PDF viewer (ADR 0011) or, on a phone and in the installed app, by Tidhold's (ADR 0058). Office documents need LibreOffice. See the
[previews guide](operations/previews.md).

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Previews:PdfExtensions` | `.pdf` | Extensions of files shown as they are, after checking that they start like a PDF. Each starts with a dot. |
| `Tidhold:Previews:ConvertedExtensions` | `.doc`, `.docx`, `.odt`, `.rtf`, `.xls`, `.xlsx`, `.ods`, `.ppt`, `.pptx`, `.odp` | Extensions of documents converted to PDF by LibreOffice, when `LibreOfficePath` is set. Each starts with a dot. |
| `Tidhold:Previews:LibreOfficePath` | empty | Full path of the LibreOffice program (`soffice`), or of a sandboxing wrapper. Empty turns conversions off. When set, it must name an existing file, or the server does not start. |
| `Tidhold:Previews:ConversionTimeout` | `00:01:00` | Longest time a conversion may take. LibreOffice is then stopped and the document has no preview. |
| `Tidhold:Previews:MaximumConcurrentConversions` | `1` | Conversions run at once. Each LibreOffice costs 100 to 200 MB of memory. At least 1. |
| `Tidhold:Previews:MaximumWaiting` | `8` | Requests that may wait for a conversion. Beyond it the server answers 503. At least 0. |
| `Tidhold:Previews:BusyRetryAfter` | `00:00:10` | Time a client is asked to wait (Retry-After) when every conversion slot is busy. |
| `Tidhold:Previews:SourceMaximumBytes` | `52428800` (50 MiB) | Largest document converted, in bytes. |
| `Tidhold:Previews:OutputMaximumBytes` | `104857600` (100 MiB) | Largest PDF kept from a conversion, in bytes. A small compressed spreadsheet can turn into a huge PDF. Larger ones are dropped and the document has no preview. |
| `Tidhold:Previews:CacheDirectory` | empty | Folder of the cache of thumbnails and converted documents, as a full path. Empty means `cache` in the data directory. It can be deleted at any time. It holds previews of every user's files: no storage location may contain it. |
| `Tidhold:Previews:CacheMaximumBytes` | `1073741824` (1 GiB) | Size the cache of converted documents is trimmed to, least recently used first, in bytes. |

## Groups

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Groups:NameMaximumLength` | `64` | Longest group name, between 1 and 256. Names are compared without regard to case. |

## Passkeys

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Passkeys:ServerDomain` | empty | Domain the passkeys are bound to, such as `cloud.example.org`. Empty uses the host name of each request. Changing it later makes the existing passkeys unusable. |
| `Tidhold:Passkeys:AuthenticatorTimeout` | `00:05:00` | Time the browser leaves the user to answer the phone or security key. Browsers may ignore it. |
| `Tidhold:Passkeys:NameMaximumLength` | `64` | Longest passkey name, such as "Phone". |
| `Tidhold:Passkeys:MaximumPerUser` | `20` | Passkeys one account may hold. |

## Passwords

Account and link passwords are hashed with Argon2id (ADR 0043). Each hash keeps the cost it was made with, so a change of
cost applies to new passwords and to each existing one at its next successful check.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Passwords:HashMemoryMegabytes` | `19` | Memory one hash computation fills, between 1 and 1024 megabytes. More memory makes each guess of a stolen hash dearer. |
| `Tidhold:Passwords:HashIterations` | `2` | Passes of Argon2id over that memory, between 1 and 16. Each pass adds time to every sign-in. |
| `Tidhold:Passwords:MaximumConcurrentHashes` | `2` | Hash computations that may run at once, at least 1. Each one holds `HashMemoryMegabytes` while it runs: the default keeps a burst of sign-ins under 40 MB. Read at start. |
| `Tidhold:Passwords:MaximumHashWait` | `00:00:05` | How long a sign-in or a password change waits for a free computation, counted from its arrival: the time spent behind other checks of the same account or address counts too. After it, the server answers `503` with `Retry-After`, and nothing is counted against the account or the address. |
| `Tidhold:Passwords:LegacyHashCheckInterval` | `00:05:00` | How often Tidhold counts the accounts that still hold a password hash written before Argon2id, zero or more. While one remains, the answer to an unknown user name also takes the time of such a check, so response times do not tell which accounts exist. |
| `Tidhold:Passwords:BusyWarningInterval` | `00:01:00` | Shortest time between two warnings in the journal saying that the server answered `503` because every hash computation stayed taken, greater than zero. The requests refused in between are counted in the next warning, so a flood of sign-ins does not fill the journal. |
| `Tidhold:Passwords:RefuseLeakedPasswords` | `true` | Refuses a new account or link password found in the list of about 100,000 leaked passwords shipped with Tidhold, whatever its case. No outside service is asked. |

## Sign-in protection

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:SignInProtection:AccountMaxFailures` | `5` | Failed sign-ins in a row that lock an account. |
| `Tidhold:SignInProtection:AccountLockoutDuration` | `00:05:00` | First lockout of an account. Each new lockout doubles it, until a successful sign-in. An administrator can unlock an account. |
| `Tidhold:SignInProtection:AddressMaxFailures` | `20` | Failed sign-ins from one client address, whatever the accounts tried, that lock the address. IPv6 clients are counted per `Tidhold:RateLimiting:Ipv6PrefixLength` network. |
| `Tidhold:SignInProtection:AddressLockoutDuration` | `00:05:00` | First lockout of an address. Each new lockout doubles it. A locked address gets `429` with `Retry-After`. |
| `Tidhold:SignInProtection:MaximumLockoutDuration` | `1.00:00:00` | Longest lockout. An address without failure for this long starts again from the first duration. |
| `Tidhold:SignInProtection:TrackedAddresses` | `10000` | Client addresses remembered in memory. When all are locked, new addresses are not counted, but their failures still reach the security log and fail2ban. |

## Reverse proxy

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:ReverseProxy:KnownProxies` | empty | IP addresses of the proxies allowed to send `X-Forwarded-For` and `X-Forwarded-Proto`, such as Nginx Proxy Manager. |
| `Tidhold:ReverseProxy:KnownNetworks` | empty | Same, as CIDR ranges (`172.18.0.0/16`). |
| `Tidhold:ReverseProxy:ForwardLimit` | `1` | Number of proxies in front of Tidhold, counted from the closest one. Set `2` for a CDN in front of Nginx Proxy Manager, and declare both. |

While both are empty, forwarded headers are ignored and every request is counted against the address of its TCP connection. If an undeclared address sends `X-Forwarded-For`, Tidhold writes one warning naming it: behind a proxy, that address must be declared, otherwise all clients share one limit.

## Rate limiting

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:RateLimiting:PermitLimit` | `300` | Requests per window. Signed-in requests are counted per account, others per client address. An administrator can give an account its own limit (Administration > Users > Request limit). Applies at once when changed in the administration. |
| `Tidhold:RateLimiting:SyncPermitLimit` | `3000` | Requests per window that the computers and applications of an account send through Tidhold Sync and WebDAV. Counted apart, so that a large synchronisation does not close the browser of the same person. An account's own limit applies here too when it is below `PermitLimit`, or above this value. Applies at once when changed in the administration. |
| `Tidhold:RateLimiting:Window` | `00:01:00` | Length of the window. A refused client gets `429` with `Retry-After` set to this length in seconds. |
| `Tidhold:RateLimiting:ExemptPaths` | empty | Path prefixes never limited, each starting with `/`. Health checks are limited like any path by default, since the proxy makes them reachable from the Internet. An empty entry or `/` alone stops the start. |
| `Tidhold:RateLimiting:Ipv6PrefixLength` | `64` | IPv6 clients are counted per network of this prefix length, since a home connection receives a whole /64 and could rotate addresses. |

## Session keys

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:DataProtection:KeysDirectory` | `keys` under the data folder | Keys that protect sign-in cookies, anti-forgery tokens, account links and unlocked public links. They outlive restarts, updates and rollbacks. Losing them signs everyone out and voids the links sent. Only the service account can read them. Keep them in the backups of the data folder. Must be an absolute path. Tidhold does not start if the folder cannot be written. |

## Security log

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Security:LogFile` | `logs/security.log` under the data folder | File read by fail2ban or CrowdSec. See [fail2ban](operations/fail2ban.md). |
| `Tidhold:Security:MaximumPathLength` | `256` | Longest request path kept in a line, counted after percent-encoding, so a client cannot fill the disk with long URLs. |
| `Tidhold:Security:EventInterval` | `00:01:00` | Requests refused by the rate limiter or from a locked address are written once per client and per interval. Failed sign-ins and setup codes are always written, since fail2ban counts each one. `00:00:00` writes every event. |
| `Tidhold:Security:TrackedClients` | `10000` | Clients remembered for the interval. When all are recent, events of new clients are still written. |
| `Tidhold:Security:QueueCapacity` | `1000` | Lines waiting for the disk. Beyond it new lines are dropped, and the application log reports how many. |

## Health checks

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Health:CacheDuration` | `00:00:05` | How long a healthy readiness answer is reused, so polling does not repeat disk work. `00:00:00` turns the cache off. |
| `Tidhold:Health:StorageProbeTimeout` | `00:00:10` | Longest wait for one storage location to answer in the `storage-locations` check. A location that does not answer in time is reported as Degraded, so a network disk that hangs does not hang the checks. Must be positive. |

## Chat

The chat module lets accounts talk to each other and to their groups (ADR 0026). New messages reach the open pages through a stream of server-sent events on `/api/chat/events`. Behind Nginx Proxy Manager the server already asks the proxy not to buffer it, so no option is needed there. Switched off, the module maps no route and the interface hides it.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Chat:Enabled` | `true` | Whether the chat runs. A change applies after a restart. |
| `Tidhold:Chat:MessageMaximumLength` | `4000` | Most characters of a message, spaces at both ends removed, between 1 and 20000. |
| `Tidhold:Chat:TitleMaximumLength` | `100` | Most characters of the name of a conversation, between 1 and 200. |
| `Tidhold:Chat:MaximumMembers` | `50` | Most accounts in a conversation, its creator included. At least 2. |
| `Tidhold:Chat:PageSize` | `50` | Messages returned by one request. Older ones load when the reader scrolls up. At least 1. |
| `Tidhold:Chat:StreamLifetime` | `00:15:00` | Time after which the server closes a stream of events. The page opens a new one at once, which checks the session again, so a session revoked elsewhere stops receiving messages within this time. |
| `Tidhold:Chat:KeepAliveInterval` | `00:00:25` | Time between two empty events on an idle stream. Keep it below the read timeout of the proxy in front, 60 seconds for nginx. |
| `Tidhold:Chat:MaximumListedConversations` | `200` | Conversations listed, those with the latest messages first. At least 1. |
| `Tidhold:Chat:RequestBodyLimit` | `32768` | Largest chat request body, in bytes. Must hold `MessageMaximumLength` six times over plus 1024, since JSON can take six bytes per character. The server refuses to start otherwise. Read at start. |
| `Tidhold:Chat:MaximumStreamsPerUser` | `4` | Streams one account may hold open at once, one per open tab or device. A further one is refused with `429`, and the page tries again later. Over HTTP/1.1 a browser opens at most six connections to a site, so many open tabs can hold them all: keep HTTP/2 on in the proxy. |
| `Tidhold:Chat:StreamBufferSize` | `100` | Messages kept for a stream that reads slowly. Older ones are dropped and the page reloads the conversation. |
| `Tidhold:Chat:RetentionDays` | `0` | Days a message is kept before the server deletes it, between 0 and 3650. 0 keeps every message. Nobody else can delete a message, not even its author. Conversations stay when their last message goes (ADR 0036). |
| `Tidhold:Chat:RetentionBatchSize` | `1000` | Most messages deleted in one statement, between 1 and 100000, so that a long backlog never holds the database for long. |
| `Tidhold:Chat:RetentionInterval` | `01:00:00` | Time between two passes that delete the expired messages. At least one minute. Read at start. |
| `Tidhold:Chat:Directory` | `Everyone` | Who a person can start a conversation with or invite (ADR 0038). `Everyone` lists every active account. `SharedGroups` lists only the people who share at least one group with them. The same list serves to choose who to share with (ADR 0072). When `Tidhold:Chat:Enabled` is `false`, sharing offers only the people who share a group. Disabled and deleted accounts never appear. Presence is shown only to the people listed. Sensitive, since `Everyone` makes every name visible to every account. |
| `Tidhold:Chat:MaximumListedPeople` | `500` | Most people the list of a new conversation, or of a share, shows, in alphabetical order. At least 1. |
| `Tidhold:Chat:PresenceOnlineWindow` | `00:02:00` | A person shows as online when a page of theirs reported in within this time. Must be positive. |
| `Tidhold:Chat:PresenceAwayWindow` | `00:15:00` | A person shows as away, past the online window, when a page of theirs reported in within this time, and offline after it. Must be longer than `PresenceOnlineWindow`. |
| `Tidhold:Chat:PresenceHeartbeatInterval` | `00:01:00` | Time between two reports from a visible page, which marks its account as present. Must be positive and shorter than `PresenceOnlineWindow`, so that an open page never shows as away. |

## API

The API lets a script or a program such as Home Assistant reach Tidhold under `/api/v1/`, with a personal API token sent as `Authorization: Bearer` (ADR 0041, guide in [api.md](api.md)). Each person makes their tokens on the Account page, with the rights they need and an end date. A token never reaches the administration or the security of an account. An administrator makes the tokens of a service account in the user details panel. A wrong, expired or revoked token counts against the address like a wrong sign-in (see Sign-in protection) and is logged as `api-token-rejected`, which the shipped fail2ban filter reads. The lockdown of the server revokes every token.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:ApiTokens:MaximumPerAccount` | `20` | Tokens one account may hold. At least 1. |
| `Tidhold:ApiTokens:MaximumLifetimeDays` | `365` | Longest lifetime, in days, a token may be given, between 1 and 3650. Every token has an end. |
| `Tidhold:ApiTokens:NameMaximumLength` | `100` | Most characters of the name of a token, between 1 and 200. |
| `Tidhold:ApiTokens:MaximumNetworks` | `20` | Most networks one token may be limited to, between 1 and 64. |
| `Tidhold:ApiTokens:LastUsedUpdateInterval` | `00:05:00` | How often the last use of a token is written, so a script that sends many requests does not write the database each time. Not negative. |

## WebDAV

WebDAV lets a computer or a phone app mount the files of the account's home as a network drive, at `https://<your domain>/dav/` (ADR 0027). It signs in with an app password made on the Account page, never with the account password, and an app password for files opens nothing but `/dav/`, `/dav-shares/` and `/dav-sync/` (see Synchronisation). An app password for calendars and contacts opens none of them (see Calendars and contacts). An app password limited to one folder opens that folder only, shown as the top of `/dav/`, and none of the shares, nor the quota of the account (ADR 0044). If the folder is deleted or replaced, the password opens nothing from then on, even when a folder appears again at the same place. A wrong app password counts against the address like a wrong sign-in (see Sign-in protection) and is logged as `app-password-failed`, which the shipped fail2ban filter reads. Deleted entries go to the trash. A locked entry cannot be changed by another client until the lock is released or expires (ADR 0029). Each file has an entity tag that changes with its content: a client that sends `If-Match` with the tag it read gets `412` when the file changed since, and `If-None-Match: *` refuses to replace an existing file. A folder's tag does not change with the files inside it, so a folder answers `412` to any `If-Match` but `*`. Switched off, the module maps no route and the Account page hides app passwords.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Dav:Enabled` | `true` | Whether WebDAV runs. A change applies after a restart. |
| `Tidhold:Dav:MaximumAppPasswords` | `20` | App passwords one account may hold. At least 1. |
| `Tidhold:Dav:NameMaximumLength` | `100` | Most characters of the name of an app password, between 1 and 200. |
| `Tidhold:Dav:LastUsedUpdateInterval` | `00:05:00` | How often the last use of an app password is written, so a client that sends many requests does not write the database each time. Not negative. |
| `Tidhold:Dav:MaximumListingEntries` | `10000` | Most entries a folder listing returns. WebDAV has no paging, so a larger folder is refused (status 507) rather than shown in part: a program that mirrors it would delete the rest. At least 1. |
| `Tidhold:Dav:LockTimeout` | `01:00:00` | Lifetime of a lock: while it lasts, other clients and the web interface cannot change the locked entry. Clients renew it before it ends, and an abandoned lock ends with it. At least one second. |
| `Tidhold:Dav:MaximumLocksPerAccount` | `1000` | Locks one account may hold at once. Past it, a new lock is refused with 503. At least 1. |
| `Tidhold:Dav:Realm` | `Tidhold` | Name the client shows when it asks for the user name and app password. Printable ASCII without quotes or backslashes. |

## Synchronisation

A synchronisation client keeps a folder of a computer the same as the account's files (ADR 0059). It signs in with an app password for files, writes through WebDAV, and uses `/dav-sync/` to list the files, to learn what changed since its last visit, to be told of a change at once, and to send a large file in parts that survive an interruption. The server notes each change made through Tidhold in a journal. A file changed directly on the server's disk is not in it, and clients find it when they list everything again. The module needs WebDAV.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Sync:Enabled` | `true` | Whether `/dav-sync/` answers. The journal is written either way, so that clients miss nothing while it is off. A change applies after a restart. |
| `Tidhold:Sync:JournalRetentionDays` | `90` | Days the journal is kept, between 1 and 3650. A computer switched off for longer lists every file again at its next visit. No file is lost or deleted for it. |
| `Tidhold:Sync:EntriesReadAtOnce` | `1000` | Files and folders a full listing describes before it sends them, between 1 and 100000. More make it a little faster and take more memory. |
| `Tidhold:Sync:MaximumChangesPerAnswer` | `1000` | Most changes one answer holds, between 1 and 100000. The client asks again for the rest. |
| `Tidhold:Sync:KeepAliveInterval` | `00:00:30` | Time between two empty events that keep an idle stream open through the proxies. At least one second. |
| `Tidhold:Sync:MaximumConcurrentListings` | `2` | Full lists of files one account may ask for at once, between 1 and 100. Each one reads every folder. As many comparisons of the content of a file may run besides. More are refused with 429. |
| `Tidhold:Sync:MaximumJournalLines` | `100000` | Most changes the journal keeps for one account, between 100 and 10000000. The oldest go first, and a computer that missed them lists every file again. |
| `Tidhold:Sync:MaximumPartBytes` | `33554432` | Largest part of a large file sent in several parts, in bytes, between 65536 and 1073741824. An interruption loses at most one part. |
| `Tidhold:Sync:MaximumPendingUploads` | `20` | Files one account may have half sent at once, between 1 and 10000. Their full size counts against the storage quota from the start. |
| `Tidhold:Sync:MaximumChoicesPerAccount` | `50` | Computers of one account whose exclusions are kept for its other computers, between 1 and 10000. Beyond it, the one silent for longest is forgotten. |
| `Tidhold:Sync:MaximumChoicesBytes` | `262144` | Most bytes the exclusions of one computer may take for one folder, between 1024 and 16777216. Longer ones are refused, and the other computers are not offered them. |
| `Tidhold:Sync:MaximumComputersPerAccount` | `20` | Computers of one account whose linked folders and settings are backed up. From 1 to 1000. Beyond that, the computer silent for longest is forgotten. |
| `Tidhold:Sync:MaximumComputerBytes` | `1048576` | Largest size, in bytes, of the linked folders and settings of one computer. From 1024 to 16777216. Longer ones are not backed up. |
| `Tidhold:Sync:ChoicesRetentionDays` | `365` | Days the exclusions, the linked folders and the settings of a computer are kept after its last word, between 1 and 3650. |
| `Tidhold:Sync:MaximumStreamsPerAccount` | `20` | Computers of one account that may wait for changes at once, between 1 and 1000. More are refused with 429. |
| `Tidhold:Sync:PendingUploadLifetime` | `3.00:00:00` | Time after its last part when an unfinished upload is deleted. At least one hour. |
| `Tidhold:Sync:StreamLifetime` | `01:00:00` | Time after which the server ends a stream of changes. The client opens another one at once. Not shorter than `KeepAliveInterval`. |

## Calendars and contacts

Each account has its calendars (events and tasks) and its address books, served over CalDAV and CardDAV to phones,
tablets and computers (ADR 0045). The module needs WebDAV switched on, since apps sign in with app passwords: only an
app password made for calendars and contacts opens them, and such a password opens no file. The first use makes a
calendar and an address book, named in the language of the account. More are created, renamed, deleted and shared
with accounts and groups on the **Calendars and contacts** screen, read only or read and write. Apps start from
`https://<your domain>/dav-principal/`, or find it from the server address through `/.well-known/caldav` and
`/.well-known/carddav`. Events, tasks and cards are kept in the database, as the apps sent them, and count in the
storage quota of the owner of their calendar or address book, whoever wrote them. A write past the quota is refused with
507. A repeating event is answered to every time range after its start, and the app works out which
occurrences fall inside. A body nested deeper than 32 elements is refused with 400 before it is read. A sync answers at
most `MaximumSyncResults` changes, then a 507 for the collection and a token from which the app asks for the rest. The
defaults fit a family: 10 000 events of 256 KiB at most in each calendar is far more than years of agenda, and a card
with a photo stays well under that size, while an account cannot fill the disk through its calendars. Switched off, the
module maps no route and the interface hides calendars and contacts.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Calendars:Enabled` | `true` | Whether calendars and contacts run. They also need `Tidhold:Dav:Enabled`. A change applies after a restart. |
| `Tidhold:Calendars:MaximumCollectionsPerAccount` | `50` | Calendars and address books one account may own, the two made at first use included. At least 2. |
| `Tidhold:Calendars:MaximumObjectsPerCollection` | `10000` | Events, tasks or cards one calendar or address book may hold. Past it, a new one is refused with 507. The deletions of as many past changes are kept for the devices that synchronise. At least 1. |
| `Tidhold:Calendars:MaximumObjectBytes` | `262144` | Largest event, task or card an app may store, in bytes. A larger one is refused with 413. At least 1024. Sensitive. |
| `Tidhold:Calendars:MaximumRequestBytes` | `1048576` | Largest XML request (PROPFIND, PROPPATCH, REPORT) an app may send, in bytes. A larger one is refused with 413. At least 1024. Sensitive. |
| `Tidhold:Calendars:MaximumMultigetHrefs` | `1000` | Most events or cards one multiget report may ask for. Past it, the report is refused with 403. At least 1. Sensitive. |
| `Tidhold:Calendars:MaximumSyncResults` | `500` | Most changes one sync answer holds, or fewer when the app asks for fewer. The app asks for the rest with the token of the answer. At least 1. Sensitive. |
| `Tidhold:Calendars:ObjectsPerRead` | `50` | Events, tasks or cards read from the database at once while an answer is written. A report holds at most this many objects in memory. Between 1 and 500. |
| `Tidhold:Calendars:ChangeRetentionDays` | `90` | Days a deleted event or card is remembered for the apps that sync changes. An app that comes back later is told to read the whole calendar again. 0 or more. |
| `Tidhold:Calendars:NameMaximumLength` | `100` | Most characters of the name of a calendar or an address book. Between 1 and 200. |
| `Tidhold:Calendars:MaximumImportBytes` | `10485760` | Largest `.ics` or `.vcf` file a user may import from the **Calendars and contacts** screen, in bytes. The file is held in memory while it is split. A larger one is refused with 413. At least 1024. Sensitive. |
| `Tidhold:Calendars:MaximumImportObjects` | `10000` | Most events, tasks or cards one imported file may hold. A file with more is refused with 413 before anything is stored. At least 1. Sensitive. |
| `Tidhold:Calendars:MaximumImportTextBytes` | `33554432` | Longest text the events of one imported file may take together, in bytes. Each event is stored with its own copy of the time zones it names, so the events take more room than the file, and they stay in memory until stored. A file that goes past it is refused with 413 before anything is stored. At least 1024. Sensitive. |

## Activity

Each account has an activity feed: files and folders shared with it, files someone else added or changed in what it shares, files received
through its drop links, and its links about to expire (ADR 0034). Users who give an e-mail address or an ntfy topic in
their account screen also receive a digest of the new entries. An e-mail address receives digests only once the user has
typed the code mailed to it. E-mail digests go through the mail server of
`Notifications:Email`. ntfy digests go to `NtfyServer`, the only address the server posts them to.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Activity:GroupingWindow` | `01:00:00` | Time within which files added by the same person to the same folder, or received through the same link, raise the count of one unread entry instead of adding entries. Not negative. `00:00:00` adds an entry each time. |
| `Tidhold:Activity:ExpiryNotice` | `1.00:00:00` | Time before its end at which a link is reported to its owner as about to expire, once per link. Not negative. |
| `Tidhold:Activity:RetentionDays` | `90` | Days an entry is kept. The scan deletes older ones. At least 1. |
| `Tidhold:Activity:MaximumListed` | `100` | Most entries the activity screen shows, newest first. At least 1. |
| `Tidhold:Activity:DigestMaximumEntries` | `20` | Most entries written in one digest. The others are counted in a last line. At least 1. |
| `Tidhold:Activity:BatchSize` | `500` | Links or entries handled by one statement of the scan. At least 1. |
| `Tidhold:Activity:ScanInterval` | `01:00:00` | Time between two scans for links about to expire and entries past the retention. Must be positive. Read at start. |
| `Tidhold:Activity:DeliveryInterval` | `00:05:00` | Time between two rounds of digests. Must be positive. Read at start. |
| `Tidhold:Activity:NtfyServer` | empty | Address of the ntfy server users' digests are posted to, for example `https://ntfy.sh`. A user only gives a topic name, letters, digits, `-` and `_`, and the digest goes to this address followed by the topic. Empty turns ntfy off for users. An http or https address without a query. Cannot be changed in the administration. |
| `Tidhold:Activity:NtfyTopicMinimumLength` | `20` | Fewest characters of a user's ntfy topic. Anyone who knows a topic of a public ntfy server can read it, so a long topic keeps the digests private. Between 1 and 64. |
| `Tidhold:Activity:EmailConfirmationLifetime` | `1.00:00:00` | Time a confirmation code e-mailed to a new address can be used. Must be positive. |
| `Tidhold:Activity:EmailConfirmationMaximumAttempts` | `5` | Wrong codes after which a confirmation code can no longer be used. At least 1. |
| `Tidhold:Activity:ConfirmationEmailsPerDay` | `3` | Confirmation e-mails one account can have sent in a day (UTC). Past it, saving a new address is refused until the next day. At least 1. |
| `Tidhold:Activity:DigestsPerDay` | `24` | Digests one channel sends to one account in a day (UTC). Entries past it wait for the next day. At least 1. |
| `Tidhold:Activity:MaximumDeliveryAttempts` | `10` | Failed sends in a row after which a channel gives up the entries it could not deliver. The journal says so once. At least 1. |
| `Tidhold:Activity:UsersPerRound` | `200` | Accounts served in one round of digests, those waiting longest first. At least 1. |
| `Tidhold:Activity:DeliveryParallelism` | `4` | Accounts whose digests are sent at the same time, so that a slow channel of one account does not hold up the others. At least 1. |
| `Tidhold:Activity:RecordTimeout` | `00:00:05` | Time given to writing an entry once the upload or drop it tells about is done. Past it the entry is dropped and logged, never the upload. Must be positive. |

## Notifications on devices

Accounts can receive a notification on their phone or browser for a new message, a folder shared with them, files added
to a shared folder and files received through a drop link (ADR 0055). Each person turns it on per device in their account
screen, and can turn each kind off. The server encrypts each notification for the device and signs it with its own key, so
the push service of the browser carries it without reading it. Web Push stays off until `Subject` is set. The server must
then reach the push services on the Internet: see [Notifications and alerts](operations/notifications.md).

| Setting | Default | Description |
| --- | --- | --- |
| `Tidhold:Push:Subject` | empty | Contact the push services may use about this server: `mailto:` followed by an address, or an `https` address. Empty turns notifications on devices off. Cannot be changed in the administration. |
| `Tidhold:Push:AllowedServiceHosts` | `fcm.googleapis.com`, `*.push.services.mozilla.com`, `web.push.apple.com`, `*.notify.windows.com` | Hosts of the push services the server posts to: Google (Chrome, Edge on Android), Mozilla (Firefox), Apple (Safari) and Microsoft (Edge on Windows). `*.example.com` stands for the hosts below `example.com`. A device whose push address is on another host is refused, so a user cannot make the server post anywhere else. Cannot be changed in the administration. |
| `Tidhold:Push:Proxy` | empty | Address of an HTTP proxy the notifications go through, such as `http://192.168.1.2:3128`, for a server that may not reach the Internet itself. An http address without a path. Empty connects directly. Read at start. Cannot be changed in the administration. |
| `Tidhold:Push:MaximumEndpointLength` | `2048` | Longest push address accepted from a browser, in characters. Between 64 and 4096. |
| `Tidhold:Push:MaximumDevicesPerUser` | `10` | Devices one account receives notifications on. Turning them on for one more device forgets the oldest. At least 1. |
| `Tidhold:Push:DeviceNameMaximumLength` | `100` | Longest device name kept, in characters. Between 1 and 256. |
| `Tidhold:Push:MaximumFailures` | `5` | Failed sends in a row after which a device is forgotten. A device the push service no longer knows is forgotten at once. At least 1. |
| `Tidhold:Push:TimeToLive` | `1.00:00:00` | Time a push service keeps a notification for a device that is switched off. Past it the notification is dropped. Cannot be negative. |
| `Tidhold:Push:SendTimeout` | `00:00:10` | Time one request to a push service may take. Must be positive. |
| `Tidhold:Push:SignatureLifetime` | `12:00:00` | Time the server's signature on a notification stays valid for the push service. Between a moment and a day, the most RFC 8292 allows. |
| `Tidhold:Push:MessagePreviewLength` | `120` | Characters of a message shown in its notification. 0 shows only who wrote, for people who do not want message text on a locked screen. Between 0 and 1000, so that a notification stays within the size push services accept. |
| `Tidhold:Push:TestInterval` | `00:01:00` | Shortest time between two test notifications of one account. Each test goes to all its devices, and push services throttle a server that posts too much. `00:00:00` lets every test through. Cannot be negative. |
| `Tidhold:Push:QueueSize` | `1000` | Notifications waiting to be sent. Past it new ones are dropped and logged, never the message or share they tell about. Read at start. At least 1. |
| `Tidhold:Push:Parallelism` | `4` | Notifications sent at the same time. Read at start. At least 1. |

## Notifications

Alerts reach the administrator by ntfy, by e-mail, by a webhook, or by several of them. With no channel set they are only written to the journal.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Notifications:CheckInterval` | `00:05:00` | Time between two runs of the health checks and of the error count. Must be positive. |
| `Tidhold:Notifications:RepeatInterval` | `06:00:00` | Time before the same alert is sent again while its problem lasts. An alert whose problem ended is sent at once if it comes back. |
| `Tidhold:Notifications:ErrorThreshold` | `20` | Errors logged within `ErrorWindow` that raise an alert. 0 turns this alert off. |
| `Tidhold:Notifications:ErrorWindow` | `00:10:00` | Time over which errors are counted. Must be positive. |
| `Tidhold:Notifications:Language` | `en` | Language of the alerts, a tag such as `en` or `fr`. English when there is no translation file for it (ADR 0031). |
| `Tidhold:Notifications:SendTimeout` | `00:00:15` | Longest time one channel may take to send an alert. Must be positive. |
| `Tidhold:Notifications:BackupMaximumAge` | `2.00:00:00` | Time without a backup that passed its check before the `backup` health check turns Degraded and raises an alert. 0 turns this alert off. A failed backup, or one whose check failed, is reported at once whatever this value (ADR 0050). |
| `Tidhold:Notifications:Ntfy:Url` | empty | Address of the ntfy topic, for example `https://ntfy.sh/my-topic`. Empty turns ntfy off. Must use https when `AccessToken` is set. |
| `Tidhold:Notifications:Ntfy:AccessToken` | empty | Access token of a protected topic. Never shown in the diagnostics. |
| `Tidhold:Notifications:Email:Host` | empty | Name of the mail server. Empty turns e-mail off. |
| `Tidhold:Notifications:Email:Port` | `587` | Port of the mail server: 587 for STARTTLS, 465 for TLS from the start. |
| `Tidhold:Notifications:Email:Security` | `StartTls` | `StartTls`, `SslOnConnect`, or `None`. With a password, only the first two are accepted. |
| `Tidhold:Notifications:Email:UserName` | empty | Account on the mail server. Empty sends without signing in. |
| `Tidhold:Notifications:Email:Password` | empty | Password of that account. Never shown in the diagnostics. |
| `Tidhold:Notifications:Email:From` | empty | Sender address of the alerts and of the users' activity digests. Required when `Host` is set. |
| `Tidhold:Notifications:Email:To` | `[]` | Addresses that receive the alerts. At least one is required when `Host` is set. |
| `Tidhold:Notifications:Webhook:Url` | empty | Address the alerts are posted to as JSON, for example a Home Assistant webhook. Empty turns the webhook off. Must be an absolute http or https address, without a user name, password or fragment. |
| `Tidhold:Notifications:Webhook:SigningSecret` | empty | Key of the HMAC-SHA256 signature sent in the `X-Tidhold-Signature` header. Empty sends no signature. |
| `Tidhold:Notifications:Webhook:ServerName` | empty | Name of this server in the `server` field of each alert, so that one receiver can tell servers apart. Empty uses the machine name. |
| `Tidhold:Notifications:Webhook:Attempts` | `3` | Tries for one alert, the first one included. From 1 to 10. Only a receiver that gives no answer, or answers 408, 429 or 5xx, is tried again. |
| `Tidhold:Notifications:Webhook:RetryDelay` | `00:00:01` | Wait between two tries. Cannot be negative. |
| `Tidhold:Notifications:Webhook:AttemptTimeout` | `00:00:04` | Longest time one try may take. Must be positive. `SendTimeout` still bounds all the tries of one alert together. |

## Settings changed in the administration

Most settings can also be changed in **Administration > Settings**. A value changed there is kept in the database and wins
over this file and over environment variables. Each setting has one of three levels (ADR 0037).

- **Settings file only.** The setting is shown read-only, with the reason it stays in the file, so that a stolen
  administrator session cannot use it to take over the server:
  - where data lives: `Storage`, `Database`, `DataProtection`, `Files:DefaultLocationFolder`, and every setting whose
    name ends in `Directory` or `File`;
  - who reaches the server: listening addresses, `ReverseProxy`, `Administration`, `SecurityHeaders`, `Hsts`,
    `Interface`, `ApiDocument`, `Accounts:CookieNamePrefix`, `Passkeys:ServerDomain`, `RateLimiting:ExemptPaths`,
    `RateLimiting:Ipv6PrefixLength` and `PublicLinks:RobotsTag`;
  - which programs the server runs and which files they read: `MediaTypes`, `Thumbnails:Loaders`,
    `Thumbnails:Extensions`, `Previews:ConvertedExtensions`, `Previews:PdfExtensions`, and every setting whose name ends
    in `Path` or `Command`;
  - where alerts and digests go: `Notifications:Ntfy`, `Notifications:Email`, `Notifications:Webhook`,
    `Activity:NtfyServer`, and every password, token and secret, which are only shown as set or not set;
  - how this screen works: this section.
- **Sensitive.** The setting weakens a protection when it is loosened: password lengths, session lifetimes, sign-in
  protection, rate limits, the lockout of public link passwords, the size limits and timeouts of thumbnails and
  previews, the block list limits, the automatic bans, the size of the allowed networks lists, the security log limits, the search for people, the people listed in the chat
  (`Chat:Directory`), request size limits and the alert thresholds. Also the settings that decide how long trash, versions, messages and activity are kept
  (`Trash:RetentionDays`, `Versions:RetentionDays`, `Versions:MaximumPerFile`, `Versions:Enabled`, `Chat:RetentionDays`,
  `Activity:RetentionDays`), since shortening one deletes the data of every user at the next purge. The settings screen marks it with a lock. Changing or resetting it asks the administrator for their
  password again, with the code of their authenticator app, or with a passkey when the account has no authenticator
  app. The confirmation lasts `ReauthenticationLifetime` for the session that gave it. A wrong password or code counts
  as a failed sign-in for the sign-in protection and fail2ban. Each change appears in the activity feed of every other
  administrator.
- **Plain.** Every other setting, changed without a new confirmation.

The same confirmation is asked before an administrator gives someone the administrator role, resets their second factors or
makes a link for a new password.

Every change or reset made from the screen, at any level, is written to the security log as a `setting-changed` event,
with the administrator, the setting and the old and new value. Passwords and tokens are never written.

Rate limits, quotas, the trash, synchronisation, public links, notifications, activity and automatic bans apply at once. Other settings, and
`Trash:PurgeInterval`, `Notifications:CheckInterval`, `Activity:ScanInterval` and `Activity:DeliveryInterval`, apply
after a restart.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Settings:IgnoreStored` | `false` | `true` ignores every value changed in the administration, for a server that no longer starts after a change. The values stay in the database and apply again once this is back to `false`. |
| `Tidhold:Settings:RestartExitCode` | `75` | Exit code of **Restart the server** in the administration. systemd starts the service again on any code but 0 (`Restart=on-failure`). Between 1 and 255. Many restarts in a row can reach the systemd start limit (`StartLimitBurst`), after which `systemctl restart tidhold` is needed. |
| `Tidhold:Settings:ReauthenticationLifetime` | `00:05:00` | Time during which an administrator who typed their password and second factor again may change sensitive settings in the same session, and any user their second factors. Greater than zero. |

## Kestrel

| Setting | Default | Description |
|---------|---------|-------------|
| `Kestrel:EndpointDefaults:SslProtocols` | `["Tls12", "Tls13"]` | TLS versions Kestrel accepts when it serves HTTPS itself. Behind Nginx Proxy Manager, Kestrel listens in plain HTTP on the loopback address and the proxy's own TLS settings apply. TLS 1.0 and 1.1 are broken. Leaving this empty lets the operating system choose, and some still offer them. |

## Interface

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Interface:AssetCacheDuration` | `365.00:00:00` | How long a browser keeps a file of the interface's `assets` folder without asking again. Their names change with each release, so a long duration never serves an old interface. The page itself, `robots.txt` and the icon are sent with `Cache-Control: no-cache`, so an update reaches browsers at once. |

The interface also serves a `robots.txt` that asks search engines to list nothing.

## Security headers

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:MediaTypes` | see `appsettings.json` | Extensions the browser shows or plays in place (gallery, viewer, public links), with the content type they are sent with. A value replaces the default, an empty value removes the extension. Only image, video and audio types are accepted, never SVG. The server refuses to start otherwise. |
| `Tidhold:SecurityHeaders` | see `appsettings.json` | Headers added to every response, one entry per header name. A value replaces the default, an empty value removes the header, a new name adds a header. |

The defaults also keep other sites from loading Tidhold's files (`Cross-Origin-Resource-Policy`) and turn off browser features Tidhold does not use, such as the camera or location (`Permissions-Policy`). Passkeys stay allowed. Every answer under `/api` is also marked `Cache-Control: no-store`, outside this setting, since it holds private data. The default `Content-Security-Policy` allows nothing from another origin. Loosening it lets a script injected in a page reach other sites.

## HSTS

Sent on HTTPS responses outside the `Development` environment.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Hsts:MaxAge` | `365.00:00:00` | How long browsers refuse plain HTTP for the domain. |
| `Tidhold:Hsts:IncludeSubDomains` | `false` | Applies the rule to every subdomain. Enable it only if all of them serve HTTPS. |
| `Tidhold:Hsts:Preload` | `false` | Allows submitting the domain to the browsers' preload list, which is hard to undo. |

## Release control tool

`tidholdctl` installs, checks and rolls back releases (ADR 0012). It reads `tidholdctl.json` next to it, then the file named by the `TIDHOLDCTL_SETTINGS` environment variable (`/etc/tidhold/tidholdctl.json` with the provided scripts), then environment variables. A missing or invalid value stops it with exit code 2 and a message that names the setting.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Releases:InstallDirectory` | `/opt/tidhold` | Folder that holds `releases/`, `current-release`, `previous-release` and `bin/`. The `bin/tidholdctl` script sets it to its own installation. |
| `Tidhold:Releases:ServerAddress` | `http://127.0.0.1:5000` | Address where the tool reaches the server for the health and smoke checks when `ServerSettingsFile` names no `Urls`. |
| `Tidhold:Releases:ServerSettingsFile` | `/etc/tidhold/tidhold.json` | The server's settings file. The tool checks the server at the first address of its `Urls`. An address on every interface (`0.0.0.0`, `*`, `+`, `[::]`) is reached through loopback. A `Urls` that is not an http or https address stops the tool. |
| `Tidhold:Releases:RestartCommand` | `["/usr/bin/systemctl", "restart", "tidhold"]` | Program, by its full path, and arguments that restart the service after a switch. They run without a shell. |
| `Tidhold:Releases:StopCommand` | `["/usr/bin/systemctl", "stop", "tidhold"]` | Program, by its full path, and arguments that stop the service before a database restore. |
| `Tidhold:Releases:StartCommand` | `["/usr/bin/systemctl", "start", "tidhold"]` | Program, by its full path, and arguments that start the service after a database restore. |
| `Tidhold:Releases:CommandTimeout` | `00:01:00` | Longest wait for a service command. Past it the command is stopped and the operation fails. |
| `Tidhold:Releases:ReadyTimeout` | `00:01:00` | Longest wait for `/health/ready` to answer 200 after a restart. The database migration runs during this wait. |
| `Tidhold:Releases:ReadyPollInterval` | `00:00:01` | Pause between two calls to `/health/ready`. |
| `Tidhold:Releases:RequestTimeout` | `00:00:10` | Longest wait for one HTTP answer during the checks. |
| `Tidhold:Releases:ReleasesToKeep` | `3` | Old releases that `prune` keeps besides the current and previous ones. |
| `Tidhold:Releases:MaximumArchiveSize` | `1073741824` (1 GiB) | Largest archive `update` copies, in bytes. Release archives are about 100 MB. The limit stops a file in the download folder from filling the disk. |
| `Tidhold:Releases:DatabaseFile` | `/var/lib/tidhold/tidhold.db` | Database that `rollback --restore-database` replaces. It must match the server's data folder and database file name. |
| `Tidhold:Releases:BackupDirectory` | `/var/lib/tidhold/backups` | Folder where the server writes its backups before a migration, read by `rollback --restore-database`. |
| `Tidhold:Releases:SigningKeyFile` | `/etc/tidhold/release-signing.pub` | Public key that must have signed `SHA256SUMS.txt`. `update` refuses any other release. The installation script writes it from the first archive and never replaces it. |
| `Tidhold:Releases:AllowedNetworksClearFile` | `/var/lib/tidhold/clear-allowed-networks` | Request that `allowed-networks clear` writes before restarting the server. It must match the server's data directory and `Tidhold:AllowedNetworks:ClearRequestFile`. |
| `Tidhold:Releases:LockdownRequestFile` | `/var/lib/tidhold/lockdown` | Request that `lockdown` writes before restarting the server. It must match the server's data directory and `Tidhold:Emergency:LockdownRequestFile`. |
| `Tidhold:Releases:AdministratorRecoveryRequestFile` | `/var/lib/tidhold/recover-administrator` | Request that `recover-admin` writes before restarting the server. It must match the server's data directory and `Tidhold:Emergency:AdministratorRecoveryRequestFile`. |
| `Tidhold:Releases:RecoveryLinkLifetime` | `00:30:00` | Time the link of `recover-admin` works, counted from when the command runs. Longer than zero and one day at most, the default of `Tidhold:Emergency:MaximumRecoveryLinkLifetime`. |
| `Tidhold:Releases:PublicAddress` | empty | Address people open Tidhold with, such as `https://cloud.example.org`. `recover-admin` prints its link after it. Empty prints the link without it, and you add the address yourself. |

## Backups

`tidholdctl backup` copies the database, the files of every storage location, the session keys and the settings to a backup folder, checks the copy, then removes the oldest ones (ADR 0050, [Backups](operations/backups.md)). These settings sit in the same files as those of the release control tool. They are checked by `backup`, `backup --list`, `backup --enable`, `backup --disable` and `restore` only.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Backups:Destination` | empty | Folder of the copies, preferably on another disk, such as `/mnt/backup/tidhold`. It must belong to the `tidhold` account. Empty turns backups off. A full path without spaces, quotes, backslashes or percent signs, since `backup --enable` writes it into a systemd file. It may not overlap the data folder, the keys, the settings or a storage location. |
| `Tidhold:Backups:CopiesToKeep` | `7` | Copies that passed their check kept in the destination. Older ones are removed after each new copy that passes. A copy that failed its check never removes one. At least 1. |
| `Tidhold:Backups:CheckSampleSize` | `20` | Copied files, drawn at random, whose SHA-256 hash is compared with the source after each copy. 0 checks only the database. |
| `Tidhold:Backups:Schedule` | `*-*-* 03:30:00` | When the timer runs the backup, as a systemd calendar event (`daily`, `Mon..Fri 02:00`). `backup --enable` writes it into the timer. Run it again after a change. |
| `Tidhold:Backups:KeysDirectory` | `/var/lib/tidhold/keys` | Session keys (Data Protection). It must match `Tidhold:DataProtection:KeysDirectory`. Without them, sessions and second factors stored before a restore can no longer be read. |
| `Tidhold:Backups:SettingsPaths` | `["/etc/tidhold", "/etc/systemd/system/tidhold.service.d"]` | Files and folders of settings copied under `settings/` in each copy. A restore leaves them alone: they serve to set up a new server. A path that does not exist is skipped. |
| `Tidhold:Backups:ServiceAccountCommand` | `["/usr/sbin/runuser", "-u", "tidhold", "--"]` | Program and arguments through which `backup` and `restore`, run by root, start their work again as the `tidhold` account. Copies and restored files thus belong to that account, and a link in the data can never make root write elsewhere. |
| `Tidhold:Backups:SystemdDirectory` | `/etc/systemd/system` | Folder where `backup --enable` writes the drop-ins of `tidhold-backup.timer` (schedule) and `tidhold-backup.service` (destination). |
| `Tidhold:Backups:SystemctlPath` | `/usr/bin/systemctl` | `systemctl`, by its full path, run by `backup --enable` and `backup --disable`. |

## Nextcloud import

`tidholdctl import-nextcloud` reads an account of a Nextcloud with one of its app passwords, asks the server to create the
Tidhold account and import its calendars and address books, then copies its files as the service account.

| Setting | Default | Description |
|---------|---------|-------------|
| `Tidhold:Migration:NextcloudImportRequestFile` | `/var/lib/tidhold/import-nextcloud` | Request that `import-nextcloud` writes before restarting the server. It must match the server's data directory and `Tidhold:Migration:NextcloudImportRequestFile`. The server's result is read next to it, with the `.result` extension. |
| `Tidhold:Migration:MaximumRequestBytes` | `67108864` (64 MiB) | Largest request, in bytes, with the calendars and address books it carries. The same as on the server. A calendar or address book that would pass it is left out and named. |
| `Tidhold:Migration:InvitationLinkLifetime` | `7.00:00:00` | Time the invitation link of a new account works. Longer than zero and no longer than the server's `Tidhold:Accounts:InvitationLifetime`, which refuses a longer link. |
| `Tidhold:Migration:RequestTimeout` | `00:02:00` | Longest wait for Nextcloud to start answering one call. A download then goes on as long as data arrives. |
| `Tidhold:Migration:MaximumListingBytes` | `16777216` (16 MiB) | Largest answer of Nextcloud, in bytes, to a listing: the account, its calendars and address books, or one folder. A larger answer stops the import. Above zero. |
| `Tidhold:Migration:MaximumFolderDepth` | `64` | Deepest folder copied below the home. Deeper folders are listed as skipped. Above zero. |
