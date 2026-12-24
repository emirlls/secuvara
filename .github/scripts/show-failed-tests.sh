#!/usr/bin/env bash
# Turns the failed tests in the output of "dotnet test" into annotations, which can be read without the log.
# Usage: show-failed-tests.sh <file with the output>
set -euo pipefail

awk '
  function finish() { if (name != "") print "::error title=" name "::" text; name = "" }
  { gsub(/\r/, ""); gsub(/%/, "%25") }
  /^failed / { finish(); name = $2; gsub(/[:,]/, " ", name); text = $0; next }
  /^[^ ]/ { finish() }
  name != "" { text = text "%0A" $0 }
  END { finish() }' "$1"
