# Public links page

[← Drop links](11-drop-links.md) · [User guide](../user-guide.md) · [Activity →](12-activity.md) · [Version française](24-public-links-page.fr.md)

The **Public links** page lists every link you made, share links and drop links, in one place. Open it with
**Public links** in the side bar.

![The public links page with numbered markers](../images/screens/links-page-annotated.en.png)

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Public links** | Opens this page from the side bar. |
| <kbd>2</kbd> | **Show** | Shows all links, only the links that still work, or only the expired ones. Links that still work come first, the one that expires soonest at the top. |
| <kbd>3</kbd> | File or folder | What the link gives. Select it to open the folder that holds it, or the folder itself for a folder link. |
| <kbd>4</kbd> | **Kind** | **Share link** for a link that lets visitors download, **Drop link** for a link that lets them send files. |
| <kbd>5</kbd> | **Expires** | When the link stops working. The **Created**, **Password** and **Use** columns beside it give the day it was made, whether a password protects it, and its downloads or what it received of its amount. |
| <kbd>6</kbd> | **State** | **Active**, **Limit reached** when the downloads or the amount are used up, or **Expired**. |
| <kbd>7</kbd> | **Extend** | Opens a date field to choose a new expiry, from tomorrow to the longest lifetime the server allows. **Save** applies it. An expired link works again. |
| <kbd>8</kbd> | **Delete** | Deletes the link after a confirmation. Its address stops working at once. |

## On a phone

![The public links page on a phone with numbered markers](../images/screens/phone-links-annotated.en.png)

Each link becomes a card, with each value under its name: the file or folder <kbd>1</kbd>, the expiry <kbd>2</kbd> and the
buttons <kbd>3</kbd>.

## Notes

- The address of a link is shown only once, when you make it. The page cannot copy it again. To send a link again, make a
  new one from the file or folder. See [Public links](10-public-links.md).
- An expired link stays on the page for 30 days, unless the administrator chose another delay, so that you can extend it.
  The server then removes the link. The file or folder it opened stays, and so do the files received through a drop link.
- A new expiry follows the same rule as a new link: 90 days at most by default, counted from today. See
  [Public links](../configuration.md#public-links) in the configuration reference.
- A link to a file or folder deleted outside Tidhold cannot be extended. Delete it and make a new one.
- The page shows at most 1000 links, those that expire last. A message says so when some are left out.
- Only your own links are listed, and no one else sees them.

---

[← Drop links](11-drop-links.md) · [User guide](../user-guide.md) · [Activity →](12-activity.md)
