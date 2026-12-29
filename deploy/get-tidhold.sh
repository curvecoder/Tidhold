#!/bin/sh
# Installs Tidhold on a Debian or Ubuntu server, or updates it when it is already installed. Run it as root:
#   curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
#   sh get-tidhold.sh [--version <x.y.z>] [--with-office | --without-office]
#
# It downloads the release for this machine, checks its signature with the release key written below BEFORE running
# anything from it, installs the packages Tidhold needs, then runs the archive's install.sh (first installation) or
# tidholdctl update <archive> (later ones). Once Tidhold is installed, "tidholdctl update" runs the copy of this script
# that came with the installed release. Settings, as environment variables:
#   TIDHOLD_VERSION        release to install, "latest" by default
#   TIDHOLD_OFFICE         ask | yes | no: install LibreOffice and bubblewrap for Office previews, "ask" by default
#   TIDHOLD_REPOSITORY     GitHub repository of the releases, curvecoder/Tidhold by default
#   TIDHOLD_RELEASES_URL   where release files are downloaded from, the repository's GitHub releases by default
#   TIDHOLD_API_URL        GitHub API used to find the latest release, https://api.github.com by default
#   TIDHOLD_APT_WAIT       seconds to wait while another program uses apt, 300 by default
set -eu

# The account of the server reads what root installs, whatever the umask of this root.
umask 022

repository=${TIDHOLD_REPOSITORY:-curvecoder/Tidhold}
version=${TIDHOLD_VERSION:-latest}
office=${TIDHOLD_OFFICE:-ask}
use_release_script=no
releases_url=${TIDHOLD_RELEASES_URL:-https://github.com/$repository/releases/download}
api_url=${TIDHOLD_API_URL:-https://api.github.com}
apt_wait=${TIDHOLD_APT_WAIT:-300}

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
    # Given by tidholdctl update: go on with the script of the downloaded release, once it is checked (ADR 0064).
    --use-release-script) use_release_script=yes; shift ;;
    *) fail "unknown option $1. Usage: sh get-tidhold.sh [--version <x.y.z>] [--with-office | --without-office]" ;;
  esac
done

[ "$(id -u)" -eq 0 ] || fail "run this script as root."
command -v apt-get >/dev/null 2>&1 || fail "this script needs Debian or Ubuntu (apt-get was not found)."
# The paths below are those of /opt/tidhold: a script run for another installation would change the wrong one.
if [ "$use_release_script" = yes ]; then
  installed=$(cat /opt/tidhold/current-release 2>/dev/null || true)
  [ "$(readlink -f -- "$0")" = "$(readlink -f -- "/opt/tidhold/releases/$installed/deploy/get-tidhold.sh")" ] \
    || fail "this script does not belong to the release that runs in /opt/tidhold."
fi
case $office in ask | yes | no) ;; *) fail "TIDHOLD_OFFICE must be ask, yes or no, not '$office'." ;; esac

case $apt_wait in '' | *[!0-9]*) fail "TIDHOLD_APT_WAIT must be a number of seconds, not '$apt_wait'." ;; esac

case $(uname -m) in
  x86_64 | amd64) runtime=linux-x64 ;;
  aarch64 | arm64) runtime=linux-arm64 ;;
  *) fail "no release is built for the processor $(uname -m)." ;;
esac

first_installation=yes
[ ! -f /opt/tidhold/current-release ] || first_installation=no

# Another apt may be at work, such as the daily updates of the system. apt can wait for the lock of an installation, but not
# for the one of the package lists, so that wait is made here.
update_package_lists() {
  waited=0
  until problem=$(LC_ALL=C apt-get update -qq 2>&1); do
    case $problem in *"Could not get lock"*) ;; *) fail "the package lists could not be updated: $problem" ;; esac
    [ "$waited" -lt "$apt_wait" ] || fail "another program has used apt for $apt_wait seconds. Run this script again once it is done."
    [ "$waited" -gt 0 ] || echo "Another program uses apt. Waiting for it..."
    sleep 2
    waited=$((waited + 2))
  done
  [ -z "$problem" ] || echo "$problem" >&2
}

install_packages() {
  apt-get install -y -qq -o DPkg::Lock::Timeout="$apt_wait" --no-install-recommends "$@" >/dev/null
}

echo "Installing the packages Tidhold needs..."
export DEBIAN_FRONTEND=noninteractive
update_package_lists
# .NET reads TLS certificates and calls OpenSSL. openssl also checks the release signature below.
install_packages ca-certificates curl openssl tar coreutils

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

work=$(mktemp -d)
ctl=
trap 'rm -rf -- "$work" ${ctl:+"$ctl"}' EXIT
trap 'exit 130' INT TERM
# A lost SSH session too must leave no download behind.
trap 'exit 129' HUP

