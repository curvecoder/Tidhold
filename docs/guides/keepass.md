# Sync a KeePass database with Tidhold

[Documentation](../README.md) · [Version française](keepass.fr.md)

A KeePass database is one encrypted `.kdbx` file. Kept in Tidhold, it is the same file on your computer and your phones,
and Tidhold never sees the passwords inside: it stores the file as it receives it. Each device opens it over WebDAV with
its own app password, limited to the folder of the database.

## Before you start

- WebDAV must be switched on by the administrator. When it is, the account page shows an **App passwords** section.
- Put the database in a folder of its own, for example `KeePass`. Create the folder in the Files screen and upload the
  `.kdbx` file into it, or let the first device save it there.

## Create an app password for each device

1. Open your account page, from your initials at the top of the screen and **My account**, then go to the
   **App passwords** section.
2. Type a name that tells the device, for example `KeePass phone`.
3. Under **Folder or file (optional)**, click **Choose a folder or a file**, open the folder of the database and click
   the `.kdbx` file.
4. Enter your account password, choose **Create an app password** and copy it at once: it is shown only this time. The
   address of the file, to give to the app, is shown below it.

The password opens the whole folder that holds the file, and nothing else. It is not limited to the file alone, because
many apps write a temporary file beside the database when they save. The device sees it as the top of the WebDAV address and cannot reach your other
files, nor the folders shared with you. If the phone is lost, **Revoke** its password: the other devices keep working.
If you delete the folder, or replace it with another one, its passwords stop working for good, even when you create the
folder again. Make new ones for the new folder.

## Settings to give the apps

| Setting in the app | Value |
|--------------------|-------|
| Server address | `https://<your domain>/dav/`, as shown in the **App passwords** section |
| File address, when the app asks for one | `https://<your domain>/dav/Passwords.kdbx`, with the name of your file |
| User name | Your Tidhold user name, as shown in the same section |
| Password | The app password of this device |

With a folder-limited password, the database is at the top of the address: do not repeat the folder name in it.

## Choose an app

These apps are made by third parties. The Tidhold project neither makes nor endorses them, and the names of their
settings change between apps and versions.

- **KeePass 2 on Windows**: choose **File**, **Open**, **Open URL**, then give the file address, your user name and the
  app password. To keep working offline, keep a copy of the database on the computer and use **File**, **Synchronize**,
  **Synchronize with URL** with the same address: KeePass then merges the two databases.
- **KeePassXC on a computer**: KeePassXC opens a file from a drive, not from a WebDAV address. Connect the WebDAV
  address as a network drive, as described in [Open and save Office documents](office-documents.md#connect-the-computer),
  with the folder-limited app password, then open the `.kdbx` file from that drive.
- **Keepass2Android on Android**: open a file from an HTTPS (WebDAV) location and give the file address, your user
  name and the app password.
- **KeePassium on iPhone and iPad**: add the database from a WebDAV server with the same file address, user name and
  app password.

## What happens on a conflict

A conflict happens when two devices change the database before either has the other's changes, for example a phone
offline and the computer at the same time. Tidhold never merges two databases: a `.kdbx` file is encrypted, so the
server cannot read it. What it does depends on what the app sends when it saves:

- **An app that sends the tag of the version it read** (`If-Match`) is refused with `412` when the file changed since.
  The newer file stays as it is, and the app can reload or merge it before saving again.
- **An app that saves without that tag** replaces the file. The content it replaced is kept as a
  [version](../screens/05-versions.md) of the file, for 30 days by default.
- **A file locked by another app** with a WebDAV lock cannot be replaced until the lock is released or expires.

To get back entries lost in a replaced version, open **Versions** on the database's row, download the earlier version,
and add it to the current database with **Merge from database** in KeePassXC. Then save the result.

To avoid conflicts, let each device open the database after the others have saved, and close it, or save it, before you
change it elsewhere.

## What to expect

- **Versions**: each save of the database keeps the content it replaces as a version, up to 10 per file by default.
  See [Versions](../configuration.md#versions) in the configuration reference.
- **A wrong app password** counts as a failed sign-in for the device's address. After several, the address is held back
  for a while, like a browser.
- **Storage**: the database and its versions count in your storage.
