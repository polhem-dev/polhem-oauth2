#!/usr/bin/env bash
# Checks out the releases whose documents the site shows, each into website/generated/releases/<version>/, for
# `sync-docs.mjs --releases`. `npm run build:releases` runs both.
#
# The site keeps one release of each major version, the latest: v1.7.1 while it is the last 1.x, and v1.9.0 next to
# v2.3.0 later. A prerelease tag (v2.0.0-rc.1) is not shown. The tags and the history must be there, so a workflow
# checks out the repository with `fetch-depth: 0`.
set -euo pipefail

website_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
repo_dir="$(cd "$website_dir/.." && pwd)"
releases_dir="$website_dir/generated/releases"

rm -rf "$releases_dir"
mkdir -p "$releases_dir"

# `sort -V` puts the latest release of each major version last, and it replaces the ones before it.
tags="$(git -C "$repo_dir" tag --list 'v*' | grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$' | sort -V |
  awk -F. '{ latest[$1] = $0 } END { for (major in latest) print latest[major] }' || true)"
if [[ -z "$tags" ]]; then
  echo "extract-releases: no release tags; fetch them first (git fetch --tags)." >&2
  exit 1
fi

for tag in $tags; do
  # A clone rather than `git archive`: sync-docs.mjs reads the date of each document from its history.
  git clone --quiet --shared --no-checkout "$repo_dir" "$releases_dir/${tag#v}"
  git -C "$releases_dir/${tag#v}" -c advice.detachedHead=false checkout --quiet "$tag"
  echo "extract-releases: checked out $tag."
done
