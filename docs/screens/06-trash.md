# Trash

[← Versions](05-versions.md) · [User guide](../user-guide.md) · [Search →](07-search.md) · [Version française](06-trash.fr.md)

![The trash with numbered markers](../images/screens/trash-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Empty trash** | Deletes everything in the trash for good, after a confirmation. This cannot be undone. |
| <kbd>2</kbd> | Retention | How many days deleted entries stay in the trash. |
| <kbd>3</kbd> | **Filter by name** | Searches the whole trash for the entries whose name contains what you type. |
| <kbd>4</kbd> | **Restore** | Puts the entry back where it was. |
| <kbd>5</kbd> | **Delete for good** | Deletes this entry for good, after a confirmation. This cannot be undone. |
| <kbd>6</kbd> | Time left | When the entry will be deleted for good. |

## Notes

- Deleted files and folders stay 30 days by default, then they are deleted for good. See
  [Trash](../configuration.md#trash) in the configuration reference.
- **Filter by name** ignores case and accents. Add a `/` to search the original place too: `photos/` finds what was in the
  `Photos` folder. A folder deleted in one go is a single entry. The filter does not look at the files inside it, so
  search for the name of the folder.
- When the trash holds more than 1,000 entries, only the newest are shown. The filter finds the others too.
- The list keeps itself up to date. If Tidhold Sync or another device goes on deleting files, they show up here after a few
  seconds, even when you have just emptied the trash.
- While you filter, **Empty trash** is hidden, because it deletes everything, including what the filter hides.
- An entry deleted by someone you share a folder with comes to your trash, since you own the folder. The **Deleted**
  column says who deleted it.
- **Restore** puts the entry back at its place and recreates the missing folders. If the name was taken in the meantime,
  the entry comes back with a number, such as `Ancien devis (2).pdf`. The line then says where it was restored to.
- Deleted calendars and address books come to the trash too, with the number of their events or contacts. **Restore**
  brings one back to **Calendars and contacts** with everything in it and its shares. If you made another one with the
  same name meanwhile, it comes back with a number, such as `Family (2)`. The apps that sync it download it again in full.
- The trash counts in your storage. Empty it to free space.
- Deleting thousands of files for good takes a while. The line says **Deleting…** until it is done, and you can go on with
  something else in Tidhold meanwhile.

---

[← Versions](05-versions.md) · [User guide](../user-guide.md) · [Search →](07-search.md)