# Downloads the release, checks it and installs it. The deploy files used after it come from the checked archive.
install_release() {
# Asked before anything is downloaded or changed: an older "latest" would put its own service files in place before its
# tidholdctl refused it. A tidholdctl older than this question answers 2, and refuses the archive itself.
if [ -x /opt/tidhold/bin/tidholdctl ] && [ -f /opt/tidhold/current-release ]; then
  answer=0
  refusal=$(/opt/tidhold/bin/tidholdctl can-update-to "$version" 2>&1) || answer=$?
  [ "$answer" -ne 1 ] || fail "$refusal"
fi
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

# The script of the new release knows what that release needs, and a fix to it helps the very update that brings it. It
# comes from the checked archive, and reads the files already downloaded. It is not given the option, so it goes on itself.
script=$work/release/deploy/get-tidhold.sh
if [ "$use_release_script" = yes ] && [ -f "$script" ] && ! cmp -s "$0" "$script"; then
  # It extracts the archive itself: two extractions at once would fill a small /tmp, often kept in memory.
  mv "$script" "$work/get-tidhold.sh"
  script=$work/get-tidhold.sh
  rm -rf "$work/release"
  echo "Going on with the script of Tidhold $version."
  mkdir -p "$work/download/v$version"
  mv "$work/$archive" "$work/SHA256SUMS.txt" "$work/SHA256SUMS.txt.sig" "$work/download/v$version/"
  status=0
  TIDHOLD_VERSION=$version TIDHOLD_OFFICE=$office TIDHOLD_RELEASES_URL="file://$work/download" sh "$script" || status=$?
  exit "$status"
fi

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
deploy=$work/release/deploy
}

# The release in place is not downloaded again, even when the server is stopped: the steps after the installation still
# run, from its files, and start the server again: running the script again repairs the sandbox and the Office previews, for example after
# nesting was turned on in the container.
if [ -f /opt/tidhold/current-release ] && [ "$(cat /opt/tidhold/current-release)" = "$version" ] \
  && [ -d "/opt/tidhold/releases/$version/deploy" ]; then
  echo "Tidhold $version is already installed: checking its sandbox and its Office previews."
  deploy=/opt/tidhold/releases/$version/deploy
  # The administrator runs the script again to repair the server, so it is started again even when nothing changes.
  must_restart=yes
else
  install_release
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
# The script that starts the server, so that what it refuses reaches existing servers too (ADR 0050). A rollback keeps it.
install -m 755 "$deploy/bin/tidhold-start" /opt/tidhold/bin/tidhold-start
# Servers installed before 0.8.0 lack this link, which the guides rely on.
ln -sf /opt/tidhold/bin/tidholdctl /usr/local/bin/tidholdctl

