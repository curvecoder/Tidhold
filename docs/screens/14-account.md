# Your account

[← Chat](13-chat.md) · [User guide](../user-guide.md) · [Phone and installable app →](15-phone-app.md) · [Version française](14-account.fr.md)

![The account page with numbered markers](../images/screens/account-annotated.en.png)

Open the page from your initials at the top right of the screen, then **My account**.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Language** | The language of the interface on every device. **Browser language** follows the browser. |
| <kbd>2</kbd> | **Storage** | The space you use, trash included, and your limit if you have one. |
| <kbd>3</kbd> | **Notifications** | Receive a summary of your [activity](12-activity.md) by e-mail or with the ntfy app. |
| <kbd>4</kbd> | **Presence in the chat** | Hides from everyone whether you are online. See [Presence](#presence). |
| <kbd>5</kbd> | **Password** | Changes your password. Your other devices are signed out, and your app passwords and API tokens end. |
| <kbd>6</kbd> | **Sign out everywhere** | Ends every session, this one included, and your app passwords and API tokens. |
| <kbd>7</kbd> | **Passkeys** | Adds or removes a passkey. |
| <kbd>8</kbd> | **Authenticator app** | Turns on a code from an app on your phone after your password. |
| <kbd>9</kbd> | **App passwords** | Makes a password for a WebDAV app on a computer or a phone. |
| <kbd>10</kbd> | **API tokens** | Makes a token for a script or a program such as Home Assistant. See [API tokens](#api-tokens). |

## Protect your account

A second factor protects your files if someone learns your password. Administrators need one to open the
administration.

- A **passkey** signs you in with your fingerprint, face or device PIN, and counts as two factors. Give it a name, such
  as `Phone`, type your current password and select **Add a passkey**.
- An **authenticator app** asks for a code from your phone after your password. Select **Set up an authenticator app**,
  add the key in the app, then type the code it shows. Keep the 10 recovery codes shown at that moment somewhere safe:
  each one signs you in once if you lose your phone. They are shown only once.

Once you have a second factor, Tidhold asks for your password and that factor again before you add, remove or renew one.
Someone who finds your computer open and knows your password cannot replace it. If you lost your phone, choose **Use a
recovery code instead**. If you only had a passkey and lost it, an administrator can reset your second factors.

## Notifications

Type an e-mail address or an ntfy topic, then select **Save**. An e-mail address receives a code first. Type it to
confirm the address. Until then, nothing else is sent to it. Anyone who knows an ntfy topic can read your summaries, so
use a topic that is hard to guess, or select **Generate**. Leave a field empty to stop. When the server cannot send
e-mail or ntfy messages, the section says so.

## Presence

In the [chat](13-chat.md), the people who can write to you see whether you are online, away or offline. Tick **Hide my
presence** to show no state at all, to everyone. It is saved at once, and you still see the presence of the others. The
section shows only while the chat is on.

## App passwords

WebDAV lets a computer or a phone app open your files as a network drive, or back up photos on its own. The section shows
the address and the user name to give the app. Make one app password per device, give it a name, and copy it at once:
it is not shown again. An app password opens your files only, never your account. **Revoke** cuts the device off.
[Back up a phone's photos](../guides/photo-backup.md) gives a worked example.

**Folder or file (optional)** limits the password to one folder of your files, such as `KeePass`. Click
**Choose a folder or a file** and pick it in the list. If you pick a file, the password opens the folder that holds it,
and the address of the file is shown with the new password, ready to give to the app. The device then sees that
folder as the top of the WebDAV address and nothing else: not your other files, nor the folders shared with you. The
list says which folder each password opens. If you rename or move the folder, the password follows it. If you delete
it, or replace it with another folder, the password opens nothing from then on, and the list says so. Revoke it and
make a new one.

When the server serves calendars and contacts, **What it opens** chooses between **My files** and
**My calendars and contacts**. A password for calendars and contacts opens no file, and a password for files opens no
calendar.

## Calendars and contacts

Your calendars and address books have their own screen: **Calendars and contacts** in the side bar or in the account
menu, shown when the server serves them. It lists your calendars and address books, with the address to give your calendar and contacts apps, and
the ones other accounts share with you. **Rename**, **Share** and **Delete** act on one of them, and the form under the
list creates a new calendar or address book. **Import** fills one of them from an `.ics` or a `.vcf` file exported
from another service, and shows under its row how many items were added, replaced or refused, with the reason for
each refusal. A deleted one goes to the [trash](06-trash.md), from which you can restore it.
[Sync calendars and contacts](../guides/calendars-and-contacts.md)
explains how to set up the apps.

## API tokens

An API token lets a script or a program use Tidhold in your name, with the rights you tick only, until the date you
choose. Select **Create an API token**, give it a name, tick its rights, choose how many days it lasts, and add the
networks it may come from if it always runs from home. Type your password to confirm. The token is shown once: copy it
at once. The list shows the rights, the networks, the end date and the last use of each token. **Revoke** stops it at
once. [API](../api.md) explains the rights and gives examples.

## Installable app

On a phone, a tablet or a computer whose browser allows it, the **App on this device** section installs Tidhold on the
home screen, in its own window. See [Phone and installable app](15-phone-app.md).

---

[← Chat](13-chat.md) · [User guide](../user-guide.md) · [Phone and installable app →](15-phone-app.md)
