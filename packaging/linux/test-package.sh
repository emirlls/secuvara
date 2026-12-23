#!/usr/bin/env bash
# Installs, upgrades, restores and removes the package on this machine, and checks what is left.
# Needs root, systemd and a machine without Secuvara. Never run this on a server you use.
# Usage: test-package.sh <package> <newer package>
# "grep -q" would stop reading early and make the program before it fail.
set -euo pipefail

first=$(realpath "$1")
newer=$(realpath "$2")
first_version=$(dpkg-deb --field "$first" Version)
newer_version=$(dpkg-deb --field "$newer" Version)
data=/var/lib/secuvara
backup=$(mktemp -d)/backup.db
export DEBIAN_FRONTEND=noninteractive LC_ALL=C.UTF-8

step() { echo "== $1 (after ${SECONDS}s)"; }
fail() { echo "FAILED: $1" >&2; journalctl --no-pager -n 40 -u secuvara-server -u secuvara-sensor >&2; exit 1; }
expect() { [ "$2" = "$3" ] || fail "$1: expected '$3', got '$2'"; }
setting() { secuvara config get retention.incidents; }

wait_for() {
  for _ in $(seq 120); do
    secuvara status 2>/dev/null | grep -F "$1" > /dev/null && return
    sleep 0.5
  done
  secuvara status || true
  fail "the status never said '$1'"
}

if [ -e "$data" ] || command -v secuvara > /dev/null; then
  echo "Secuvara is already on this machine." >&2
  exit 1
fi

step "Install"
apt-get install --yes --quiet "$first"
wait_for "Connected (v$first_version)"
expect "server account" "$(ps -o user= -C secuvara-server)" secuvara
expect "data directory" "$(stat -c '%U %a' "$data")" "secuvara 700"
[ -n "$(secuvara user setup-code)" ] || fail "no setup code"
exit_code=0; runuser -u nobody -- secuvara status 2>/dev/null || exit_code=$?
expect "status for another user" "$exit_code" 3
curl --fail --silent http://127.0.0.1:8470/ | grep -i '<!doctype html>' > /dev/null || fail "the panel does not answer"
if ss --no-header --listening --tcp --udp --processes | grep secuvara | grep -v 127.0.0.1:8470; then
  fail "an unexpected port is open"
fi
wait_for "journal/sshd: Working"

step "Back up and restore"
secuvara config set retention.incidents 90
secuvara config set smtp.host mail.example.com
echo secret | secuvara smtp set-password
secuvara backup create "$backup"
expect "backup file" "$(stat -c %a "$backup")" 600
secuvara config set retention.incidents 30
secuvara backup restore "$backup" --yes
expect "restored setting" "$(setting)" 90
echo broken > "$backup.broken"
exit_code=0; secuvara backup restore "$backup.broken" --yes || exit_code=$?
expect "broken backup" "$exit_code" 5
expect "setting after a broken backup" "$(setting)" 90

step "Upgrade"
echo '{ "panel": { "port": 8471 } }' > /etc/secuvara/secuvara.json
apt-get install --yes --quiet "$newer"
wait_for "Connected (v$newer_version)"
expect "setting after the upgrade" "$(setting)" 90
secuvara smtp status --json | grep '"hasPassword": true' > /dev/null || fail "the mail password was lost"
curl --fail --silent --output /dev/null http://127.0.0.1:8471/ || fail "the configuration was lost"

step "Remove"
dpkg --remove secuvara
[ -e "$data/secuvara.db" ] || fail "removing deleted the data"
[ -e /etc/secuvara/secuvara.json ] || fail "removing deleted the configuration"
if pgrep -f /usr/lib/secuvara; then fail "a program is still running"; fi

step "Install again"
apt-get install --yes --quiet "$newer"
wait_for "Connected (v$newer_version)"
expect "setting after installing again" "$(setting)" 90

step "Purge without an answer"
dpkg --purge secuvara
[ -e "$data/secuvara.db" ] || fail "purging deleted the data without asking"

step "Purge with a yes"
apt-get install --yes --quiet "$newer"
echo "secuvara secuvara/delete-data boolean true" | debconf-set-selections
dpkg --purge secuvara
[ ! -e "$data" ] || fail "the data is still there"
[ -e /etc/secuvara/secuvara.json ] || fail "purging deleted a file that somebody else wrote"
rm -r /etc/secuvara "$(dirname "$backup")"

echo "Everything passed."
