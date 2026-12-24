#!/usr/bin/env bash
# website-links.sh <tag> < file names, one per line
# Puts the version and the files of a release into site/index.html.
set -euo pipefail
tag=$1 page=site/index.html
sed -i -E "s/(id=\"version\">)[^<]*/\1${tag#v}/" "$page"
while read -r name; do
  end=$(grep -oiE '(setup|portable).*' <<< "$name" | grep -oE '(x64|x86|arm64)\.(exe|zip)$' || true)
  if [ -n "$end" ]; then sed -i -E "s|/releases/download/[^\"]*-$end\"|/releases/download/$tag/$name\"|" "$page"; fi
done
