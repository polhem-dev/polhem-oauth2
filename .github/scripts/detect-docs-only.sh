#!/usr/bin/env bash
# Decides what a run of build-ci.yml has to do, and writes two values to $GITHUB_OUTPUT:
#
#   build    `false` when a pull request changes only documentation: `.md` files, the documentation website in website/,
#            and the workflows that check and publish that website. The only .NET tests that read any of these compare
#            statements in `.md` files with the code. One operating system is enough for them, so the Ubuntu `build` job
#            runs for every pull request.
#   analyze  `false` when a pull request changes only `.md` files. SonarCloud also analyzes the JavaScript of the website
#            and the workflows, so the other documentation files still need the analysis.
#
# Everything unexpected (another event, no merge commit, an empty list) gives `true` for both, and a command that fails
# fails the script.
#
# The `detect` job of build-ci.yml runs this script once, on Ubuntu, and the other jobs read its outputs. A job can only
# decide for itself after it got its runner, which would make a documentation change wait for a macOS and a Windows
# machine.
#
# The `build` jobs are required checks of the branch protection on `main`, and GitHub reports a job skipped by `if:` as
# passing. By default a job is skipped when a job it needs fails, so a failed detection could let a pull request merge
# unbuilt. The `build` jobs therefore always start, and their first step fails unless this script succeeded and gave
# `true` or `false`.
#
# HEAD is the merge commit GitHub creates for the pull request, so `HEAD^1..HEAD` is exactly what the pull request
# would change on the current `main`, even when the branch is behind it. The checkout therefore needs a depth of at
# least 2. `--no-renames` lists both sides of a rename, so renaming a `.cs` file to `.md` still builds.
set -euo pipefail

build=true
analyze=true
if [[ "${GITHUB_EVENT_NAME:-}" == "pull_request" ]] && git rev-parse -q --verify 'HEAD^2' > /dev/null; then
  files=$(git diff --name-only --no-renames 'HEAD^1' HEAD)
  echo "Changed files:"
  printf '%s\n' "$files"
  if [[ -n "$files" ]]; then
    build=false
    analyze=false
    while IFS= read -r file; do
      case "$file" in
        *.md) ;;
        website/* | .github/workflows/docs-check.yml | .github/workflows/docs-website.yml) analyze=true ;;
        *)
          build=true
          analyze=true
          ;;
      esac
    done <<< "$files"
  fi
fi

echo "build=$build, analyze=$analyze"
{
  echo "build=$build"
  echo "analyze=$analyze"
} >> "$GITHUB_OUTPUT"
