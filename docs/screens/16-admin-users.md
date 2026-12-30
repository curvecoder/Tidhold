# Administration: users

[← Phone and installable app](15-phone-app.md) · [User guide](../user-guide.md) · [Administration: user details →](17-user-details.md) · [Version française](16-admin-users.fr.md)

![The users tab with numbered markers](../images/screens/admin-users-annotated.en.png)

The **Administration** entry, under **Server** in the side bar and in the account menu, is shown to administrators only. It needs a session opened with a second
factor: sign in with a passkey or your authenticator app.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | Tabs | Users, groups, storage, blocked networks, allowed networks, settings and diagnostics. |
| <kbd>2</kbd> | **User name** | The sign-in name of a new account. The display name is optional. Tick **Administrator** to make it an administrator. |
| <kbd>3</kbd> | **Create and get an invitation link** | Creates the account and shows its invitation link. Send it to the person, who chooses a password with it. |
| <kbd>4</kbd> | **New service account** | Creates the account of a program, such as Home Assistant. See [Service accounts](#service-accounts). |
| <kbd>5</kbd> | **Users** | Every account, with its status, its storage and its second factors. |
| <kbd>6</kbd> | A user | Opens the details panel of the account. See [User details](17-user-details.md). |
| <kbd>7</kbd> | **Deleted accounts** | Deleted accounts whose files are still kept. **Remove files** deletes them for good, after a confirmation. Tidhold then asks for your password and your second factor. |

## Statuses

| Status | Meaning |
|---|---|
| **Active** | The person can sign in. |
| **Invited** | The person has not chosen a password yet. |
| **Disabled** | The account cannot sign in until it is enabled again. |
| **Locked until** | Too many wrong passwords. The lock ends by itself. |

## Service accounts

A service account lets a program write in the chat, for example Home Assistant telling someone the front door is open.
It has a name only: no password, no second factor, no files. It never signs in to the interface and cannot become an
administrator. The table marks it **Service**. Open it to give it API tokens, with the chat rights only. The token is
shown once. People find it in the chat and start a conversation with it, or add it to a group conversation. It writes
nowhere else. [API](../api.md#messages-from-home-assistant) gives the Home Assistant setup.

## Notes

- The invitation link works once and stays valid 7 days. If it expires, create a reset link from the details panel.
- The files of a deleted account stay in the `deleted` folder of their storage location until you remove them. Removing
  them cannot be undone.
- To open the administration from some networks only, see
  [Administration](../configuration.md#administration) in the configuration reference.

---

[← Phone and installable app](15-phone-app.md) · [User guide](../user-guide.md) · [Administration: user details →](17-user-details.md)
