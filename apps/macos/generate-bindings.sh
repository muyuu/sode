#!/bin/sh
# コアをビルドし、Swift のバインディングを apps/macos/SodeCore/Generated に生成する。

set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)
out="$root/apps/macos/SodeCore/Generated"
target="$root/target"
lib="$target/release/libsode_core.a"

# 指定しないと、同梱の SQLite がビルドした Mac の OS 向けになり、それより古い OS で動かない。
# SodeCore/Package.swift の platforms と合わせる。
export MACOSX_DEPLOYMENT_TARGET=13.0

# 生成器は、クレートの設定（uniffi.toml）を cargo metadata で探す。
cd "$root"

cargo build --package sode-core --release --target-dir "$target"

bindgen() {
    cargo run --package uniffi-bindgen-swift --release --target-dir "$target" -- "$@"
}

headers=$(mktemp -d)
trap 'rm -rf "$headers"' EXIT

rm -rf "$out"

bindgen "$lib" "$out/Sources" --swift-sources

# ヘッダーのディレクトリのモジュールマップは、module.modulemap という名前のものだけが読まれる。
# 生成器の --xcframework は .framework に入れる形のモジュールマップを出すので、
# 静的ライブラリとヘッダーを入れるここでは付けない。
bindgen "$lib" "$headers" --headers --modulemap \
    --module-name SodeCoreFFI --modulemap-filename module.modulemap

xcodebuild -create-xcframework \
    -library "$lib" -headers "$headers" \
    -output "$out/SodeCoreFFI.xcframework"