install_packages bubblewrap
install -m 755 "$deploy/thumbnails/tidhold-thumbnail" /usr/local/bin/tidhold-thumbnail
dropins=/etc/systemd/system/tidhold.service.d
install -d -m 755 "$dropins"
dropins_before=$(cksum "$dropins"/*.conf 2>/dev/null || true)

# The restrictions of tidhold.service and of its drop-ins, sandbox.conf aside, one per line, as systemd-run takes them.
service_restrictions() {
  for file in /etc/systemd/system/tidhold.service "$dropins"/*.conf; do
    [ -f "$file" ] && [ "$file" != "$dropins/sandbox.conf" ] || continue
    grep -E '^(User|Group|Protect|Private|Restrict|NoNewPrivileges|LockPersonality|CapabilityBoundingSet|AmbientCapabilities|SystemCall|RemoveIPC|UMask)[A-Za-z]*=' "$file" || true
  done
}

# Builds a sandbox the way the wrappers do, under the restrictions of the service plus the lines given, which relax
# some of them. A sandbox can start for tidhold in a shell and still fail inside the service: in an unprivileged
# Proxmox container, PrivateDevices and RestrictSUIDSGID stop bubblewrap from mounting /proc and /usr.
sandbox_works_in_service() {
  restrictions=$(service_restrictions; printf '%s\n' "$1")
  set --
  while IFS= read -r line; do
    [ -z "$line" ] || set -- "$@" -p "$line"
  done <<RESTRICTIONS
$restrictions
RESTRICTIONS
  # Without the terminal: systemd fails before bubblewrap starts when the service account cannot open it.
  sandbox_error=$(systemd-run --quiet --wait --pipe --collect "$@" -- \
    /usr/bin/bwrap --unshare-all --die-with-parent --new-session --ro-bind /usr /usr \
    --symlink usr/bin /bin --symlink usr/lib /lib --symlink usr/lib64 /lib64 --proc /proc --dev /dev --tmpfs /tmp \
    /usr/bin/true </dev/null 2>&1) || { sandbox_error="code $? $sandbox_error"; return 1; }
}

# Writes sandbox.conf with the fewest relaxed restrictions that let the sandbox start inside the service, and removes it
# when none is needed. Returns 1 when no sandbox can start at all.
configure_sandbox() {
  # Tried first as the service account in a shell: when even that fails, nesting is off and no drop-in can help.
  if ! runuser -u tidhold -- bwrap --ro-bind / / --unshare-all true 2>/dev/null; then
    rm -f "$dropins/sandbox.conf"
    echo "Note: bubblewrap cannot create a sandbox here, so thumbnails are made in a separate process without one. In an" >&2
    echo "unprivileged Proxmox container, turn on the option nesting=1, restart the container and run this script again." >&2
    return 1
  fi

  # Without systemd (a test container), nothing tighter than the shell can be tried.
  if [ ! -d /run/systemd/system ] || sandbox_works_in_service ""; then
    rm -f "$dropins/sandbox.conf"
    return 0
  fi

  for relaxed in "PrivateDevices=false" "RestrictSUIDSGID=false" "PrivateDevices=false
RestrictSUIDSGID=false"; do
    if sandbox_works_in_service "$relaxed"; then
      {
        echo "# Written by get-tidhold.sh, which runs this test again at each run (ADR 0051): the sandbox of thumbnails and"
        echo "# Office previews does not start in this container under every restriction of tidhold.service."
        echo "[Service]"
        printf '%s\n' "$relaxed"
      } >"$dropins/sandbox.conf"
      echo "Note: the sandbox starts here only with $(printf '%s' "$relaxed" | tr '\n' ' ') set. This is written in $dropins/sandbox.conf." >&2
      return 0
    fi
  done

  rm -f "$dropins/sandbox.conf"
  echo "Note: bubblewrap starts in a shell but not inside the service, even with PrivateDevices and RestrictSUIDSGID" >&2
  echo "relaxed. Thumbnails are made without a sandbox and Office previews fail. Read docs/operations/hardening.md." >&2
  echo "The last try answered: $sandbox_error" >&2
  return 1
}

sandbox=no
if configure_sandbox; then
  sandbox=yes
  printf '[Service]\nEnvironment=Tidhold__Thumbnails__SandboxCommand=/usr/local/bin/tidhold-thumbnail\n' \
    >"$dropins/thumbnails.conf"
else
  rm -f "$dropins/thumbnails.conf"
fi

# Called once, when all is in place: on a small server, each start takes many seconds. tidholdctl already started the new
# release and waited for it, so an update that changes no drop-in needs no other start.
apply_dropins() {
  if [ "${must_restart:-no}" = yes ] || [ "$dropins_before" != "$(cksum "$dropins"/*.conf 2>/dev/null || true)" ]; then
    restart_and_wait
  fi
}

# Office previews come after a successful installation, so a refused release changes nothing on the server.
# A run again keeps the Office previews set up by an earlier run, without asking.
if [ "$office" = ask ] && [ -f "$dropins/office.conf" ]; then
  office=yes
fi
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
  if ! install_packages libreoffice-writer libreoffice-calc libreoffice-impress; then
    apply_dropins
    fail "LibreOffice could not be installed. Tidhold runs, without Office previews. Run this script again to add them."
  fi
  install -m 755 "$deploy/libreoffice/tidhold-soffice" /usr/local/bin/tidhold-soffice
  # Tidhold refuses to start when this path names no file. The drop-in survives the updates of the service file.
  printf '[Service]\nEnvironment=Tidhold__Previews__LibreOfficePath=/usr/local/bin/tidhold-soffice\n' \
    >"$dropins/office.conf"
  if grep -q '"LibreOfficePath": *"[^"]' /etc/tidhold/tidhold.json; then
    echo "Note: the LibreOfficePath of /etc/tidhold/tidhold.json is replaced by /usr/local/bin/tidhold-soffice. Remove" >&2
    echo "$dropins/office.conf to keep yours." >&2
  fi
  if [ "$sandbox" = no ]; then
    echo "Note: Office previews need the bubblewrap sandbox, which cannot start here (see the note above). Until then" >&2
    echo "they fail and the rest works." >&2
  fi
fi

apply_dropins

address=$(sed -n 's/^ *"Urls": *"\([^"]*\)".*/\1/p' /etc/tidhold/tidhold.json | head -n 1)
echo
echo "Tidhold $version is running on ${address:-the address set by Urls in /etc/tidhold/tidhold.json}."
if [ "$first_installation" = yes ]; then
  echo "Next: point Nginx Proxy Manager to that address (docs/operations/nginx-proxy-manager.md in the repository)."
else
  echo "Later updates: tidholdctl update."
fi
# The code exists only until the first administrator is created, and only root and the service account can read it.
# It is read as the service account, which owns the folder: read as root, a link put in its place would print a file only
# root may read. Only the letters, digits and dashes of a code are kept, so that the file cannot send terminal controls.
setup_code=$(runuser -u tidhold -- cat /var/lib/tidhold/setup-code 2>/dev/null | head -c 64 | tr -cd 'A-Z2-7-')
if [ -n "$setup_code" ]; then
  echo "Then open Tidhold and create the first administrator with this setup code: $setup_code"
fi
