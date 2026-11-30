#!/bin/bash
set -euo pipefail

# Turns the fragments in changes/ into a new entry in CHANGELOG, and sets the version in the app's project file.
# Usage: ./prepare-release.sh [version]
# Without a version it only shows what the entry would look like and changes nothing.

root="$(cd "$(dirname "$0")" && pwd)"
project="$root/Lalamachine.Desktop/Lalamachine.Desktop.csproj"
changelog="$root/CHANGELOG"
changes="$root/changes"
new_version="${1:-}"

fail() {
  echo "$1" >&2
  exit 1
}

# The types of fragments in the order they go in the entry, and what goes in front of their text.
types="feature bugfix"
prefix() {
  case "$1" in
    bugfix) printf 'Bugfix: ' ;;
  esac
}

fragments=()
unknown=()
for file in "$changes"/*; do
  [ -f "$file" ] || continue
  name="$(basename "$file")"
  [ "$name" = "README.md" ] && continue
  fragments+=("$file")
  # It would be deleted without ending up in the changelog.
  [[ "$name" =~ ^.+\.(feature|bugfix)\.md$ ]] || unknown+=("$name")
done
[ ${#fragments[@]} -gt 0 ] || fail "There are no fragments in changes/, so there's nothing for the changelog."
if [ ${#unknown[@]} -gt 0 ]; then
  fail "These don't look like <name>.<type>.md, with a type of feature or bugfix: $(printf '%s, ' "${unknown[@]}" | sed 's/, $//')"
fi

current="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$project" | head -n 1)"
[ -n "$current" ] || fail "No <Version> in $project"

if [ -n "$new_version" ]; then
  [[ "$new_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || fail "Give the version with three numbers, like $current."
  IFS=. read -r a1 a2 a3 <<< "$new_version"
  IFS=. read -r b1 b2 b3 <<< "$current"
  # 10# so that a part like 08 isn't read as octal.
  if (( 10#$a1 < 10#$b1 || (10#$a1 == 10#$b1 && (10#$a2 < 10#$b2 || (10#$a2 == 10#$b2 && 10#$a3 <= 10#$b3))) )); then
    fail "The version has to be higher than the current $current."
  fi
fi

items=""
for type in $types; do
  # The glob comes out sorted by name.
  for file in "$changes"/*."$type".md; do
    [ -f "$file" ] || continue
    # One line: every line trimmed, the empty ones left out, the rest joined with a space.
    text="$(tr -d '\r' < "$file" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//' | grep -v '^$' | paste -sd ' ' - || true)"
    [ -n "$text" ] || fail "$(basename "$file") is empty."
    items+=$'\n'"  * $(prefix "$type")$text"
  done
done

date="$(LC_ALL=C date '+%a %b %d %Y')"
entry="* $date space-santa ${new_version:-<version>}$items"

if [ -z "$new_version" ]; then
  echo "The version is $current now. With the changes/ as they are, the next entry in CHANGELOG would be:"
  echo
  echo "$entry"
  exit 0
fi

tmp="$(mktemp)"
{ printf '%s\n\n' "$entry"; cat "$changelog"; } > "$tmp"
# cat instead of mv, so that CHANGELOG keeps its permissions.
cat "$tmp" > "$changelog"
rm "$tmp"
sed -E "s|<Version>[^<]*</Version>|<Version>$new_version</Version>|" "$project" > "$project.tmp"
cat "$project.tmp" > "$project"
rm "$project.tmp"
rm "${fragments[@]}"

echo "$entry"
echo
echo "Look it over and commit it, then run build-macos.sh, and build-release.ps1 on Windows."
