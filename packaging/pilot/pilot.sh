#!/usr/bin/env bash
# Records how an installed Secuvara is doing, for a trial of some weeks. Needs root. Changes nothing.
# Usage: pilot.sh record    adds one line to the file, meant to be run every hour
#        pilot.sh summary   says what the lines and the incidents of the last 7 days show
# The file has no addresses, names or log lines. PILOT_FILE changes where it is.
set -euo pipefail

file=${PILOT_FILE:-/var/log/secuvara-pilot.csv}
export LC_ALL=C.UTF-8

record() {
  # Before Secuvara is installed, there is nothing to say.
  command -v secuvara > /dev/null || exit 0

  # Says what is wrong, or nothing. The names of logs come before their states.
  local problems usage
  problems=$({ secuvara status --json 2> /dev/null || true; } | awk -F'"' '
    $2 == "server" || $2 == "sensor" { part = $2 }
    $2 == "name" { part = $4 }
    $2 == "state" { seen = 1 }
    $2 == "state" && $4 !~ /^(running|connected|working|notConfigured|turnedOff)$/ { list = list " " part "=" $4 }
    END { print seen ? substr(list, 2) : "noAnswer" }')
  usage=$({ ps -C secuvara-server,secuvara-sensor -o rss=,cputimes= || true; } |
    awk '{ memory += $1; cpu += $2 } END { printf "%.0f,%d", memory / 1024, cpu }')

  [ -e "$file" ] || echo "time,memoryMb,cpuSeconds,problems" > "$file"
  echo "$(date +%s),$usage,$problems" >> "$file"
}

summary() {
  [ -e "$file" ] || { echo "There is no $file yet." >&2; exit 1; }

  awk -F, -v cores="$(nproc)" '
    NR == 1 { next }
    { lines++ }
    # A service that does not run says nothing about its memory.
    $2 > 0 { running++; sum += $2; if ($2 > most) most = $2 }
    # Counting starts again when a service restarts.
    lines > 1 { cpu += $3 >= last ? $3 - last : $3; elapsed += $1 - before }
    lines > 1 && $1 - before > 5400 { gaps++ }
    $4 != "" { bad++; text = text "\n  " strftime_or_number($1) "  " $4 }
    { last = $3; before = $1 }
    function strftime_or_number(time,  command, result) {
      command = "date -d @" time " \"+%Y-%m-%d %H:%M\""; command | getline result; close(command); return result
    }
    END {
      if (!lines) { print "Nothing was recorded yet."; exit }
      printf "Recorded            %d times in %.1f days, %d gaps\n", lines, elapsed / 86400, gaps
      if (running) printf "Memory              %.0f MB on average, %d MB at most (goal: below 300 idle)\n", sum / running, most
      if (elapsed) printf "Processor           %.2f%% of %d cores on average (goal: below 2%% of four, idle)\n", 100 * cpu / elapsed / cores, cores
      printf "Not everything well %d times%s\n", bad, text
    }' "$file"

  echo
  echo "Incidents of the last 7 days, by status (goal: at most 5 false alarms):"
  local incidents
  incidents=$(secuvara report generate --period 7d --lang en --format csv |
    awk -F, '/^[0-9]+,/ { gsub(/"[^"]*"/, ""); print $4 }' | sort | uniq -c)
  echo "${incidents:-      0 incidents}"
}

case ${1:-} in
  record) record ;;
  summary) summary ;;
  *) sed -n '2,5s/^# //p' "$0" >&2; exit 2 ;;
esac
