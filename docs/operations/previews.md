# Thumbnails and document previews

[Documentation](../README.md) · [Version française](previews.fr.md)

Tidhold shows thumbnails of images and PDF previews of documents (ADR 0011). Thumbnails and PDF files work without any
setup. Office documents (Word, Excel, PowerPoint, OpenDocument) need LibreOffice on the server.

## Thumbnails

Thumbnails are made by libvips, shipped with Tidhold. They are WebP images of at most 256 pixels, kept in the cache
folder (`cache/thumbnails` in the data directory by default). The cache can be deleted at any time. Thumbnails are made
again when they are next asked for.

Photos taken in HEIC on an iPhone have no thumbnail: the bundled libvips does not decode HEVC. JPEG, PNG, WebP, GIF, TIFF
and AVIF have one.

Each thumbnail is made by a separate process that sees a copy of one image and nothing else of the server (ADR 0018).
When bubblewrap can create a sandbox on the machine, `get-tidhold.sh` installs `/usr/local/bin/tidhold-thumbnail` and
sets `Tidhold:Thumbnails:SandboxCommand` to it, in `/etc/systemd/system/tidhold.service.d/thumbnails.conf`: the process
then has no network and sees only the image. To check it after a change of the container:

```bash
bwrap --ro-bind / / --unshare-all true && echo "sandbox available"
systemctl show tidhold -p Environment
```

If thumbnails stop appearing, `journalctl -u tidhold` names the image and the reason (time limit, sandbox that cannot
start, unsupported file). Administration, Diagnostics shows the last failed thumbnail or document preview with its
reason.

## Photos, videos and music in the browser

The gallery view and the viewer show photos and play videos and music in the browser (ADR 0033). Which files they
open is set by `Tidhold:MediaTypes`, extension by extension, with the content type each is sent with. Only image, video
and audio types are accepted, never SVG. The browser plays what it can: most browsers play MP4 (H.264) and WebM, but
not HEIC photos or some MOV videos. Those still download from the viewer.

Through a public link, the same files open in the browser and show a thumbnail, unless the link has a download limit:
such a link only offers downloads. A thumbnail that failed is not tried again until the file changes. Deleting the cache
folder tries every one again.

## Turn on office document previews

1. Install LibreOffice in the container, without its desktop parts:

   ```bash
   apt install --no-install-recommends libreoffice-writer libreoffice-calc libreoffice-impress
   ```

2. Set its path in `/etc/tidhold/tidhold.json`, under `Tidhold` (or the `Tidhold__Previews__LibreOfficePath` environment variable):

   ```json
   "Previews": { "LibreOfficePath": "/usr/bin/soffice" }
   ```

3. Restart Tidhold. If the path names no file, Tidhold does not start and names the setting.

Each conversion costs 100 to 200 MB of memory while it runs. Conversions run one at a time by default
(`MaximumConcurrentConversions`). A container with 1 GB of memory is enough.

## Isolate LibreOffice

LibreOffice opens documents users uploaded. A document can link to other files or to addresses, which LibreOffice may
read while converting and copy into the PDF. Tidhold already:

- copies each document into its own conversion folder, so LibreOffice never reads the users' folders directly;
- gives LibreOffice a profile that turns off macros, Java and the update of links;
- gives LibreOffice none of its environment variables, so settings passed that way (secrets included) stay with Tidhold.

LibreOffice still runs as the Tidhold user and could read any file that user can. On a server open to the Internet, run
it in a sandbox that only sees the conversion folder and has no network. `deploy/libreoffice/tidhold-soffice` does this
with bubblewrap:

```bash
apt install bubblewrap
install -m 755 deploy/libreoffice/tidhold-soffice /usr/local/bin/tidhold-soffice
```

then set `"LibreOfficePath": "/usr/local/bin/tidhold-soffice"` and open the preview of a `.docx` to check. In an
unprivileged LXC container, if bubblewrap reports that it cannot create a namespace, turn on the container option
`nesting=1` in Proxmox. `get-tidhold.sh` does all of this, and tests the sandbox inside the service
([hardening](hardening.md#5-sandboxes-for-thumbnails-and-office-previews)).

When a conversion fails, the preview page says that the preview could not be made, and the reason (with the last lines
LibreOffice or bubblewrap wrote) goes to the journal and to Administration, Diagnostics. A file type without a preview
says so instead. Through the API, the first answers `422` and the second `415`.

As a second layer, forbid new outbound connections to the user Tidhold runs as. Tidhold itself opens
none, unless you turned on alerts or notifications that go through the Internet: this rule would stop them. With nftables,
for a user named `tidhold`:

```bash
nft add table inet tidhold
nft add chain inet tidhold output '{ type filter hook output priority 0; }'
nft add rule inet tidhold output meta skuid tidhold ct state new oif != lo drop
```

Only new connections are dropped: answers to the proxy still leave, since they belong to connections the proxy opened.
This rule leaves the server's own loopback open. The sandbox above closes it for LibreOffice.

## Keep libvips and LibreOffice up to date

Both read files that anyone with an account can upload. libvips is updated with Tidhold. Update LibreOffice with the
system (`apt upgrade`) at least monthly.
