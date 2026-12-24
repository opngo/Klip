#!/usr/bin/env bash
# Prints the version of the next release, or nothing when there is nothing to release.
# The newest version in CHANGELOG.md wins when it is newer than the last release.
# Otherwise: last release + 0.0.1, if the app has changed since then or the workflow was started by hand.
set -euo pipefail
newest=$(sed -nE '/^## [0-9]+\.[0-9]+\.[0-9]+/{s/^## ([0-9.]+).*/\1/p;q}' CHANGELOG.md)
last=$(git tag --list 'v[0-9]*.[0-9]*.[0-9]*' | sed 's/^v//' | sort -V | tail -n 1)
if [ -z "$newest" ] && [ -z "$last" ]; then echo 'CHANGELOG.md needs a section like "## 1.0.0".' >&2; exit 1; fi
if [ "$newest" != "$last" ] && [ "$(printf '%s\n%s\n' "$newest" "$last" | sort -V | tail -n 1)" = "$newest" ]; then
  echo "$newest"
elif [ "${GITHUB_EVENT_NAME:-}" = workflow_dispatch ] || ! git diff --quiet "v$last" HEAD -- . ':!site' ':!*.md' ':!.github'; then
  echo "${last%.*}.$((${last##*.} + 1))"
fi
