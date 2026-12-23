#!/usr/bin/env bash
# Starts the server as root and checks that root can reach it while another user cannot.
# Usage: check-ipc-access.sh <directory with the published server and cli>
set -euo pipefail

binaries=$1
permission_denied=3
SECUVARA_IPC_ENDPOINT=$(mktemp -d)/server.sock
SECUVARA_DATA_DIRECTORY=$(mktemp -d)
export SECUVARA_IPC_ENDPOINT SECUVARA_DATA_DIRECTORY

"$binaries/server/secuvara-server" &
server=$!
trap 'kill "$server"' EXIT

for _ in $(seq 40); do
  "$binaries/cli/secuvara" status 2>/dev/null && break
  sleep 0.25
done
"$binaries/cli/secuvara" status

exit_code=0
runuser -u nobody -- "$binaries/cli/secuvara" status || exit_code=$?

if [ "$exit_code" -ne "$permission_denied" ]; then
  echo "Expected exit code $permission_denied for another user, got $exit_code." >&2
  exit 1
fi

echo "Another user was refused."
