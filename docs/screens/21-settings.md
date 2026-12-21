# Administration: settings

[← Administration: blocked networks](20-blocked-networks.md) · [User guide](../user-guide.md) · [Administration: diagnostics →](22-diagnostics.md)

![The settings tab with numbered markers](../images/screens/settings-annotated.en.png)

The settings tab shows every setting of the server, with its value and where the value comes from. The meaning of each
setting is in the [configuration reference](../configuration.md).

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Filter** | Shows only the settings whose name or value holds the text, here `RetentionDays`. |
| <kbd>2</kbd> | Setting name | The name, where its value comes from (**Default**, **Settings file** or **Changed here**), and whether a change applies after a restart. |
| <kbd>3</kbd> | Value | The value in use. |
| <kbd>4</kbd> | Change | A field to change the value, with **Save** and **Reset**. **Settings file only** marks a setting that cannot be changed here. |

## Notes

- A value changed here wins over the settings file. **Reset** returns to the value of the settings file.
- Settings that decide who reaches the server, where data lives and which programs run can only be changed in the
  settings file. See [Settings changed in the administration](../configuration.md#settings-changed-in-the-administration).
- Some changes apply after a restart. The tab then shows **Restart the server**. A restart cuts the uploads and
  downloads in progress, and the server is back in a few seconds.

---

[← Administration: blocked networks](20-blocked-networks.md) · [User guide](../user-guide.md) · [Administration: diagnostics →](22-diagnostics.md)
