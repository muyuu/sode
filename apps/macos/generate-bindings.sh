#!/bin/sh
# コアをビルドし、Swift のバインディングを apps/macos/SodeCore/Generated に生成する。
#
# 環境変数
#   SODE_ARCH  コアをビルドする CPU（arm64 か x86_64）。無ければ、ビルドする Mac と同じ。
#              ビルドする Mac と違うときは、先に rustup target add でその CPU 向けを入れておく。

set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)
out="$root/apps/macos/SodeCore/Generated"
target="$root/target"

case "${SODE_ARCH:-}" in
    "") triple= ;;
    arm64) triple=aarch64-apple-darwin ;;
    x86_64) triple=x86_64-apple-darwin ;;
    *)
        echo "SODE_ARCH は arm64 か x86_64 にする: $SODE_ARCH" >&2
        exit 1
        ;;
esac
lib="$target${triple:+/$triple}/release/libsode_core.a"

# 指定しないと、同梱の SQLite がビルドした Mac の OS 向けになり、それより古い OS で動かない。
# SodeCore/Package.swift の platforms と合わせる。
export MACOSX_DEPLOYMENT_TARGET=13.0

# 生成器は、クレートの設定（uniffi.toml）を cargo metadata で探す。
cd "$root"

cargo build --package sode-core --release --target-dir "$target" ${triple:+--target "$triple"}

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
