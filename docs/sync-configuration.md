# Tidhold Sync settings

[Documentation](README.md) · [Version française](sync-configuration.fr.md)

Tidhold Sync works without any change to its settings. They are read in this order, and the last value found wins:

1. `tidhold-sync.json`, shipped with the program. It lists every setting with its default. An update replaces it, so do not change it.
2. `settings.json`, which you create next to the profiles: `%APPDATA%\tidhold-sync` on Windows, `~/.config/tidhold-sync` on Linux.
3. Environment variables, such as `TidholdSync__RoundInterval`.

A file with one change looks like this:

```json
{
  "TidholdSync": {
    "RoundInterval": "00:15:00"
  }
}
```

A wrong value stops the program at its start with a message that names the setting. So does a setting that does not exist. Durations are written `hours:minutes:seconds`, with the days before a dot: `1.00:00:00` is one day.

| Setting | Default | Effect |
|---|---|---|
| `StateFolder` | empty | Folder of the state of the links: the files already known, the uploads under way, and the app password when the computer has no keyring. Empty, it is `%LOCALAPPDATA%\tidhold-sync` on Windows and `~/.local/share/tidhold-sync` on Linux. Change it in the settings of the application, which moves the state. If you change it here, stop Tidhold Sync and move the content yourself. Choose a folder outside the synchronised ones. |
| `IgnoredNames` | `~$*\|~*.tmp\|.~lock.*#\|*.part\|*.crdownload\|Thumbs.db\|desktop.ini\|.DS_Store\|._*\|.directory` | Names that stay on the computer and are never sent, separated by `\|` and compared without case. `*` stands for any characters. |
| `SettleTime` | `00:00:02` | Time a file must stay unchanged before it is sent, so that a file being written is not sent half done. |
| `RoundInterval` | `00:05:00` | Time between two comparisons when nothing signalled a change. At least 5 seconds. |
| `FullScanInterval` | `01:00:00` | Time between two readings of the whole synchronised folder. In between, only the places where the computer signals a change are read again. At least 5 seconds. |
| `RestFactor` | `10` | Rest between two comparisons, as a number of times what the last one took. After a comparison of 3 seconds, the next one waits 30 seconds, so that a large folder does not keep the computer busy. Between 0 and 1000, 0 for no rest. |
| `MaximumRest` | `00:01:00` | Longest rest between two comparisons, and longest wait of a single file that changes often. While a folder never stops changing, the rest doubles at each comparison, up to this time. A synchronisation you ask for starts without waiting. `00:00:00` for no rest. |
| `MaximumDirectRest` | `00:00:10` | Longest rest between two rounds that only send or receive new and modified files. They do not wait for a comparison. `00:00:00` for no rest. |
| `FullListingInterval` | `1.00:00:00` | Time between two full readings of the server, which find what was changed directly on its disk. Not shorter than `RoundInterval`. |
| `MaximumFolderListings` | `20` | Number of changed folders read one by one. Above it, everything on the server is listed in a single request, so that the server does not refuse too many requests. At least 1. |
| `RetryDelay` | `00:00:30` | Wait before trying again when the server or the folder does not answer. At least 5 seconds. |
| `ChoicesInterval` | `00:15:00` | Time between two looks at what the other computers of your account leave out of the same folders. At least 5 seconds. Only the application looks, not the command. |
| `RequestTimeout` | `00:02:00` | Longest silence of the server during a request. A transfer that advances is never cut. At least 5 seconds. |
| `ConnectionLifetime` | `00:05:00` | Time after which a connection is made again, so that a new address of the server is noticed. At least 5 seconds. |
| `PartsFromBytes` | `16777216` | Size from which a file is sent in parts, which lets an interrupted transfer go on where it stopped. At least 65536. |
| `TransferBufferBytes` | `131072` | Memory used to read and write files during a transfer, between 4096 and 16777216. |
| `MaximumDeletions` | `500` | Number of deletions in one go above which the synchronisation stops and asks. It also holds for the files of protected folders to put back. The settings of the application change it too. |
| `MaximumDeletedPercent` | `50` | Share of the synchronised files, in percent, above which deletions also need an agreement. The settings of the application change it too. |
| `MinimumDeletionsForPercent` | `10` | Number of deletions below which `MaximumDeletedPercent` is not looked at, so that a small folder does not ask all the time. |
| `MaximumPlacesLeftOut` | `100` | Number of files and folders that may be left out at once when you choose to keep files without synchronising them. Above it, that choice is not offered. |
| `SpeedWindow` | `00:00:10` | Time over which the speed of the transfers and the time left are measured. At least 5 seconds. |
| `ProgressInterval` | `00:00:30` | Time between two lines of progress written by `tidhold-sync` while files are sent or received. At least 5 seconds. |
| `RefreshInterval` | `00:00:00.500` | Time between two updates of the progress in the window of the application. Longer than zero. |
| `Language` | empty | Language of the application, `en` or `fr`. Empty, it follows the system. The settings of the application change it. |
| `UseGraphicsCard` | `false` | Whether the graphics card draws the window. Without it, the application takes about half the memory. To try if the window is slow. Read when the application starts. The settings of the application change it. |
| `JournalBytes` | `1048576` | Size in bytes from which the journal of the application, `journal.log`, starts a new file. The one before is kept as `journal.1.log`. At least 65536. |
| `CheckUpdates` | `true` | Whether the application looks for its updates by itself. The button in its settings works either way. |
| `UpdateAddress` | `https://github.com/curvecoder/Tidhold/releases/latest/download/` | Address of the folder that holds the files of the last version. It must start with `https://`. A file that the Tidhold release key did not sign is refused, whatever the address. |
| `UpdateInterval` | `1.00:00:00` | Time between two searches for an update. Between one hour and 24 days. |
| `RecentChanges` | `50` | Number of recent changes kept for the first page of the application. At least 1. |
| `ShowRecentChanges` | `true` | Whether the first page of the application shows the recent changes. The button on that page changes it. |
| `KeepComputerInTidhold` | `true` | Whether Tidhold keeps the linked folders, the exclusions and the settings of this computer, without the password. Switched off, the existing backup is deleted. A box in the settings changes it. Only the application makes this backup, not the command. |
| `TrashDays` | `30` | Days a replaced or deleted file stays in the trash of the synchronised folder. At least 1. |

`TIDHOLD_SYNC_HOME` is an environment variable of its own. It gathers the settings, the profiles and the state in one folder, for a service whose user has no home folder.
