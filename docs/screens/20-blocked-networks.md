# Administration: blocked networks

[← Administration: storage](19-storage.md) · [User guide](../user-guide.md) · [Administration: settings →](21-settings.md)

![The blocked networks tab with numbered markers](../images/screens/blocked-networks-annotated.en.png)

Requests from a blocked network are refused before anything else. Use it against an address that keeps trying
passwords, for example.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Network or address** | An address such as `203.0.113.7`, or a network such as `203.0.113.0/24`. |
| <kbd>2</kbd> | **Reason** | A note for the other administrators. |
| <kbd>3</kbd> | **Duration** | 1 hour, 1 day, 7 days, 30 days, or no end. |
| <kbd>4</kbd> | **Block** | Blocks the network at once. |
| <kbd>5</kbd> | A blocked network | The network, the reason and the end of the block. |
| <kbd>6</kbd> | **Unblock** | Removes the block, after a confirmation. Requests from this network are accepted again. |

## Notes

- Your own address and the address of the reverse proxy cannot be blocked, so that you cannot lock yourself out.
- Behind a reverse proxy, the address checked is the real address of the client only once the proxy is declared. The
  [Diagnostics](22-diagnostics.md) tab shows whether it is.
- See [Block list](../configuration.md#block-list) in the configuration reference.

---

[← Administration: storage](19-storage.md) · [User guide](../user-guide.md) · [Administration: settings →](21-settings.md)
