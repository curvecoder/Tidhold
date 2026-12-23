#!/bin/sh
# Installs Tidhold on a Debian or Ubuntu server, or updates it when it is already installed. Run it as root:
#   curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
#   sh get-tidhold.sh [--version <x.y.z>] [--with-office | --without-office]
#
# It downloads the release for this machine, checks its signature with the release key written below BEFORE running
# anything from it, installs the packages Tidhold needs, then runs the archive's install.sh (first installation) or
# tidholdctl update (later ones). Settings, as environment variables:
#   TIDHOLD_VERSION        release to install, "latest" by default
#   TIDHOLD_OFFICE         ask | yes | no: install LibreOffice and bubblewrap for Office previews, "ask" by default
#   TIDHOLD_REPOSITORY     GitHub repository of the releases, curvecoder/Tidhold by default
#   TIDHOLD_RELEASES_URL   where release files are downloaded from, the repository's GitHub releases by default
#   TIDHOLD_API_URL        GitHub API used to find the latest release, https://api.github.com by default
set -eu

repository=${TIDHOLD_REPOSITORY:-curvecoder/Tidhold}
version=${TIDHOLD_VERSION:-latest}
office=${TIDHOLD_OFFICE:-ask}
releases_url=${TIDHOLD_RELEASES_URL:-https://github.com/$repository/releases/download}
api_url=${TIDHOLD_API_URL:-https://api.github.com}

# Downloads go over HTTPS only, redirects included. file:// is accepted only when a setting names it, for tests.
fetch() {
  case $1 in
    file://*) curl -fsSL --retry 3 "$@" ;;
    *) curl -fsSL --retry 3 --proto '=https' --proto-redir '=https' "$@" ;;
  esac
}

# The trust anchor. It comes with this script from the repository, never from the downloaded archive, so a forged
# archive cannot bring its own key (ADR 0017). A test checks that it equals deploy/release-signing.pub.
release_key='-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEDfehIBZ80wyL2km7PqJJfMgY8kH4
lYLNXRH9IpXmj0w33l93btAGkAP324wGXAHBQZ0jsfzdmS9GTvTkR1sLCg==
-----END PUBLIC KEY-----'

fail() {
  echo "get-tidhold: $*" >&2
  exit 2
}

while [ $# -gt 0 ]; do
  case $1 in
    --version) [ $# -ge 2 ] || fail "--version needs a version number."; version=$2; shift 2 ;;
    --with-office) office=yes; shift ;;
    --without-office) office=no; shift ;;
    *) fail "unknown option $1. Usage: sh get-tidhold.sh [--version <x.y.z>] [--with-office | --without-office]" ;;
  esac
done

[ "$(id -u)" -eq 0 ] || fail "run this script as root."
command -v apt-get >/dev/null 2>&1 || fail "this script needs Debian or Ubuntu (apt-get was not found)."
case $office in ask | yes | no) ;; *) fail "TIDHOLD_OFFICE must be ask, yes or no, not '$office'." ;; esac

case $(uname -m) in
  x86_64 | amd64) runtime=linux-x64 ;;
  aarch64 | arm64) runtime=linux-arm64 ;;
  *) fail "no release is built for the processor $(uname -m)." ;;
esac

echo "Installing the packages Tidhold needs..."
export DEBIAN_FRONTEND=noninteractive
apt-get update -qq
# .NET reads TLS certificates and calls OpenSSL. openssl also checks the release signature below.
apt-get install -y -qq --no-install-recommends ca-certificates curl openssl tar coreutils >/dev/null

if [ "$version" = latest ]; then
  version=$(fetch "$api_url/repos/$repository/releases/latest" | sed -n 's/^ *"tag_name": *"v\{0,1\}\([^"]*\)".*/\1/p' | head -n 1)
  [ -n "$version" ] || fail "the latest release of $repository could not be found at $api_url."
fi
# The version also names files and folders: accept only the characters a release version uses.
case $version in
  [0-9]*) ;;
  *) fail "'$version' is not a release version." ;;
esac
case $version in
  *[!0-9A-Za-z.+-]* | *..*) fail "'$version' is not a release version." ;;
esac

if [ -f /opt/tidhold/current-release ] && [ "$(cat /opt/tidhold/current-release)" = "$version" ] \
  && systemctl is-active --quiet tidhold 2>/dev/null; then
  echo "Tidhold $version is already installed: nothing to do."
  exit 0
