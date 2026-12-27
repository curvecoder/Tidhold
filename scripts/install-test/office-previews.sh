#!/bin/sh
# Checks the Office previews of an installed Tidhold with a real LibreOffice, through the service and all its restrictions.
# The automatic tests use a stand-in for LibreOffice, which cannot show that the sandbox refuses to start in a container.
#
# For a throwaway machine only, best a Proxmox LXC container like the ones Tidhold is used in. Run it there as root, after:
#   sh get-tidhold.sh --with-office
#   sh office-previews.sh
# It creates the first account, "camille", trusts 127.0.0.1 as a proxy to sign in without HTTPS, and leaves its files.
# Settings, as environment variables:
#   TIDHOLD_TEST_URL       address of the server, http://localhost:5000 by default
#   TIDHOLD_TEST_FOLDER    where the documents are made, /root/office-previews by default
set -eu

url=${TIDHOLD_TEST_URL:-http://localhost:5000}
folder=${TIDHOLD_TEST_FOLDER:-/root/office-previews}
settings=/etc/tidhold/tidhold.json
token=

if grep -q '"KnownProxies": \[\]' "$settings"; then
  sed -i 's/"KnownProxies": \[\]/"KnownProxies": ["127.0.0.1"]/' "$settings"
  systemctl restart tidhold
fi
curl -fs --retry 40 --retry-delay 1 --retry-all-errors "$url/health/ready" >/dev/null

mkdir -p "$folder"
cd "$folder"
api() {
  method=$1
  path=$2
  shift 2
  curl -s -b cookies -c cookies -X "$method" -H 'X-Forwarded-Proto: https' -H 'X-Forwarded-For: 10.80.0.1' \
    -H "X-XSRF-TOKEN: $token" "$@" "$url$path"
}
read_state() {
  token=$(api GET /api/auth/state | sed -n 's/.*"antiforgeryToken" *: *"\([^"]*\)".*/\1/p')
}

[ -f password ] || (umask 077; head -c 24 /dev/urandom | base64 | tr -d '/+=\n' >password)
password=$(cat password)
read_state
if [ -f /var/lib/tidhold/setup-code ]; then
  api POST /api/setup -H 'Content-Type: application/json' -o /dev/null \
    -d "{\"setupCode\":\"$(cat /var/lib/tidhold/setup-code)\",\"userName\":\"camille\",\"displayName\":\"Camille\",\"password\":\"$password\"}"
  read_state
fi
api POST /api/auth/sign-in -H 'Content-Type: application/json' -o /dev/null \
  -d "{\"userName\":\"camille\",\"password\":\"$password\",\"rememberMe\":false}"
read_state
api GET /api/auth/state | grep -q '"userName" *: *"camille"' || { echo "The account camille could not sign in." >&2; exit 1; }

if [ ! -f huge.docx ]; then
  printf 'Hello from Tidhold\n\nA real document.\n' >text.txt
  printf 'Month,Total\nJanuary,12\nMarch,30\n' >table.csv
  export HOME="$folder"
  soffice --headless --convert-to 'docx:MS Word 2007 XML' text.txt >/dev/null 2>&1
  soffice --headless --convert-to odt text.txt >/dev/null 2>&1
  soffice --headless --convert-to xlsx table.csv >/dev/null 2>&1
  { head -c 3000 text.docx; head -c 20000 /dev/urandom; } >broken.docx
  truncate -s 200M huge.docx
fi

failures=0
check() {
  name=$1
  expected=$2
  api PUT "/api/files/content?path=$name&overwrite=true" --data-binary "@$name" -H 'Content-Type: application/octet-stream' -o /dev/null
  answer=$(api GET "/api/files/preview?path=$name" -o answer.bin -w '%{http_code} %{time_total}')
  found=${answer% *}
  [ "$found" != 200 ] || [ "$(head -c 5 answer.bin)" = '%PDF-' ] || found="200 without a PDF"
  if [ "$found" = "$expected" ]; then
    echo "ok      $name: $found in ${answer#* } s"
  else
    echo "FAILED  $name: $found instead of $expected"
    failures=$((failures + 1))
  fi
}
check text.docx 200
check text.odt 200
check table.xlsx 200
check broken.docx 422
check huge.docx 415

if [ "$failures" -gt 0 ]; then
  echo "$failures checks failed. Last lines of the journal:" >&2
  journalctl -u tidhold --since -5min --no-pager | tail -n 20 >&2
  exit 1
fi
echo "Office previews work here."
