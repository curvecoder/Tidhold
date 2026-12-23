#!/bin/sh
# Runs inside a throwaway Debian container: installs Tidhold with get-tidhold.sh from the signed release files under
# /releases, then checks what an administrator would check. Started by scripts/Test-Install.ps1.
set -eu
version=$1
install -m 755 /test/systemctl /usr/bin/systemctl
export TIDHOLD_RELEASES_URL=file:///releases TIDHOLD_API_URL=file:///api TIDHOLD_OFFICE=no

echo "== the archive ships the licence"
tar -tzf /releases/v"$version"/tidhold-"$version"-linux-x64.tar.gz | grep -qx LICENSE

echo "== an altered archive is refused before anything is installed"
mkdir -p /tampered/v"$version"
cp /releases/v"$version"/* /tampered/v"$version"/
printf 'x' >>/tampered/v"$version"/tidhold-"$version"-linux-x64.tar.gz
if TIDHOLD_RELEASES_URL=file:///tampered sh /test/get-tidhold.sh --version "$version" >/tmp/tampered.log 2>&1; then
  echo "FAIL: the altered archive was installed"; exit 1
fi
grep -q "does not match its checksum" /tmp/tampered.log
[ ! -e /opt/tidhold ] || { echo "FAIL: /opt/tidhold exists after a refused download"; exit 1; }

echo "== checksums that the release key did not sign are refused"
rm -rf /tampered && mkdir -p /tampered/v"$version"
cp /releases/v"$version"/* /tampered/v"$version"/
# Changes the first digit, to 1 when it is already 0, so the file always differs from the signed one.
sed -i '1{s/^0/1/;t;s/^./0/}' /tampered/v"$version"/SHA256SUMS.txt
if TIDHOLD_RELEASES_URL=file:///tampered sh /test/get-tidhold.sh --version "$version" >/tmp/forged.log 2>&1; then
  echo "FAIL: unsigned checksums were accepted"; exit 1
fi
grep -q "is not signed by the Tidhold release key" /tmp/forged.log
[ ! -e /opt/tidhold ] || { echo "FAIL: /opt/tidhold exists after a refused download"; exit 1; }

echo "== the latest release installs and starts"
# dash has no pipefail: keep the exit status of the script, then show its output.
if ! sh /test/get-tidhold.sh >/tmp/install.log 2>&1; then
  cat /tmp/install.log
  echo "--- server output"; cat /var/lib/tidhold/.test-server.log 2>/dev/null | tail -40
  echo "FAIL: installation"; exit 1
fi
cat /tmp/install.log
[ "$(cat /opt/tidhold/current-release)" = "$version" ]
curl -fsS http://127.0.0.1:5000/health/ready
echo
grep -q "setup code" /tmp/install.log
stat -c '%a %U' /var/lib/tidhold/keys

echo "== running it again downloads nothing and checks the sandbox again"
sh /test/get-tidhold.sh --version "$version" | grep -q "already installed"

echo "== tidholdctl status, by its bare name as the guides write it"
tidholdctl status
echo "INSTALL TEST PASSED"
