#!/usr/bin/env bash
# Runs `docfx metadata` (pinned in .config/dotnet-tools.json) for sync-api.mjs: it reads the projects under src/ and
# writes one markdown page per public type into website/generated/docfx/<name>/out/. It compiles the projects in memory,
# so nothing has to be built first.
#
# <name> is `main`, the working tree. With `--releases` the latest release that extract-releases.sh checked out follows,
# under its version.
set -euo pipefail

website_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
repo_dir="$(cd "$website_dir/.." && pwd)"
releases_dir="$website_dir/generated/releases"

# Every target framework of a package has the same public API (one PublicAPI.Shipped.txt), so docfx may take any. The
# packages are read in one run, because docfx links the types of one package from another only then.
run_docfx() {
  local name="$1" root="$2"
  local work_dir="$website_dir/generated/docfx/$name"
  rm -rf "$work_dir"
  mkdir -p "$work_dir"
  cat > "$work_dir/docfx.json" <<JSON
{ "metadata": [{ "src": [{ "src": "$root/src", "files": ["*/*.csproj"] }], "dest": "out", "outputFormat": "markdown" }] }
JSON
  (cd "$repo_dir" && dotnet tool run docfx metadata "$work_dir/docfx.json" --logLevel error)
  return 0
}

(cd "$repo_dir" && dotnet tool restore)
run_docfx main "$repo_dir"
if [[ "${1:-}" == "--releases" ]]; then
  latest="$(find "$releases_dir" -mindepth 1 -maxdepth 1 -exec basename {} \; | sort -V | tail -n 1)"
  run_docfx "$latest" "$releases_dir/$latest"
fi
