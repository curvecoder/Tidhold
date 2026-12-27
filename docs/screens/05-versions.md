# Versions

[← Uploads](04-uploads.md) · [User guide](../user-guide.md) · [Trash →](06-trash.md) · [Version française](05-versions.fr.md)

![The versions panel with numbered markers](../images/screens/versions-annotated.en.png)

When a file is replaced, its previous content is kept as a version. This happens with **Replace** in the uploads panel,
when a WebDAV client saves the file, and when you restore a version. Open the panel with the **Versions** button of a
file in the list.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | Retention | How long a version is kept after the file is replaced. |
| <kbd>2</kbd> | A version | When the file was replaced, by whom, and the size of the content kept. The newest comes first. |
| <kbd>3</kbd> | **Download** | Downloads this earlier content without changing the file. |
| <kbd>4</kbd> | **Restore** | Puts this content back in the file, after a confirmation. The current content is kept as a version. |
| <kbd>5</kbd> | **Delete** | Deletes this version, after a confirmation. It cannot be restored afterwards. |
| <kbd>6</kbd> | **Close** | Closes the panel. |

## Notes

- By default a version is kept 30 days and a file keeps at most 10 versions. The oldest goes when a new one is kept.
  See [Versions](../configuration.md#versions) in the configuration reference.
- When the administrator switches versions off, the panel says so and replacing a file no longer keeps its previous
  content. Versions already kept stay until they expire.

---

[← Uploads](04-uploads.md) · [User guide](../user-guide.md) · [Trash →](06-trash.md)
