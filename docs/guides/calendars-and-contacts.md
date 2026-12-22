# Sync calendars and contacts with Tidhold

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

## Share a calendar or an address book

On the **Calendars and contacts** screen, choose **Share** on the row of a calendar or an address book, find a person
or a group, and give them **Can view** or **Can edit**. It appears with the others in their apps, named with your name,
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
