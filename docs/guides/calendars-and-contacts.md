# Sync calendars and contacts with Tidhold

[Documentation](../README.md) · [Version française](calendars-and-contacts.fr.md)

Tidhold keeps your calendars, with their events and tasks, and your address books. Phones, tablets and computers sync
them over CalDAV (calendars) and CardDAV (contacts), the two standards most calendar and contact apps speak. Each
device signs in with its own app password, made for calendars and contacts, which opens none of your files.

## Before you start

- The administrator must have switched on WebDAV and calendars and contacts. When both are on, the side bar shows a
  **Calendars and contacts** screen.
- Your account starts with one calendar and one address book, made the first time you open that screen or a device
  connects. You can add more there.

## Create an app password for each device

1. Open your account page, from your initials at the top of the screen and **My account**, then go to the
   **App passwords** section.
2. Type a name that tells the device, for example `Phone calendar`.
3. In **What it opens**, choose **My calendars and contacts**.
4. Choose **Create an app password** and copy it at once: it is shown only this time.

The password opens your calendars and address books, and the ones shared with you, but none of your files. A password
made for files opens no calendar. If the device is lost, **Revoke** its password: the other devices keep working.

## Settings to give the apps

| Setting in the app | Value |
|--------------------|-------|
| Server address | `https://<your domain>/dav-principal/`, as shown on the **Calendars and contacts** screen |
| User name | Your Tidhold user name, as shown in the same section |
| Password | The app password of this device |

Most apps also accept the server address alone, `https://<your domain>/`, and find the rest themselves. If an app finds
no calendar that way, give it the full address above.

## Choose an app

These apps are made by third parties. The Tidhold project neither makes nor endorses them, and the names of their
settings change between apps and versions.

### DAVx5 on Android

DAVx5 syncs calendars, tasks and contacts into the calendar and contacts apps of the phone.

1. In DAVx5, add an account and choose to log in with a URL and a user name.
2. Give the server address, your user name and the app password.
3. Choose the calendars and address books to sync.

Tasks need a tasks app that works with DAVx5, such as jtx Board, Tasks.org or OpenTasks.

### iPhone, iPad and Mac

On iPhone and iPad, add an account in the settings of the Calendar app, choose **Other**, then **Add CalDAV Account**.
For contacts, do the same in the settings of the Contacts app and choose **Add CardDAV Account**. On a Mac, open
**Internet Accounts** in System Settings, choose **Add Other Account**, then **CalDAV account** or **CardDAV account**.
The place of these settings changes between versions of iOS and macOS.

In each case, give the server address, your user name and the app password. If the device asks for an account type,
choose the manual one and give the full server address.

### Thunderbird

- **Calendars**: in the calendar, create a new calendar **On the Network**. Give your user name and the server address,
  then pick the calendars to add. Thunderbird asks for the password: give the app password.
- **Contacts**: in the address book, add a **CardDAV address book** with your user name and the server address, then
  the app password when Thunderbird asks for it.

## Bring calendars and contacts from another service

You can fill a calendar from a calendar file (`.ics`) and an address book from a contacts file (`.vcf`), as Google,
Nextcloud and most services export them. The names of their menus change between versions.

### Export from Google

- **Google Calendar**: on a computer, open the settings of Google Calendar, then **Import & export** and **Export**.
  Google downloads a `.zip` file holding one `.ics` file for each calendar. Extract it before you import.
- **Google Contacts**: select the contacts to export, or none for all of them, choose **Export**, then
  **vCard (for iOS Contacts)**. Google downloads a `.vcf` file.

### Export from Nextcloud

- **Calendar**: in the Calendar app, open the menu of the calendar in the list on the left and choose **Export**.
  Nextcloud downloads an `.ics` file.
- **Contacts**: in the Contacts app, open the settings at the bottom of the list, then the menu of the address book,
  and choose **Export** or **Download**. Nextcloud downloads a `.vcf` file.

### Import the file here

1. Open the **Calendars and contacts** screen.
2. Choose **Import** on the row of the calendar or address book to fill. For a calendar someone shares with you and
   lets you edit, the button is in the **Shared with you** list.
3. Pick the file. Tidhold shows under the row how many items it added, how many it replaced, how many were already here
   unchanged, and the items it refused with the reason for each, the first 20 of them.

What to expect:

- **An item that is already here**, an event or a card with the same identifier (`UID`), is replaced by the version in
  the file and counted as replaced. When both versions are identical, nothing is written and the item is counted as
  unchanged, so devices have nothing to fetch again. Importing the same calendar twice therefore adds nothing twice.
- **Cards without an identifier**, as Google Contacts exports them, receive one that Tidhold computes from their
  content. Importing the same file again finds them and adds nothing twice. A card edited in the meantime gets another
  identifier, so it is added beside the old one, which you delete yourself. A card that appears twice in the file is
  imported once. Events without an identifier are refused, as a device's write would be.
- **Refused items** do not stop the others. Cards in vCard 2.1, the format of old phones and of some Outlook exports,
  are refused: export them again in vCard 3.0 or 4.0. Journal entries are refused too, since a calendar does not keep
  them.
- **Limits**: by default, a file holds at most 10 MiB and 10 000 items, and the administrator can change both. Each
  item counts in the storage of the calendar's owner. When the storage or the calendar becomes full, the import stops
  there: the items imported before stay, and the report says how many were left out.
- **Devices** receive the imported items at their next sync.

## Share a calendar or an address book

On the **Calendars and contacts** screen, choose **Share** on the row of a calendar or an address book, tick the
people or the groups, choose **Can view** or **Can edit**, then select **Give access**. It appears with the others in their apps, named with your name,
and in their own **Shared with you** list. A person who can only view it cannot change it from a device. To stop
sharing, choose **Remove** next to their name.

## What to expect

- **Deleting** a calendar or an address book removes it from every device that syncs it, and puts it in your
  [trash](../screens/06-trash.md) with everything in it. **Restore** brings it back with its events or contacts and its
  shares, and the apps download it again in full at their next sync. It is deleted for good when the trash is emptied
  or after the retention period, 30 days by default.
- **Two devices that change the same event** before they sync: the first saved wins, and the server refuses the second
  change when the app sends the tag of the version it read. The app then reloads the event.
- **Repeating events** are sent whole to the apps, which work out each occurrence.
- **A wrong app password** counts as a failed sign-in for the device's address, like for files.
- **Storage**: calendars and contacts count in your storage, those you share with others included. When your storage
  is full, a device cannot save a new event or card until you make room.
