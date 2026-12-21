#!/usr/bin/env bash
# <base> から <head> への変更が、コアの版を変えただけなら true、それ以外は false を出力する。
# 版だけとするのは、変わったファイルが core/Cargo.toml と Cargo.lock だけで、
# その版を元に戻すと <base> と同じ内容になるとき。依存の更新などで、ほかの行も変わるものは false。
set -euo pipefail

base=$1
head=$2

answer() {
  echo "$1"
  exit 0
}

files=$(git diff --name-only "$base" "$head")
[ -n "$files" ] || answer false
while read -r file; do
  case "$file" in
    core/Cargo.toml | Cargo.lock) ;;
    *) answer false ;;
  esac
done <<< "$files"

package_version() {
  git show "$1:core/Cargo.toml" | sed -n 's/^version = "\(.*\)"$/\1/p' | head -n 1
}

old=$(package_version "$base")
new=$(package_version "$head")
[ -n "$old" ] && [ -n "$new" ] && [ "$old" != "$new" ] || answer false

# core/Cargo.toml は [package] の、Cargo.lock は sode-core の項目の、version の行だけを戻す。
restore_manifest() {
  awk -v new="version = \"$new\"" -v old="version = \"$old\"" '
    /^\[/ { in_package = ($0 == "[package]") }
    in_package && $0 == new { $0 = old }
    { print }
  '
}

restore_lock() {
  awk -v new="version = \"$new\"" -v old="version = \"$old\"" '
    previous == "name = \"sode-core\"" && $0 == new { $0 = old }
    { print; previous = $0 }
  '
}

cmp -s <(git show "$head:core/Cargo.toml" | restore_manifest) <(git show "$base:core/Cargo.toml") || answer false
cmp -s <(git show "$head:Cargo.lock" | restore_lock) <(git show "$base:Cargo.lock") || answer false

answer true
