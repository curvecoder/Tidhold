# Uploads

[← Gallery and viewer](03-gallery-and-viewer.md) · [User guide](../user-guide.md) · [Versions →](05-versions.md) · [Version française](04-uploads.fr.md)

![The uploads panel with numbered markers](../images/screens/uploads-annotated.en.png)

The panel opens at the bottom of the screen while files are sent. It lists the files being sent, the files that failed
and the files whose name is already taken.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | Summary | Files sent out of the total, the amount sent, and the number of failed files or taken names. |
| <kbd>2</kbd> | Progress bar | Progress of all the uploads together. |
| <kbd>3</kbd> | A file with a taken name | A file of the same name already exists in the folder. Nothing was replaced. |
| <kbd>4</kbd> | **Replace** | Sends the file again over the existing one. The previous content is kept as a version. |
| <kbd>5</kbd> | **Clear finished uploads** | Removes the finished, failed and taken lines from the panel. |

## Other buttons

- **Cancel** next to a file, or **Cancel all**, stops sending.
- **Retry failed** sends the failed files again.
- **Replace all** replaces every file whose name was taken.

## Notes

- A file can weigh up to 10 GiB by default. Your administrator may have set another limit (see
  [Files](../configuration.md#files) in the configuration reference).
- An upload stops when your storage limit would be passed, or when the disk of the server would be almost full.
- When the server asks the browser to slow down, the panel says so and the uploads resume by themselves a few seconds
  later.
- On a phone or a tablet, **Upload photos** in the **New** menu opens the photo library directly. See
  [Phone and installable app](15-phone-app.md).

---

[← Gallery and viewer](03-gallery-and-viewer.md) · [User guide](../user-guide.md) · [Versions →](05-versions.md)
