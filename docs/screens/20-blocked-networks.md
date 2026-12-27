# Administration: blocked networks

[← Administration: storage](19-storage.md) · [User guide](../user-guide.md) · [Administration: allowed networks →](21-allowed-networks.md) · [Version française](20-blocked-networks.fr.md)

![The blocked networks tab with numbered markers](../images/screens/blocked-networks-annotated.en.png)

Requests from a blocked network are refused before anything else. Use it against an address that keeps trying
passwords, for example.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | **Network or address** | An address such as `203.0.113.7`, or a network such as `203.0.113.0/24`. |
| <kbd>2</kbd> | **Reason** | A note for the other administrators. |
| <kbd>3</kbd> | **Duration** | 1 hour, 1 day, 7 days, 30 days, or no end. |
| <kbd>4</kbd> | **Block** | Blocks the network at once. |
| <kbd>5</kbd> | A blocked network | The network, the reason, when the block started and when it ends. |
| <kbd>6</kbd> | **Unblock** | Removes the block, after a confirmation. Requests from this network are accepted again. |
| <kbd>7</kbd> | **Automatic** | A ban Tidhold added by itself, with the sign-in lockouts that caused it. |

## Notes

- Your own address and the address of the reverse proxy cannot be blocked, so that you cannot lock yourself out.
- An address locked out 3 times within 24 hours for failed sign-ins is banned for 30 days without anyone's help. You
  lift an automatic ban like any other. The loopback, the proxy and the [allowed networks](21-allowed-networks.md) are
  never banned. See [Automatic bans](../configuration.md#automatic-bans).
- Behind a reverse proxy, the address checked is the real address of the client only once the proxy is declared. The
  [Diagnostics](23-diagnostics.md) tab shows whether it is.
- See [Block list](../configuration.md#block-list) in the configuration reference.

---

[← Administration: storage](19-storage.md) · [User guide](../user-guide.md) · [Administration: allowed networks →](21-allowed-networks.md)
