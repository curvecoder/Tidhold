# Administration: diagnostics

[← Administration: settings](22-settings.md) · [User guide](../user-guide.md) · [Version française](23-diagnostics.fr.md)

![The diagnostics tab with numbered markers](../images/screens/diagnostics-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | Facts | Version, start time, memory, runtime, data folder, how requests reach the server through the proxy, previews and recent errors. |
| <kbd>2</kbd> | **Checks** | The health checks of the server: data folder, database, free space and storage locations. |
| <kbd>3</kbd> | **Download report** | Downloads these facts as a file. The report holds no password or token: you can attach it to a question. |
| <kbd>4</kbd> | **Refresh** | Runs the checks again. |
| <kbd>5</kbd> | **Notifications** | Where alerts go. **Send a test notification** checks each channel. |

## Notes

- The **Proxy** line tells whether the server trusts the reverse proxy in front of it. When it says a proxy is not
  trusted, every client shares one address, which weakens the protection against password guessing. See
  [Reverse proxy](../configuration.md#reverse-proxy) in the configuration reference.
- When an update failed and the server went back to the previous release, a **Last update** line says so.
- Alerts and their channels are described in [Diagnostics and notifications](../operations/notifications.md).

---

[← Administration: settings](22-settings.md) · [User guide](../user-guide.md)
