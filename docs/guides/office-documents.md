# Open and save Office documents from a computer

[Documentation](../README.md) · [Version française](office-documents.fr.md)

A computer can connect to Tidhold over WebDAV as a network drive. Documents, spreadsheets and presentations then open
from that drive in Microsoft Office or LibreOffice, and saving writes them back to Tidhold, with no download and no
upload by hand.

## Before you start

- WebDAV must be switched on by the administrator. When it is, the account page shows an **App passwords** section.
- Create an app password for the computer in that section and copy it at once: it is shown only this time. To show the
  computer one folder only, choose that folder under
  **Folder or file (optional)**, for example `Documents`. See
  [Your account](../screens/14-account.md#app-passwords).
- Use the `https://` address shown in the section. Tidhold is reached through the reverse proxy in front of it.

| Setting | Value |
|---------|-------|
| Address | `https://<your domain>/dav/` |
| User name | Your Tidhold user name, as shown in the **App passwords** section |
| Password | The app password of this computer |

The folders shared with you are at `https://<your domain>/dav-shares/`, as a second drive. A file shared on its own
appears there as a folder that holds it. A folder-limited app password
does not open them.

## Connect the computer

### Windows

1. Open File Explorer, then **This PC**, and choose **Map network drive**.
2. Pick a drive letter and type the address `https://<your domain>/dav/` as the folder.
3. Tick **Connect using different credentials**, then **Finish**.
4. Type your user name and the app password. Tick the box that remembers them if the computer is yours.

Windows refuses by default a file larger than 50,000,000 bytes on a WebDAV drive (the `FileSizeLimitInBytes` value of
its WebClient service). Larger files are better sent from the Files screen.

### macOS

1. In the Finder, choose **Go**, then **Connect to Server**.
2. Type `https://<your domain>/dav/` and choose **Connect**.
3. Choose to connect as a registered user, then type your user name and the app password.

The Finder may write small files whose names start with `._`, and `.DS_Store` files, next to yours. They hold Finder
information and can be deleted.

### Linux

- **GNOME Files**: choose **Other Locations** at the bottom of the side bar, then type
  `davs://<your domain>/dav/` in the server address field at the bottom and connect.
- **Dolphin (KDE)**: type `webdavs://<your domain>/dav/` in the location bar.

Both ask for the user name and the app password, and can remember them.

## Open and save a document

Open the document from the network drive, edit it, and save it as usual. The file is replaced in Tidhold and its
previous content is kept as a [version](../screens/05-versions.md).

LibreOffice can also open a document from Tidhold without a network drive:

1. Choose **File**, then **Open Remote**, then **Add service**.
2. Choose the WebDAV type, then type your domain as the host, port `443`, `/dav/` as the root, and tick the secure
   connection.
3. Type your user name and the app password.

LibreOffice then opens and saves documents directly in Tidhold.

## When two people edit the same document

- **A locked document**: a program that takes a WebDAV lock on a document keeps other programs, and the web interface,
  from changing it until the lock is released or expires, one hour by default. LibreOffice takes such a lock when it
  opens a document through its own WebDAV connection.
- **A document changed meanwhile**: a program that sends the tag of the version it read (`If-Match`) is refused with
  `412` when the document changed since. A program that saves without it replaces the document, and the content it
  replaced is kept as a version.

Office's co-authoring, where several people type in the same document at the same time, is not available: Tidhold
stores files and does not run an online office suite.

## What to expect

- **Speed**: a network drive reads each file from the server when it opens. Large folders and large files are slower
  than on a local disk, and slower still over mobile data.
- **Deletions**: a file deleted from the drive goes to your trash in Tidhold.
- **Storage**: documents and their versions count in your storage. A save over your limit is refused.
- **A wrong app password** counts as a failed sign-in for the computer's address. After several, the address is held
  back for a while, like a browser.
