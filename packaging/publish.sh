#!/usr/bin/env bash
# Puts all programs into one directory, where they share the .NET runtime.
# Usage: publish.sh <linux-x64|win-x64> <version> <output directory>
set -euo pipefail

runtime=$1
version=$2
output=$3
root=$(cd "$(dirname "$0")/.." && pwd)

case $runtime in
  linux-*) sensor=Secuvara.Sensor.Linux ;;
  win-*) sensor=Secuvara.Sensor.Windows ;;
  *) echo "Unknown runtime: $runtime" >&2; exit 2 ;;
esac

# The server comes last. It brings the larger runtime, whose files must win.
for project in "$sensor" Secuvara.Cli Secuvara.Server; do
  dotnet publish "$root/src/$project" --configuration Release --runtime "$runtime" --self-contained \
    --output "$output" --nologo --verbosity quiet \
    -p:Version="$version" -p:DebugType=embedded
done
