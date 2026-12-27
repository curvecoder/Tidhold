# Administration: settings

[← Administration: allowed networks](21-allowed-networks.md) · [User guide](../user-guide.md) · [Administration: diagnostics →](23-diagnostics.md) · [Version française](22-settings.fr.md)

![The settings tab with numbered markers](../images/screens/settings-annotated.en.png)

The settings tab shows every setting of the server, with a short description, its value and where the value comes
from. The full reference of each setting is in the [configuration reference](../configuration.md).

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Filter** | Shows only the settings whose name, description or value holds the text, here `RetentionDays`. |
| <kbd>2</kbd> | Setting name | The name, what the setting does, where its value comes from (**Default**, **Settings file** or **Changed here**), and whether a change applies after a restart. **Needs your password** marks a sensitive setting. |
| <kbd>3</kbd> | Value | The value in use. |
| <kbd>4</kbd> | Change | A field to change the value, with **Save** and **Reset**. **Settings file only** marks a setting that cannot be changed here, followed by the reason. |

## Notes

- A value changed here wins over the settings file. **Reset** returns to the value of the settings file.
- Settings that decide where data lives, who reaches the server, which programs run and where alerts go can only be
  changed in the settings file. The reason is shown next to them.
- A sensitive setting loosens a protection or deletes users' data when it is changed, such as the sign-in lockout,
  the rate limit or the trash retention. The first time you save or reset one, a dialog asks for your password and the code of your authenticator app, or your
  passkey. The confirmation lasts five minutes by default. The other administrators see each change in their
  activity feed. See [Settings changed in the administration](../configuration.md#settings-changed-in-the-administration).
- Some changes apply after a restart. The tab then shows **Restart the server**. A restart cuts the uploads and
  downloads in progress, and the server is back in a few seconds.

---

[← Administration: allowed networks](21-allowed-networks.md) · [User guide](../user-guide.md) · [Administration: diagnostics →](23-diagnostics.md)
