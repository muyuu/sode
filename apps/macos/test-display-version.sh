#!/bin/sh
# display-version.sh を、一時ディレクトリのリポで試す。

set -eu

script=$(cd "$(dirname "$0")" && pwd)/display-version.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

expect() {
  actual=$(SODE_RELEASE="$2" "$script" 1.2.3 "$work/$3")

  if [ "$actual" != "$4" ]; then
    echo "$1: 「$4」のはずが「$actual」" >&2
    exit 1
  fi
}

mkdir "$work/plain" "$work/repo"
git -C "$work/repo" init -q
echo a > "$work/repo/file"
git -C "$work/repo" add file
git -C "$work/repo" -c user.name=test -c user.email=test@example.com -c commit.gpgsign=false \
  commit -q -m test
hash=$(git -C "$work/repo" rev-parse --short HEAD)

expect "配布版は、版だけ" 1 repo "1.2.3"
expect "ローカルは、ハッシュが付く" "" repo "1.2.3（ローカル $hash）"

echo b > "$work/repo/file"
expect "コミットしていない変更があると、それが分かる" "" repo "1.2.3（ローカル $hash + 変更あり）"
git -C "$work/repo" restore file

echo c > "$work/repo/new"
expect "新しいファイルも、変更に数える" "" repo "1.2.3（ローカル $hash + 変更あり）"

expect "git のリポでなければ、ハッシュは付かない" "" plain "1.2.3（ローカル）"

echo "display-version.sh: OK"
