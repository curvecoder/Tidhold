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
rm -f /tmp/systemctl.log
sh /test/get-tidhold.sh --version "$version" >/tmp/again.log 2>&1
grep -q "already installed" /tmp/again.log
grep -q '^restart$' /tmp/systemctl.log || { echo "FAIL: running the script again does not start the server again"; exit 1; }

echo "== tidholdctl update alone finds the release and checks the sandbox again"
rm /usr/local/bin/tidhold-thumbnail
tidholdctl update >/tmp/again.log 2>&1
grep -q "already installed" /tmp/again.log
grep -q "is running on" /tmp/again.log
[ -x /usr/local/bin/tidhold-thumbnail ]

echo "== a latest release older than the running one changes nothing"
mv /opt/tidhold/releases/"$version" /opt/tidhold/releases/99.0.0
echo 99.0.0 >/opt/tidhold/current-release
echo '# kept' >>/etc/systemd/system/tidhold.service
if tidholdctl update >/tmp/older.log 2>&1; then echo "FAIL: an older release was accepted"; exit 1; fi
grep -q "older than the running release 99.0.0" /tmp/older.log
grep -q '^# kept$' /etc/systemd/system/tidhold.service
if grep -q "Downloading" /tmp/older.log; then echo "FAIL: it was downloaded"; exit 1; fi
mv /opt/tidhold/releases/99.0.0 /opt/tidhold/releases/"$version"
echo "$version" >/opt/tidhold/current-release

echo "== tidholdctl update moves to the latest release, with the script of that release"
# The installed release is made to look older, and its script different from the one of the latest release.
mv /opt/tidhold/releases/"$version" /opt/tidhold/releases/0.0.1
echo 0.0.1 >/opt/tidhold/current-release
echo '# older' >>/opt/tidhold/releases/0.0.1/deploy/get-tidhold.sh
rm -f /tmp/systemctl.log
echo '# older' >>/opt/tidhold/bin/tidhold-start
if ! tidholdctl update >/tmp/update.log 2>&1; then cat /tmp/update.log; echo "FAIL: update"; exit 1; fi
if grep -q '^# older$' /opt/tidhold/bin/tidhold-start; then echo "FAIL: the update kept the start script of the older release"; exit 1; fi
cat /tmp/update.log
[ "$(cat /opt/tidhold/current-release)" = "$version" ]
[ "$(cat /opt/tidhold/previous-release)" = 0.0.1 ]
grep -q "Going on with the script of Tidhold $version" /tmp/update.log
# The release changes no drop-in here: only the start by tidholdctl is needed.
[ "$(grep -c '^restart$' /tmp/systemctl.log)" = 1 ] || { cat /tmp/systemctl.log; echo "FAIL: the update restarts the server more than once"; exit 1; }
if grep -q "Next: point" /tmp/update.log; then echo "FAIL: an update repeats the steps of a first installation"; exit 1; fi

echo "== tidholdctl update refuses a forged latest release, whatever its script says"
echo 0.0.1 >/opt/tidhold/current-release
rm /opt/tidhold/previous-release
# Its script would leave a mark if it ran.
mkdir /tmp/forged && tar -xzf /releases/v"$version"/tidhold-"$version"-linux-x64.tar.gz -C /tmp/forged
printf '#!/bin/sh\ntouch /tmp/forged-script-ran\n' >/tmp/forged/deploy/get-tidhold.sh
tar -czf /tampered/v"$version"/tidhold-"$version"-linux-x64.tar.gz -C /tmp/forged . && rm -r /tmp/forged
if TIDHOLD_RELEASES_URL=file:///tampered tidholdctl update >/tmp/forged-update.log 2>&1; then echo "FAIL: a forged release was installed"; exit 1; fi
grep -q "is not signed by the Tidhold release key" /tmp/forged-update.log
[ ! -e /tmp/forged-script-ran ] || { echo "FAIL: the script of a forged release ran as root"; exit 1; }
[ "$(cat /opt/tidhold/current-release)" = 0.0.1 ]
echo "$version" >/opt/tidhold/current-release

echo "== tidholdctl status, by its bare name as the guides write it"
tidholdctl status
echo "INSTALL TEST PASSED"
