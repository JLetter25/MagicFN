#!/bin/bash
# Publishes the apps in Builds as a new version on GitHub. From then on apps update themselves to it, so it asks first.
#
#   Tools/publish.sh           a stable version, for everybody
#   Tools/publish.sh --beta    only for people who chose Beta in the settings
#   Tools/publish.sh --stable 0.9.1    declares a beta stable: the same files, now for everybody
#
# With --yes it does not ask.
set -euo pipefail
cd "$(dirname "$0")/.."
repository=JLetter25/MagicFN # GitHub follows this name after the repository is renamed, too.

stop() { echo "Not published: $1" >&2; exit 1; }

is_beta=false; says_yes=false; declared=
while [[ $# -gt 0 ]]; do
  case $1 in
    --beta) is_beta=true ;;
    --stable) declared=${2:-}; [[ -n $declared ]] || stop "say which version, such as --stable 0.9.1"; shift ;;
    --yes) says_yes=true ;;
    *) stop "$1 is not known. The first lines of this file say what is." ;;
  esac
  shift
done

ask() {
  if $says_yes; then return; fi
  local answer
  read -r -p "$1 Type yes: " answer
  [[ $answer == yes ]] || stop "you did not type yes."
}

command -v gh >/dev/null || stop "the GitHub CLI is missing. Get it at https://cli.github.com and run: gh auth login"

if [[ -n $declared ]]; then
  [[ $(gh release view "v$declared" --repo "$repository" --json isPrerelease --jq .isPrerelease) == true ]] || stop "there is no beta $declared."
  ask "Declare $declared stable, for everybody?"
  gh release edit "v$declared" --repo "$repository" --prerelease=false --latest
  echo "Stable now: https://github.com/$repository/releases/tag/v$declared"
  exit
fi

version=$(sed -n 's/^  bundleVersion: //p' ProjectSettings/ProjectSettings.asset | tr -d '\r')
[[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || stop "the version of the project is not like 0.8.0."
files=("Builds/ManaFN-$version-Mac.zip" "Builds/ManaFN-$version-Windows.zip")
# Apps up to version 0.16.0 only find files with the old name of the game. See AddForOldApps in AppBuilder.cs.
files+=("Builds/MagicFN-$version-Mac.zip" "Builds/MagicFN-$version-Windows.zip")
for file in "${files[@]}"; do [[ -f $file ]] || stop "$file is missing. In Unity, select ManaFN > Build App for Friends."; done

# What is new in this version, from the changelog.
notes=$(awk -v start="## $version - " 'index($0, start) == 1 { on = 1; next } /^## / { on = 0 } on' CHANGELOG.md)
[[ -n ${notes//[[:space:]]/} ]] || stop "CHANGELOG.md has no list for version $version."
git fetch --quiet origin main
commit=$(git rev-parse HEAD)
git merge-base --is-ancestor "$commit" origin/main || stop "this commit is not on main yet."
if gh release view "v$version" --repo "$repository" >/dev/null 2>&1; then stop "version $version is there already."; fi

kind="for everybody"; options=(--latest)
if $is_beta; then kind="as a beta"; options=(--prerelease); fi
echo "Version $version, $kind, from commit ${commit:0:7}:"
ls -lh "${files[@]}"
ask "Publish it $kind?"

# A draft first, so that nobody's app finds a version with only one of the files.
gh release create "v$version" "${files[@]}" --repo "$repository" --target "$commit" --title "ManaFN $version" --notes "$notes" --draft
gh release edit "v$version" --repo "$repository" --draft=false "${options[@]}"
echo "Published: https://github.com/$repository/releases/tag/v$version"
