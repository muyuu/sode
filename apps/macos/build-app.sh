#!/bin/sh
# macOS アプリをビルドし、apps/macos/build/Sode.app にまとめる。
# 先に generate-bindings.sh でバインディングを生成しておく。

set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)
package="$root/apps/macos/Sode"
app="$root/apps/macos/build/Sode.app"

swift build --package-path "$package" --configuration release --product Sode
bin=$(swift build --package-path "$package" --configuration release --show-bin-path)

# リポ全体で 1 つの版を、コアのクレートが持っている。
# cargo pkgid の出力は「…#sode-core@0.1.0」か「…#0.1.0」の形。
version=$(cargo pkgid --manifest-path "$root/Cargo.toml" --package sode-core)
version=${version##*#}
version=${version##*@}

rm -rf "$app"
mkdir -p "$app/Contents/MacOS"

cp "$bin/Sode" "$app/Contents/MacOS/Sode"

cp "$package/Info.plist" "$app/Contents/Info.plist"
plutil -replace CFBundleShortVersionString -string "$version" "$app/Contents/Info.plist"
plutil -replace CFBundleVersion -string "$version" "$app/Contents/Info.plist"

# Apple シリコンの Mac は、署名の無いコードを実行しない。配布用の署名ではなく、
# ビルドした Mac で動かすための署名を付ける。
codesign --force --sign - "$app"

echo "$app"
