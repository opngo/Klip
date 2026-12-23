#!/usr/bin/env bash
# Prints the version of the next release.
# VERSION wins when it is newer than the last release (after "build.ps1 -Bump"). Otherwise: last release + 0.0.1.
set -euo pipefail
file=$(tr -d '[:space:]' < VERSION)
last=$(git tag --list 'v[0-9]*.[0-9]*.[0-9]*' | sed 's/^v//' | sort -V | tail -n 1)
if [ -z "$last" ] || { [ "$file" != "$last" ] && [ "$(printf '%s\n%s\n' "$file" "$last" | sort -V | tail -n 1)" = "$file" ]; }; then
  echo "$file"
else
  echo "${last%.*}.$((${last##*.} + 1))"
fi