fi

work=$(mktemp -d)
ctl=
trap 'rm -rf -- "$work" ${ctl:+"$ctl"}' EXIT
trap 'exit 130' INT TERM
archive=tidhold-$version-$runtime.tar.gz
echo "Downloading Tidhold $version for $runtime..."
for file in "$archive" SHA256SUMS.txt SHA256SUMS.txt.sig; do
  fetch "$releases_url/v$version/$file" -o "$work/$file" || fail "$releases_url/v$version/$file could not be downloaded."
done

printf '%s\n' "$release_key" >"$work/release-signing.pub"
base64 -d "$work/SHA256SUMS.txt.sig" >"$work/signature.der" 2>/dev/null || fail "SHA256SUMS.txt.sig is not a signature."
openssl dgst -sha256 -verify "$work/release-signing.pub" -signature "$work/signature.der" "$work/SHA256SUMS.txt" >/dev/null 2>&1 \
  || fail "SHA256SUMS.txt is not signed by the Tidhold release key: the download may have been altered. Nothing was installed."
expected=$(awk -v name="$archive" '$2 == name || $2 == "*" name { print $1 }' "$work/SHA256SUMS.txt")
[ -n "$expected" ] || fail "SHA256SUMS.txt does not list $archive. Nothing was installed."
actual=$(sha256sum "$work/$archive" | cut -d ' ' -f 1)
[ "$expected" = "$actual" ] || fail "$archive does not match its checksum: download it again. Nothing was installed."
echo "Signature and checksum checked."

mkdir "$work/release"
tar -xzf "$work/$archive" -C "$work/release" --no-same-owner
cmp -s "$work/release-signing.pub" "$work/release/deploy/release-signing.pub" \
  || fail "the archive ships another release key than this script. Nothing was installed."

if [ -x /opt/tidhold/bin/tidholdctl ] && [ -f /opt/tidhold/current-release ]; then
  echo "Tidhold $(cat /opt/tidhold/current-release) is installed: updating it."
  # The service file of the new release, so that its restrictions reach existing servers. The administrator's own lines
  # live in tidhold.service.d and are kept. A rollback keeps this file: older releases run under it too.
  install -m 644 "$work/release/deploy/systemd/tidhold.service" /etc/systemd/system/tidhold.service
  # The backup units. An update leaves them enabled or not, as the administrator chose (ADR 0050).
  install -m 644 "$work/release/deploy/systemd/tidhold-backup.service" "$work/release/deploy/systemd/tidhold-backup.timer" /etc/systemd/system/
  # The backup service runs as tidhold and reads its destination there. Older installations made the file root's alone.
  [ -f /etc/tidhold/tidholdctl.json ] && chgrp tidhold /etc/tidhold/tidholdctl.json
  command -v systemctl >/dev/null 2>&1 && systemctl daemon-reload
  # Installations made before releases were signed (0.1.0) have no key: give them the one this script trusts.
  if [ ! -f /etc/tidhold/release-signing.pub ]; then
    install -m 644 "$work/release-signing.pub" /etc/tidhold/release-signing.pub
  fi
  # The tidholdctl of the new release runs the update, so that a fix to tidholdctl helps the very update that brings it:
  # the one of 0.3.0 probed 127.0.0.1 even when the server listened on another address, and rolled every update back.
  # The archive is already checked. Its tidholdctl runs from a folder under /opt/tidhold, since /tmp may be noexec.
  # tidholdctl checks the signature again, with the key installed the first time.
  ctl=$(mktemp -d /opt/tidhold/.ctl-XXXXXX)
  cp -a "$work/release/ctl/." "$ctl/"
  settings=
  [ -f /etc/tidhold/tidholdctl.json ] && settings=/etc/tidhold/tidholdctl.json
  status=0
  Tidhold__Releases__InstallDirectory=/opt/tidhold TIDHOLDCTL_SETTINGS="${TIDHOLDCTL_SETTINGS:-$settings}" \
    "$ctl/tidholdctl" update "$work/$archive" || status=$?
  rm -rf "$ctl"
  [ "$status" -eq 0 ] || exit "$status"
else
  sh "$work/release/deploy/install.sh" "$work/$archive"
fi

