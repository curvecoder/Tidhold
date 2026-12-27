# Administration: storage

[← Administration: groups](18-groups.md) · [User guide](../user-guide.md) · [Administration: blocked networks →](20-blocked-networks.md) · [Version française](19-storage.fr.md)

![The storage tab with numbered markers](../images/screens/storage-annotated.en.png)

A storage location is a folder of the server that holds homes, such as a second disk. Each account has its home in one
location.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Location name** | The name shown for the location, such as `Disque USB`. |
| <kbd>2</kbd> | **Folder on the server** | A folder the server can write to, for example a disk mounted in the container. It must not be inside another location. |
| <kbd>3</kbd> | **Add the location** | Adds the location. |
| <kbd>4</kbd> | **Storage locations** | The locations, their folder and the number of homes in each. A location that cannot be reached is marked, also when its folder is there but the disk is not mounted. |
| <kbd>5</kbd> | **Make default** | New accounts get their home in this location. |
| <kbd>6</kbd> | **User** | The account whose files you want to move. |
| <kbd>7</kbd> | **Move to** | The location to move them to. |
| <kbd>8</kbd> | **Move the files** | Starts the move, after a confirmation. |
| <kbd>9</kbd> | **Moves** | The moves asked for and their status. |

## Notes

- **Remove** is shown for a location that holds no home and is not the default. The folder stays on the disk.
- During a move, the files are copied and checked, then the home switches to the new location. The files stay
  read-only until the move ends. **Cancel** stops a move and removes the copy made so far.
- The old folder is kept after the move. **Delete old copy** removes it, after a confirmation. This cannot be undone.
- See [Moving homes](../configuration.md#moving-homes) in the configuration reference.

---

[← Administration: groups](18-groups.md) · [User guide](../user-guide.md) · [Administration: blocked networks →](20-blocked-networks.md)
