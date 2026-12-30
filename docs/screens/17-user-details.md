# Administration: user details

[← Administration: users](16-admin-users.md) · [User guide](../user-guide.md) · [Administration: groups →](18-groups.md) · [Version française](17-user-details.fr.md)

![The user details panel with numbered markers](../images/screens/user-details-annotated.en.png)

The panel opens when you select a user in the users table. Changing the role, the second factors or the status of the
account asks for a confirmation first.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Make administrator** | Gives the administrator role. On an administrator, **Remove the administrator role** takes it back. The account and its files are kept. |
| <kbd>2</kbd> | **Create a reset link** | Creates a link that lets the person choose a new password. It works once and stays valid one day. |
| <kbd>3</kbd> | **Storage limit** | The space this account may use, trash and unfinished uploads included, with its unit. Empty follows the default limit, 0 removes the limit. |
| <kbd>4</kbd> | **Request limit** | Requests this account may make per window. Empty follows the general limit. A value below the general limit also slows down the synchronisation of the account. |
| <kbd>5</kbd> | **Save the limits** | Saves both limits. |
| <kbd>6</kbd> | **Security** | The second factors of the account. **Reset second factors** removes its authenticator app and passkeys, for a person who lost their phone. |
| <kbd>7</kbd> | **API tokens** | How many API tokens the account holds. **Revoke all tokens** stops every program that uses one, for example after a lost laptop. |
| <kbd>8</kbd> | **Disable the account** | Ends the sessions at once. The person can no longer sign in until the account is enabled again. |
| <kbd>9</kbd> | **Delete the account** | Deletes the account. Shares and public links are deleted at once. The files are kept under **Deleted accounts** until you remove them. Tidhold asks for your password and your second factor first. |
| <kbd>10</kbd> | **Close the panel** | Comes back to the table. The <kbd>Esc</kbd> key does the same. |

The server keeps at least one active administrator. Removing the role, disabling or deleting the last account that holds
it and is not disabled is refused with a message: make another account an administrator first. Nobody can do these
actions on their own account either.

The panel of a [service account](16-admin-users.md#service-accounts) shows only what applies to it: its API tokens,
with **Create an API token** and **Revoke** for each one, and the actions to disable or delete it.

The default storage limit applies to every account without a limit of its own. See
[Quotas](../configuration.md#quotas) in the configuration reference.

---

[← Administration: users](16-admin-users.md) · [User guide](../user-guide.md) · [Administration: groups →](18-groups.md)