# Restarts the server after a change of its drop-ins and waits until it answers again, so that the script ends on a
# working server. tidholdctl knows the address the server listens on.
restart_and_wait() {
  systemctl daemon-reload
  systemctl restart tidhold
  tries=0
  until /opt/tidhold/bin/tidholdctl status 2>/dev/null | grep -q "Server ready: yes"; do
    tries=$((tries + 1))
    [ "$tries" -lt 60 ] || fail "Tidhold does not answer after its restart: read its journal (journalctl -u tidhold)."
    sleep 1
  done
}

# Thumbnails are made in a bubblewrap sandbox when the server can create one (ADR 0018). Without it they are still made in
# a separate process. This comes after a successful installation, so a refused release changes nothing on the server.
# Servers installed before 0.8.0 lack this link, which the guides rely on.
ln -sf /opt/tidhold/bin/tidholdctl /usr/local/bin/tidholdctl

apt-get install -y -qq --no-install-recommends bubblewrap >/dev/null
install -m 755 "$work/release/deploy/thumbnails/tidhold-thumbnail" /usr/local/bin/tidhold-thumbnail
install -d -m 755 /etc/systemd/system/tidhold.service.d
# Tried as the service account, which is the one that runs the sandbox: root may create namespaces where it cannot.
sandbox_works() { runuser -u tidhold -- bwrap --ro-bind / / --unshare-all true 2>/dev/null; }
if sandbox_works; then
  printf '[Service]\nEnvironment=Tidhold__Thumbnails__SandboxCommand=/usr/local/bin/tidhold-thumbnail\n' \
    >/etc/systemd/system/tidhold.service.d/thumbnails.conf
else
  rm -f /etc/systemd/system/tidhold.service.d/thumbnails.conf
  echo "Note: bubblewrap cannot create a sandbox here, so thumbnails are made in a separate process without one. In an" >&2
  echo "unprivileged Proxmox container, turn on the option nesting=1, restart the container and run this script again." >&2
fi
restart_and_wait

# Office previews come after a successful installation, so a refused release changes nothing on the server.
if [ "$office" = ask ]; then
  office=no
  # /dev/tty exists even without a terminal (pct exec, ssh without -t): only opening it tells.
  if (: </dev/tty >/dev/tty) 2>/dev/null; then
    printf 'Preview Office documents (Word, Excel, PowerPoint)? It installs LibreOffice, about 400 MB. [y/N] ' >/dev/tty
    read -r answer </dev/tty || answer=
    case $answer in [yY]*) office=yes ;; esac
  fi
fi

if [ "$office" = yes ]; then
  echo "Installing LibreOffice..."
  apt-get install -y -qq --no-install-recommends libreoffice-writer libreoffice-calc libreoffice-impress >/dev/null
  install -m 755 "$work/release/deploy/libreoffice/tidhold-soffice" /usr/local/bin/tidhold-soffice
  # Tidhold refuses to start when this path names no file. The drop-in survives the updates of the service file.
  printf '[Service]\nEnvironment=Tidhold__Previews__LibreOfficePath=/usr/local/bin/tidhold-soffice\n' \
    >/etc/systemd/system/tidhold.service.d/office.conf
  if grep -q '"LibreOfficePath": *"[^"]' /etc/tidhold/tidhold.json; then
    echo "Note: the LibreOfficePath of /etc/tidhold/tidhold.json is replaced by /usr/local/bin/tidhold-soffice;" >&2
    echo "remove /etc/systemd/system/tidhold.service.d/office.conf to keep yours." >&2
  fi
  restart_and_wait
  if ! sandbox_works; then
    echo "Note: Office previews need the bubblewrap sandbox, which cannot be created here (see the note above);" >&2
    echo "until then they fail and the rest works." >&2
  fi
fi

address=$(sed -n 's/^ *"Urls": *"\([^"]*\)".*/\1/p' /etc/tidhold/tidhold.json | head -n 1)
echo
echo "Tidhold $version is running on ${address:-the address set by Urls in /etc/tidhold/tidhold.json}."
echo "Next: point Nginx Proxy Manager to that address (docs/operations/nginx-proxy-manager.md in the repository)."
# The code exists only until the first administrator is created, and only root and the service account can read it.
if [ -f /var/lib/tidhold/setup-code ]; then
  echo "Then open Tidhold and create the first administrator with this setup code: $(cat /var/lib/tidhold/setup-code)"
fi
