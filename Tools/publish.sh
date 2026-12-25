#!/bin/bash
# Publishes the apps in Builds as a new version on GitHub. From then on every app updates itself to it, so it asks first.
set -euo pipefail
cd "$(dirname "$0")/.."
repository=JLetter25/MagicFN

stop() { echo "Not published: $1" >&2; exit 1; }

command -v gh >/dev/null || stop "the GitHub CLI is missing. Get it at https://cli.github.com and run: gh auth login"
version=$(sed -n 's/^  bundleVersion: //p' ProjectSettings/ProjectSettings.asset | tr -d '\r')
[[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || stop "the version of the project is not like 0.8.0."
files=("Builds/MagicFN-$version-Mac.zip" "Builds/MagicFN-$version-Windows.zip")
for file in "${files[@]}"; do [[ -f $file ]] || stop "$file is missing. In Unity, select MagicFN > Build App for Friends."; done

# What is new in this version, from the changelog.
notes=$(awk -v start="## $version - " 'index($0, start) == 1 { on = 1; next } /^## / { on = 0 } on' CHANGELOG.md)
[[ -n ${notes//[[:space:]]/} ]] || stop "CHANGELOG.md has no list for version $version."
git fetch --quiet origin main
commit=$(git rev-parse HEAD)
git merge-base --is-ancestor "$commit" origin/main || stop "this commit is not on main yet."
if gh release view "v$version" --repo "$repository" >/dev/null 2>&1; then stop "version $version is there already."; fi

echo "Version $version, from commit ${commit:0:7}:"
ls -lh "${files[@]}"
if [[ ${1:-} != --yes ]]; then
  read -r -p "Publish it for everybody? Type yes: " answer
  [[ $answer == yes ]] || stop "you did not type yes."
fi

# A draft first, so that nobody's app finds a version with only one of the files.
gh release create "v$version" "${files[@]}" --repo "$repository" --target "$commit" --title "MagicFN $version" --notes "$notes" --draft
gh release edit "v$version" --repo "$repository" --draft=false --latest
echo "Published: https://github.com/$repository/releases/tag/v$version"
