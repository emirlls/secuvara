#!/usr/bin/env bash
# Turns the failed tests in the output of a step into annotations, which can be read without the log.
# Without a failed test, shows the end of the output.
# Usage: show-failure.sh <file with the output>
set -euo pipefail

max_length=3800 # GitHub cuts off longer ones at the end, which is the interesting part.

[ -e "$1" ] || exit 0
output=$(sed -e 's/\x1b\[[0-9;]*[A-Za-z]//g' -e 's/\r//g' -e 's/%/%25/g' "$1")

failed=$(awk '
  function finish() { if (name != "") print "::error title=" name "::" text; name = "" }
  /^failed / { finish(); name = $2; gsub(/[:,]/, " ", name); text = $0; next }
  /^[^ ]/ { finish() }
  name != "" { text = text "%0A" $0 }
  END { finish() }' <<< "$output")

if [ -n "$failed" ]; then
  echo "$failed"
else
  echo "::error title=End of the output::$(tail -n 80 <<< "$output" | tail -c "$max_length" | awk '{ printf "%s%%0A", $0 }')"
fi
