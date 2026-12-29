# User guide

[Documentation](README.md) · [Version française](user-guide.fr.md)

Welcome to Tidhold. You have a space for your files here, and you find it on all your devices. You can share files with
other users, send a link to someone without an account, or chat.

On your first visit, follow [Getting started](#getting-started). Otherwise, look for what you want to do in
[How to](#how-to). Installing the server has its own page: [Install, update and roll back](operations/installation.md).

The screenshots show the files of a made-up family, the Martins. Some times and limits can be different for you, because
the administrator can change them.

## Finding your way

- **Side bar:** on the left, the sections of Tidhold in groups. **My files**, **Shared**, **Public links** and **Trash** come first.
  Under **Communication** are **Chat**, **Activity** and **Calendars and contacts**, each with the number of unread
  entries when there are some. Administrators also see **Administration** under **Server**. At the foot of the
  bar, the gauge shows the space you use, and your limit when you have one.
- **Top bar:** the **Search** field, and the round button with your initials. It opens the account menu:
  **My account**, **Calendars and contacts**, **Administration** for administrators, and **Sign out**.
- **New:** in a folder, this button opens a menu to make a folder or to upload files or a whole folder.
- **On a phone:** the side bar is hidden. The menu button at the top left opens it over the page, and choosing a
  section closes it. The bell next to the search field opens [Activity](screens/12-activity.md).

## Getting started

This short walk-through takes about ten minutes. You need the invitation link an administrator sent you.

1. **Choose your password.** Open the invitation link. The page shows your user name. Type a password of at least 12
   characters twice, then select **Save the password**. A sentence you remember is a good password. Tidhold refuses
   your user name and the passwords found most often in leaks, such as `qwertyuiop123`: if it does, pick another one.
2. **Sign in.** Select **sign in** on the same page, type your user name and password, then **Sign in**. See
   [Sign in](screens/01-sign-in.md).
3. **Protect your account.** Select your initials at the top right, then **My account**, to open
   [your account](screens/14-account.md). Under
   **Passkeys**, give a name such as `Phone`, type your password and select **Add a passkey**. Your phone or computer
   asks for your fingerprint, face or PIN. From now on, **Sign in with a passkey** is enough.
4. **Make a folder.** Select **My files** in the side bar, then **New** and **New folder**. Type `Photos 2026` in
   **Folder name** and select **Create folder**. Select the new folder to open it. See [Files](screens/02-files.md).
5. **Add files.** Select **New**, then **Upload files**, and pick a few photos, or drag them onto the list. The
   [uploads panel](screens/04-uploads.md) shows the progress. Select **Gallery** to see them as thumbnails.
6. **Share the folder.** Go back to **Home** in the folder path. On the row of `Photos 2026`, select the
   **Share with people** button. Tick a family member in the list, keep
   **Can view** and select **Give access**. See [Share a file or a folder](screens/08-share-panel.md).
7. **Install the app on your phone.** Open Tidhold in the phone's browser, sign in, open your account page and follow
   **App on this device**. See [Phone and installable app](screens/15-phone-app.md).

## How to

### Files

- **Send photos from a phone:** in a folder, select **New**, then **Upload photos**. It opens the photo library. See
  [Phone and installable app](screens/15-phone-app.md).
- **Back up a phone's photos on their own:** use a WebDAV app and an app password, as described in
  [Back up a phone's photos](guides/photo-backup.md).
- **Keep files from changing:** protect their folder, and nothing can change or delete them any more. See
  [Protect a folder](guides/protected-folders.md).
- **Listen to music:** select a music file, or **Play the folder from here** on its row. The music goes on while you open
  other pages. See [Music player](screens/03-gallery-and-viewer.md#music-player).
- **Download a whole folder:** select **Download this folder** inside it, or **Download as .zip** on its row.
- **Find a file:** type part of its name in **Search** at the top of the screen. See [Search](screens/07-search.md).
- **Get a deleted file back:** open **Trash** and select **Restore**. See [Trash](screens/06-trash.md).
- **Get an earlier version of a file back:** select **Versions** on its row, then **Restore**. See
  [Versions](screens/05-versions.md).
- **Edit a text or Markdown file in the browser:** select **Edit** on its row. See
  [Edit a text file](screens/02-files.md#edit-a-text-file).

### Computer and other applications

To open your data outside the browser, make an **app password** in **My account**. It takes the place of your usual
password in the application, and you can delete it at any time.

- **Keep folders of your computer the same as your files:** install Tidhold Sync, on Windows or Linux. See
  [Synchronise your folders with Tidhold Sync](guides/tidhold-sync.md).
- **Keep a KeePass database on all your devices:** make one app password per device, limited to the database's folder.
  See [Sync a KeePass database](guides/keepass.md).
- **Sync your calendars and contacts with a phone or a computer:** make an app password for calendars and contacts, and
  give the address shown on the **Calendars and contacts** screen of the side bar. See
  [Sync calendars and contacts](guides/calendars-and-contacts.md).
- **Bring your calendars and contacts from Google or Nextcloud:** export them there, then choose **Import** on the
  **Calendars and contacts** screen. See
  [Bring calendars and contacts from another service](guides/calendars-and-contacts.md#bring-calendars-and-contacts-from-another-service).
- **Open your files from a computer as a network drive:** make an app password on your account page and give the WebDAV
  address it shows to your computer. See [Open and save Office documents](guides/office-documents.md).

### Sharing

- **Share a folder with the family:** share it with a group, such as `Famille Martin`, so that new members get it too.
  See [Share a file or a folder](screens/08-share-panel.md).
- **Send files to someone without an account:** make a [public link](screens/10-public-links.md), with an expiry and,
  if you wish, a password.
- **Collect files from guests:** make a [drop link](screens/11-drop-links.md) on a folder. Guests send files without
  seeing the others.
- **See everything you share:** open **Shared**. See [Shared](screens/09-shared.md).
- **See, extend or stop your links:** open **Public links** in the side bar. **Extend** gives a link a new expiry, and
  **Delete** stops it at once. **Revoke** in the link panel also stops it. See [Public links page](screens/24-public-links-page.md).
- **Know when someone adds files:** open **Activity**, or ask for summaries by e-mail or ntfy on your account page. See
  [Activity](screens/12-activity.md).

### Chat

- **Write to someone:** open **Chat**, select **New conversation** and tick the people to write to. See
  [Chat](screens/13-chat.md).
- **Add someone to a group conversation, or leave it:** select **Invite** or **Leave** above its messages. A
  conversation you left waits under **Left conversations**, with **Come back**.

### Account

- **Change the language:** choose it under **Language** on your account page. It applies on every device.
- **Change your password:** on your account page, under **Password**. Your other devices are signed out, and your app
  passwords and API tokens stop working. Make new ones for the devices and scripts you still use.
- **Sign out a lost phone:** select **Sign out everywhere** on your account page. It also ends your app passwords and API
  tokens, so make new ones for your other devices.
- **Forgot your password:** ask an administrator for a reset link.
- **Hide whether you are online:** tick **Hide my presence** on your account page.
- **Get notified on your phone:** on your account page, under **Notifications on this device**, select **Turn on
  notifications** and allow them when the browser asks. Do it on each phone or computer that should receive them, and
  untick what you do not want to hear about. On an iPhone or an iPad, first add Tidhold to the home screen and open it
  from there. The section shows only once your administrator has set notifications up. Signing out turns them off on that
  device. **Sign out everywhere** or a new password turns them off on all your devices.

### Administration

These tasks are for administrators. The administration needs a session opened with a passkey or an authenticator app.

- **Add a family member:** **Administration** > **Users**, type a user name, select
  **Create and get an invitation link**, and send the link. See [Administration: users](screens/16-admin-users.md).
- **Reset a password, set a storage limit, disable or delete an account:** select the user to open the
  [details panel](screens/17-user-details.md). The last active administrator cannot be disabled, deleted or lose the role.
- **Make a group:** **Administration** > **Groups**. See [Administration: groups](screens/18-groups.md).
- **Add a disk:** **Administration** > **Storage**, then move homes to it if needed. See
  [Administration: storage](screens/19-storage.md).
- **Block an address:** **Administration** > **Blocked networks**. See
  [Administration: blocked networks](screens/20-blocked-networks.md).
- **Limit the networks Tidhold answers from:** **Administration** > **Allowed networks**. See
  [Administration: allowed networks](screens/21-allowed-networks.md).
- **Choose who appears in the chat and when sharing:** set `Tidhold:Chat:Directory` under
  **Administration** > **Settings**. `Everyone` lists every account, and `SharedGroups` lists only the people who share a
  group with the reader.
- **Change a setting:** **Administration** > **Settings**. See [Administration: settings](screens/22-settings.md) and the
  [configuration reference](configuration.md).
- **Check the server:** **Administration** > **Diagnostics**. See
  [Administration: diagnostics](screens/23-diagnostics.md).

## Screens

| Screen | What it is for |
|---|---|
| [Sign in](screens/01-sign-in.md) | Opening a session, first password, second step. |
| [Files](screens/02-files.md) | Browsing, creating, uploading, renaming, moving and deleting. |
| [Gallery and viewer](screens/03-gallery-and-viewer.md) | Thumbnails, photos, videos and the music player. |
| [Uploads](screens/04-uploads.md) | Following the files being sent, replacing a file. |
| [Versions](screens/05-versions.md) | Earlier contents of a file. |
| [Trash](screens/06-trash.md) | Restoring or deleting for good. |
| [Search](screens/07-search.md) | Finding files and folders by name. |
| [Share a file or a folder](screens/08-share-panel.md) | Giving other accounts access to a file or a folder. |
| [Shared](screens/09-shared.md) | What you share and what is shared with you. |
| [Public links](screens/10-public-links.md) | Links for people without an account. |
| [Drop links](screens/11-drop-links.md) | Receiving files from people without an account. |
| [Public links page](screens/24-public-links-page.md) | Every link of your account, extended or deleted from one place. |
| [Activity](screens/12-activity.md) | What happened in your shared folders and links. |
| [Chat](screens/13-chat.md) | Conversations between accounts. |
| [Your account](screens/14-account.md) | Language, password, second factors, notifications, app passwords. |
| [Phone and installable app](screens/15-phone-app.md) | Tidhold on a phone, on the home screen. |
| [Administration: users](screens/16-admin-users.md) | Creating accounts and their status. |
| [Administration: user details](screens/17-user-details.md) | Role, reset link, limits, second factors, disabling, deleting. |
| [Administration: groups](screens/18-groups.md) | Groups and their members. |
| [Administration: storage](screens/19-storage.md) | Disks and moving homes. |
| [Administration: blocked networks](screens/20-blocked-networks.md) | Refusing requests from an address. |
| [Administration: allowed networks](screens/21-allowed-networks.md) | Choosing the networks Tidhold answers from. |
| [Administration: settings](screens/22-settings.md) | Changing settings without editing the settings file. |
| [Administration: diagnostics](screens/23-diagnostics.md) | State of the server and alerts. |

## Default limits

The values below are the defaults. Each is a setting that an administrator can change, listed in the
[configuration reference](configuration.md).

| What | Default | Setting |
|---|---|---|
| Shortest password | 12 characters | [`Tidhold:Accounts:PasswordMinimumLength`](configuration.md#accounts) |
| Session without any request | 14 days | [`Tidhold:Accounts:SessionLifetime`](configuration.md#accounts) |
| Invitation link | 7 days | [`Tidhold:Accounts:InvitationLifetime`](configuration.md#accounts) |
| Password reset link | 1 day | [`Tidhold:Accounts:ResetLinkLifetime`](configuration.md#accounts) |
| Leaked passwords refused | yes | [`Tidhold:Passwords:RefuseLeakedPasswords`](configuration.md#passwords) |
| Largest file sent | 10 GiB | [`Tidhold:Files:MaximumUploadBytes`](configuration.md#files) |
| Days in the trash | 30 | [`Tidhold:Trash:RetentionDays`](configuration.md#trash) |
| Days a version is kept | 30 | [`Tidhold:Versions:RetentionDays`](configuration.md#versions) |
| Versions per file | 10 | [`Tidhold:Versions:MaximumPerFile`](configuration.md#versions) |
| Storage limit of an account | none | [`Tidhold:Quotas:DefaultBytes`](configuration.md#quotas) |
| Expiry proposed for a link | 7 days | [`Tidhold:PublicLinks:DefaultLifetime`](configuration.md#public-links) |
| Longest life of a link | 90 days | [`Tidhold:PublicLinks:MaximumLifetime`](configuration.md#public-links) |
| Total a drop link receives | 10,240 MB | [`Tidhold:PublicLinks:MaximumDropMegabytes`](configuration.md#public-links) |
| Search results | 200 | [`Tidhold:Search:MaximumResults`](configuration.md#search) |
| Days an activity entry is kept | 90 | [`Tidhold:Activity:RetentionDays`](configuration.md#activity) |
| Characters of a chat message | 4,000 | [`Tidhold:Chat:MessageMaximumLength`](configuration.md#chat) |
| Days a chat message is kept | no limit | [`Tidhold:Chat:RetentionDays`](configuration.md#chat) |
| App passwords per account | 20 | [`Tidhold:Dav:MaximumAppPasswords`](configuration.md#webdav) |

## Screenshots

The screenshots are made by the test `DocumentationScreenshotTests`, which starts a server, fills it with the Martin
family and captures every screen in English and French. It is left out of the usual checks because it rewrites the
images of the repository. Run it after a change of the interface:

```powershell
dotnet test --project tests/Tidhold.Tests.E2E --filter-class Tidhold.Tests.E2E.DocumentationScreenshotTests
```

The images go to `docs/images/screens`, with the marker numbers drawn on the `-annotated` copies.
