#!/bin/sh
# First installation of Tidhold on a Debian or Ubuntu server, run as root from an extracted release archive:
#   sh deploy/install.sh /path/to/tidhold-<version>-linux-x64.tar.gz
# It creates the tidhold account, /opt/tidhold, /var/lib/tidhold and /etc/tidhold, installs the service, then lets
# tidholdctl install and check the release. Later releases are installed with: /opt/tidhold/bin/tidholdctl update <archive>
set -eu

# The account of the server reads what root installs, whatever the umask of this root.
umask 022

archive=${1:?Give the path of the release archive. SHA256SUMS.txt and SHA256SUMS.txt.sig must be beside it.}
here=$(dirname -- "$(readlink -f -- "$0")")
release=$(dirname -- "$here")
root=/opt/tidhold

if [ "$(id -u)" -ne 0 ]; then
  echo "Run this script as root." >&2
  exit 2
fi

id -u tidhold >/dev/null 2>&1 || useradd --system --home-dir /var/lib/tidhold --shell /usr/sbin/nologin tidhold
install -d -m 755 "$root" "$root/bin" "$root/releases"
install -d -m 750 -o tidhold -g tidhold /var/lib/tidhold
install -d -m 750 -o root -g tidhold /etc/tidhold
install -m 755 "$here/bin/tidhold-start" "$here/bin/tidholdctl" "$root/bin/"
# The guides write tidholdctl by its bare name: it must be on the PATH of root.
ln -sf "$root/bin/tidholdctl" /usr/local/bin/tidholdctl

# The administrator's settings survive every update: never overwrite them.
[ -f /etc/tidhold/tidhold.json ] || install -m 640 -o root -g tidhold "$here/settings/tidhold.json" /etc/tidhold/tidhold.json
# The group lets the backup service, which runs as tidhold, read the destination of the copies (ADR 0050).
[ -f /etc/tidhold/tidholdctl.json ] || install -m 640 -o root -g tidhold "$here/settings/tidholdctl.json" /etc/tidhold/tidholdctl.json

# The key that checks every later release (ADR 0017). It is never replaced: a forged archive cannot bring its own.
# This script comes from the archive it installs, so it cannot prove the archive genuine: get-tidhold.sh, or the
# openssl check in the installation guide, does that before this script runs.
if [ ! -f /etc/tidhold/release-signing.pub ]; then
  install -m 644 "$here/release-signing.pub" /etc/tidhold/release-signing.pub
  echo "Release key installed, SHA-256 fingerprint $(sha256sum /etc/tidhold/release-signing.pub | cut -d ' ' -f 1)."
fi

install -m 644 "$here/systemd/tidhold.service" /etc/systemd/system/tidhold.service
# Installed but not enabled: "tidholdctl backup --enable" starts the timer once a destination is set (ADR 0050).
install -m 644 "$here/systemd/tidhold-backup.service" "$here/systemd/tidhold-backup.timer" /etc/systemd/system/
systemctl daemon-reload
systemctl enable tidhold

export Tidhold__Releases__InstallDirectory="$root"
export TIDHOLDCTL_SETTINGS=/etc/tidhold/tidholdctl.json
# Run from a folder under /opt/tidhold, as an update does: /tmp, where archives are often extracted, may be noexec.
ctl=$(mktemp -d "$root/.ctl-XXXXXX")
trap 'rm -rf "$ctl"' EXIT
cp -a "$release/ctl/." "$ctl/"
"$ctl/tidholdctl" update "$archive"
