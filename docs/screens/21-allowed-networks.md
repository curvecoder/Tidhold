# Administration: allowed networks

[← Administration: blocked networks](20-blocked-networks.md) · [User guide](../user-guide.md) · [Administration: settings →](22-settings.md) · [Version française](21-allowed-networks.fr.md)

![The allowed networks tab with numbered markers](../images/screens/allowed-networks-annotated.en.png)

Here you choose the networks Tidhold answers from. Both lists are empty at first, and every network is allowed. Links
you send stay open to everyone, whatever the lists say.

| Marker | Element | What it does |
|---|---|---|
| <kbd>1</kbd> | Your address | The address Tidhold sees for you. A list that is not empty must contain it. |
| <kbd>2</kbd> | **Administration** | When not empty, the administration screens answer only to these networks. |
| <kbd>3</kbd> | **Signed-in area** | When not empty, sign-in and every page of a signed-in user answer only to these networks. |
| <kbd>4</kbd> | An allowed network | A network such as `192.168.1.0/24`, or a single address. |
| <kbd>5</kbd> | **Remove** | Takes the network out of the list. |
| <kbd>6</kbd> | **Network or address** | The network to add. |
| <kbd>7</kbd> | **Add** | Adds the network to the list. |
| <kbd>8</kbd> | **Add my address** | Adds the address shown at the top. |

## Notes

- Each change asks for your password and second factor again, then appears in the activity of the other
  administrators.
- A list that leaves out your own address is refused, so that you do not shut yourself out.
- If the settings file names the administration networks, they apply and this tab only shows them.
- Shared links, drop links and the health checks stay open from everywhere.
- If you lose access after moving to a new address, run `tidholdctl allowed-networks clear` on the server. See
  [Allowed networks](../configuration.md#allowed-networks) in the configuration reference.

---

[← Administration: blocked networks](20-blocked-networks.md) · [User guide](../user-guide.md) · [Administration: settings →](22-settings.md)
