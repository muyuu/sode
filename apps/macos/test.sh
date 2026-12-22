#!/bin/sh
# macOS アプリ、Swift バインディング、プラグインのテストを、すべて実行する。
# 先に generate-bindings.sh でバインディングを生成しておく。

set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)

# テストのほとんどの時間はビルドで、パッケージごとに分けると、共通の依存を何度もビルドする。
# 1 つの場所を共有し、すべてに依存する Sode を最初にビルドすると、後のものはテストだけのビルドで済む。
for package in "$root/apps/macos/Sode" "$root/apps/macos/SodeCore" "$root"/plugins/*/macos/*/; do
    swift test --package-path "$package" --scratch-path "$root/apps/macos/.build/test"
done
