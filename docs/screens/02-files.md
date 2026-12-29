# Files

[← Sign in](01-sign-in.md) · [User guide](../user-guide.md) · [Gallery and viewer →](03-gallery-and-viewer.md) · [Version française](02-files.fr.md)

![The files screen with numbered markers](../images/screens/files-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Folder path** | Shows where you are. Select **Home** or a folder name to go back up. |
| <kbd>2</kbd> | **New** | Opens the menu to make a folder or upload files here, described below. You can also drag files and folders onto the list. |
| <kbd>3</kbd> | **Download this folder** | Downloads this folder as a `.zip` archive. |
| <kbd>4</kbd> | **Gallery** | Shows the folder as thumbnails. **List** comes back to this view. See [Gallery and viewer](03-gallery-and-viewer.md). |
| <kbd>5</kbd> | A folder name | Opens the folder. Selecting a file name downloads the file, opens the viewer for a photo or a video, or plays a song in the [music player](03-gallery-and-viewer.md#music-player). |
| <kbd>6</kbd> | Actions of a row | Buttons for one file or folder, described below. Hold the pointer over a button to see its name. |
| <kbd>7</kbd> | **Search** | Finds files and folders by name. See [Search](07-search.md). |
| <kbd>8</kbd> | Your initials | Open the account menu: **My account**, **Calendars and contacts**, **Administration** for administrators, and **Sign out**. |
| <kbd>9</kbd> | Side bar | The sections of Tidhold. The one open is highlighted, and **Chat** and **Activity** show how many entries you have not read. |
| <kbd>10</kbd> | Storage gauge | The space you use, trash included, and your limit when you have one. |

## New menu

![The New menu open with numbered markers](../images/screens/new-menu-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **New folder** | Shows a **Folder name** field. Type a name, then select **Create folder**. **Cancel** or <kbd>Esc</kbd> closes the field. |
| <kbd>2</kbd> | **New text file** | Shows a **File name** field. Type a name, then select **Create the file**. The empty file opens in the [text editor](#edit-a-text-file). A name without an extension gets the first extension the editor opens, `.txt` by default. A name already used in the folder is refused. |
| <kbd>3</kbd> | **Upload files** | Sends files from your device into this folder. |
| <kbd>4</kbd> | **Upload a folder** | Sends a whole folder with its subfolders. |

On a phone or a tablet, the menu also offers **Upload photos**, which opens the photo library. The arrow keys move
through the menu and <kbd>Esc</kbd> closes it.

## Actions of a row

| Button | Shown for | What it does |
|---|---|---|
| **Play the folder from here** | Music files | Plays the songs of the folder, starting with this one. See [Music player](03-gallery-and-viewer.md#music-player). |
| **Add to the queue** | Music files | Adds the song at the end of the music player's queue. |
| **Download as .zip** | Folders | Downloads the folder as a `.zip` archive. |
| **Preview** | Office documents, when the server makes previews | Opens a PDF view of the document in a new tab. On a phone, or in the installed app, it opens [inside Tidhold](15-phone-app.md#read-a-document-on-a-phone). |
| **Versions** | Files | Lists the earlier contents of the file. See [Versions](05-versions.md). |
| **Edit** | Text files | Opens the file in the text editor, with a preview for Markdown. See [Edit a text file](#edit-a-text-file). |
| **Share with people** | Files and folders | Gives other accounts access to the file or folder. See [Share a file or a folder](08-share-panel.md). |
| **Public link** | Files and folders | Makes a link for people without an account. See [Public links](10-public-links.md). |
| **Protect** | Your own folders | Keeps what the folder holds from being changed or deleted. The **Rename**, **Move** and **Delete** buttons then go away. See [Protect a folder](../guides/protected-folders.md). |
| **Rename** | Files and folders | Changes the name. |
| **Move** | Files and folders | Opens a window to choose the folder. See [Move an entry](#move-an-entry). |
| **Delete** | Files and folders | Moves the entry to the trash, after a confirmation. See [Trash](06-trash.md). |

## Move an entry

![The window that chooses where to move an entry, with numbered markers](../images/screens/move-picker-annotated.en.png)

The window opens on the folder that holds the entry. It lists the folders only, never the files.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | Path | Shows where you are, from your home or the top of the shared folder. Select a name to go back up. |
| <kbd>2</kbd> | A folder | Opens it. A folder cannot go inside itself, so its own entry is greyed out. |
| <kbd>3</kbd> | **New folder** | Shows a **Folder name** field to create a folder where you are, then lists it. |
| <kbd>4</kbd> | **Move here** | Moves the entry into the folder shown. It stays greyed out in the folder that already holds the entry. |

**Cancel** or <kbd>Esc</kbd> closes the window without moving anything.

## Edit a text file

**Edit** opens a text file, such as a `.txt`, `.md`, `.csv` or `.json`, in an editor above the list of files. The administrator
chooses the extensions and the largest size (1 MiB by default, see
[the configuration reference](../configuration.md#text-editor)). A Markdown file has **Write** and **Preview** buttons.
The preview shows headings, lists, quotes, code, emphasis and web links, and shows any HTML as plain text.

**Save** writes the file and keeps its earlier content as a version. If someone changed the file since you opened it,
from another browser or a device that syncs over WebDAV, the save is refused and the editor says so:

- **Reload the file** shows their version. Your changes are lost.
- **Keep my text** keeps your changes. The next **Save** replaces their version, which stays among the file's
  [versions](05-versions.md).

A file that is not UTF-8 text does not open. Download it to open it with another program. In a folder shared with you
with the right **Can view**, the editor shows the file without letting you change it.

## Notes

- Before deleting, Tidhold asks in a window of its own. **Cancel** or <kbd>Esc</kbd> leaves everything as it was. The
  same window asks before you close the editor with unsaved changes.
- Deleting never destroys a file at once. It goes to your trash. In a folder someone shared with you, it goes to the
  trash of the person who shared it. For a large folder, the line says **Deleting…** until it is done.
- Names cannot hold `< > : " | ? *` and cannot end with a dot or a space, so that the files can be copied to any disk.
- In a folder shared with you with the right **Can view**, the buttons that change something are hidden and the screen
  says that changes are not allowed.
- A folder lists at most 10,000 entries. The screen says so when a folder holds more.
- The dot at the bottom of the screen shows whether the server answers: **Server ready** in normal use.

---

[← Sign in](01-sign-in.md) · [User guide](../user-guide.md) · [Gallery and viewer →](03-gallery-and-viewer.md)
