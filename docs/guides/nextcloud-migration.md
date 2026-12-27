# Move from Nextcloud

[Documentation](../README.md) · [Version française](nextcloud-migration.fr.md)

`tidholdctl import-nextcloud` moves one Nextcloud account to Tidhold: its files with their dates, its calendars and
address books, its display name and its e-mail address. It creates the Tidhold account when it does not exist and prints a
link for its owner to choose a password. Move the accounts one at a time. Nextcloud is only read and stays as it was.

## What moves and what does not

| Moves | Does not move |
|-------|---------------|
| The files and folders the account owns, with their dates | The password and second factors: the owner chooses a new password through the link |
| The calendars and address books the account owns, with their names and colors | Files, calendars and address books others shared with the account: their owner's import brings them |
| The display name and the e-mail address | Shares, public links, the trash, versions, comments and tags |
| | Group folders and external storages, and the birthdays calendar Nextcloud makes from the contacts |

After the import, share again in Tidhold what was shared in Nextcloud.

## Before you start

- **An app password for each account.** In Nextcloud, the account's owner opens **Personal settings**, then **Security**,
  and creates an app password at the bottom of the page. The import refuses the usual password when second factors are
  on, and an app password can be revoked once the import is done.
- **Access from the Tidhold server to Nextcloud.** The command runs on the Tidhold server, as root, and reads Nextcloud
  through its address. The Tidhold service itself stays without access to the internet.
- **The address for the link.** Set `Tidhold:Releases:PublicAddress` in `/etc/tidhold/tidholdctl.json`, for example
  `https://cloud.example.org`, so that the command prints the full link. Without it, it prints the end of the link only.
- **Room on the disk** for the files of the account, in the storage location of its home.

## Import an account

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana
```

The command asks for the app password and does not show it as it is typed. A script can give it in the
`TIDHOLD_NEXTCLOUD_PASSWORD` environment variable, or on the standard input. It never goes on the command line, which every
account of the machine can read.

To fill a Tidhold account of another name, add `--into` and its name:

```sh
sudo tidholdctl import-nextcloud https://nextcloud.example.org ana --into ana.martin
```

When an account of that name already exists in Tidhold, the import fills it: check that it belongs to the same person.
It keeps its password, second factors and files. A Nextcloud reached over plain `http` on the
local network needs `--allow-http`, since the app password then crosses the network unencrypted.

## What the command prints

1. The link of the new account, to send to its owner yourself. It works once, for 7 days by default
   (`Tidhold:Migration:InvitationLinkLifetime`). Anyone who has it can take the account, so do not send it by e-mail.
2. One line for each calendar and address book: the entries imported, updated, unchanged and refused.
3. The files that were not copied, with the reason, then the count of files copied, already there, kept, skipped and
   failed.

## Run it again

The command can run as many times as needed, for example after the first try was stopped or after renaming files in
Nextcloud:

- A file already in Tidhold with the same size and date is skipped.
- A different file of the same name is kept as it is in Tidhold, and listed.
- Calendar and contact entries are matched by their identifier, so none is added twice.

## Files that are skipped

| Reason | What to do |
|--------|------------|
| The name holds `< > : " \| ? *`, ends with a dot or a space, or is a Windows device name such as `con.txt` | Rename it in Nextcloud and run the import again |
| A symbolic link already has that name in the home of the account, on the server | Remove it on the disk of the server, since Tidhold does not show it, then run the import again |
| Shared with the account or mounted in Nextcloud | Its owner's import brings it |
| Larger than the room the account's quota leaves | Raise the quota in Administration, then run the import again |
| Deeper than 64 folders (`Tidhold:Migration:MaximumFolderDepth`) | Move it higher in Nextcloud, or raise the setting |

## A calendar or address book left out

A request carries every calendar and address book, up to 64 MiB in all (`Tidhold:Migration:MaximumRequestBytes`). One
that would pass this size is left out and named. Export it from Nextcloud as an `.ics` or `.vcf` file and import it in
the **Calendars and contacts** screen of Tidhold. See [Calendars and contacts](calendars-and-contacts.md).

## After the import

- Send each owner their link and check with them that their files are there.
- Revoke the app password in Nextcloud, under **Personal settings**, **Security**. During the copy, the service account
  of Tidhold could read it.
- Point the phones and computers to Tidhold: [Calendars and contacts](calendars-and-contacts.md) and
  [Back up a phone's photos](photo-backup.md) describe how.
