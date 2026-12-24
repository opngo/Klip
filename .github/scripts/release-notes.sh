#!/usr/bin/env bash
# release-notes.sh <version> <owner/repo>
# Prints the description of a release: its section in CHANGELOG.md, the commits since the last release, the downloads.
set -euo pipefail
version=$1 repo=$2
last=$(git tag --list 'v[0-9]*.[0-9]*.[0-9]*' --sort=-v:refname | head -n 1)
url="https://github.com/$repo"

section=$(awk -v v="$version" '/^## /{on = ($2 == v); next} on' CHANGELOG.md | sed -e '/./,$!d')
if [ -n "$section" ]; then printf '%s\n\n' "$section"; fi

commits=$(git log --no-merges --reverse --format='- %s ([%h]('"$url"'/commit/%H))' ${last:+"$last"..HEAD})
if [ -n "$commits" ]; then
  # "Fix ..." and "fix: ..." are fixes. Everything else is a change.
  fixes=$(grep -iE '^- fix' <<< "$commits" || true)
  others=$(grep -ivE '^- fix' <<< "$commits" || true)
  if [ -n "$others" ]; then printf '### Changes\n\n%s\n\n' "$others"; fi
  if [ -n "$fixes" ]; then printf '### Fixes\n\n%s\n\n' "$fixes"; fi
fi

get="$url/releases/download/v$version"
cat <<EOF
### Downloads

| Windows | Installer | Portable |
| --- | --- | --- |
| 64-bit (x64), most PCs | [Klip$version-setup-x64.exe]($get/Klip$version-setup-x64.exe) | [Klip$version-portable-x64.zip]($get/Klip$version-portable-x64.zip) |
| ARM64, such as Snapdragon | [Klip$version-setup-arm64.exe]($get/Klip$version-setup-arm64.exe) | [Klip$version-portable-arm64.zip]($get/Klip$version-portable-arm64.zip) |
| 32-bit (x86) | [Klip$version-setup-x86.exe]($get/Klip$version-setup-x86.exe) | [Klip$version-portable-x86.zip]($get/Klip$version-portable-x86.zip) |

Klip is not code-signed, so Windows may warn. Choose "More info", then "Run anyway".
EOF
if [ -n "$last" ]; then printf '\n[All changes since %s](%s/compare/%s...v%s)\n' "$last" "$url" "$last" "$version"; fi
