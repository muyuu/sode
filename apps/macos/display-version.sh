#!/bin/sh
# アプリの設定に出す版を、標準出力に書く。
# 配布版は「0.4.0」、ローカルのビルドは「0.4.0（ローカル a1b2c3d + 変更あり）」の形。
# apps/windows/version.ps1 と形を揃える。
#
# 使い方: display-version.sh <コアの版> <リポのルート>
#
# 環境変数
#   SODE_RELEASE  配布版のビルドで 1 にする。無ければローカルのビルドとして扱う。

set -eu

version=$1
root=$2

if [ "${SODE_RELEASE:-}" = 1 ]; then
  echo "$version"
  exit 0
fi

# ソースを zip で落としたときのように、git のリポでないこともある。
if ! hash=$(git -C "$root" rev-parse --short HEAD 2> /dev/null); then
  echo "${version}（ローカル）"
  exit 0
fi

if [ -n "$(git -C "$root" status --porcelain)" ]; then
  hash="$hash + 変更あり"
fi

echo "${version}（ローカル ${hash}）"
