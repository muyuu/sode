#!/bin/sh
# macOS アプリをビルドして、/Applications に入れずに起動する。動いている sode は終了する。
#
# 環境変数
#   SODE_CODESIGN_IDENTITY  署名に使う証明書の名前。build-app.sh を参照。

set -eu

dir=$(cd "$(dirname "$0")" && pwd)
app="$dir/build/Sode.app"

# Command Line Tools だけでは、ビルドできない。
xcode=/Applications/Xcode.app/Contents/Developer
if [ -z "${DEVELOPER_DIR:-}" ] && [ -d "$xcode" ]; then
    case $(xcode-select --print-path 2> /dev/null) in
        *.app/*) ;;
        *) export DEVELOPER_DIR="$xcode" ;;
    esac
fi

"$dir/generate-bindings.sh"
"$dir/build-app.sh"

"$dir/quit-app.sh" "$(plutil -extract CFBundleIdentifier raw "$app/Contents/Info.plist")" > /dev/null
open "$app"
