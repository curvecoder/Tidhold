# Drop links

[← Public links](10-public-links.md) · [User guide](../user-guide.md) · [Public links page →](24-public-links-page.md) · [Version française](11-drop-links.fr.md)

A drop link lets someone without an account send files into one of your folders, without seeing what it holds. It is
useful to collect the photos of a party from the guests.

## Making a drop link

![The drop link panel with numbered markers](../images/screens/drop-link-panel-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Only send files into it** | Makes a drop link instead of a download link. Shown for folders only. |
| <kbd>2</kbd> | **Expires in (days)** | The number of days the link works. |
| <kbd>3</kbd> | **Password (optional)** | A password the visitor types before sending. |
| <kbd>4</kbd> | **Most it may receive (MB)** | The total size the link accepts. Once reached, the link refuses new files. |
| <kbd>5</kbd> | **Create link** | Makes the link. Copy it at once: it is shown only once. |
| <kbd>6</kbd> | A link | A drop link that still works, with what it received so far. **Revoke** stops it at once. |

## What the visitor sees

![The page of a drop link with numbered markers](../images/screens/drop-link-page-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | Name | The name of the folder the files go to. |
| <kbd>2</kbd> | **Files** | The visitor chooses one or more files. |
| <kbd>3</kbd> | Room left | How much the link can still receive. |
| <kbd>4</kbd> | **Send** | Sends the files. |

## Notes

- The visitor never sees the files of the folder. After sending, the page lists only the names of the files just sent.
- A file whose name is taken in the folder is saved with a number instead of replacing the existing one.
- Each file received appears in your [activity](12-activity.md).
- By default a drop link receives at most 10,240 MB in all, 100 files at a time and 1,000 files in all. See
  [Public links](../configuration.md#public-links) in the configuration reference.

---

[← Public links](10-public-links.md) · [User guide](../user-guide.md) · [Public links page →](24-public-links-page.md)
