#!/bin/sh
# macOS アプリをビルドし、apps/macos/build/Sode.app にまとめる。
# 先に generate-bindings.sh でバインディングを生成しておく。
#
# 環境変数
#   SODE_ARCH                 アプリをビルドする CPU（arm64 か x86_64）。無ければ、ビルドする Mac と同じ。
#                             generate-bindings.sh と同じものを渡す。
#   SODE_CODESIGN_IDENTITY    署名に使う、キーチェーンの証明書の名前。
#                             同じ証明書で署名した版どうしは、アクセシビリティの許可を引き継ぐ。
#   SODE_THIRD_PARTY_NOTICES  アプリに入れる、含むソフトウェアのライセンス表記のファイル。
#                             配布するときに指定する。無いときは入れない。
#   SODE_RELEASE              配布版のビルドで 1 にする。display-version.sh を参照。

set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)
package="$root/apps/macos/Sode"
app="$root/apps/macos/build/Sode.app"

build() {
  swift build --package-path "$package" --configuration release ${SODE_ARCH:+--arch "$SODE_ARCH"} "$@"
}

build --product Sode
bin=$(build --show-bin-path)

# リポ全体で 1 つの版を、コアのクレートが持っている。
# cargo pkgid の出力は「…#sode-core@0.1.0」か「…#0.1.0」の形。
version=$(cargo pkgid --manifest-path "$root/Cargo.toml" --package sode-core)
version=${version##*#}
version=${version##*@}

rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"

cp "$bin/Sode" "$app/Contents/MacOS/Sode"
cp "$package/Resources/"* "$app/Contents/Resources/"

cp "$package/Info.plist" "$app/Contents/Info.plist"
plutil -replace CFBundleShortVersionString -string "$version" "$app/Contents/Info.plist"
plutil -replace CFBundleVersion -string "$version" "$app/Contents/Info.plist"
plutil -replace SodeDisplayVersion -string \
  "$("$root/apps/macos/display-version.sh" "$version" "$root")" "$app/Contents/Info.plist"

# 署名した後にファイルを足すと、署名が壊れる。
if [ -n "${SODE_THIRD_PARTY_NOTICES:-}" ]; then
  cp "$SODE_THIRD_PARTY_NOTICES" "$app/Contents/Resources/THIRD-PARTY-NOTICES.md"
fi

# Apple シリコンの Mac は、署名の無いコードを実行しない。証明書の指定が無いときは、
# ビルドした Mac で動かすための、証明書を使わない署名を付ける。
codesign --force --sign "${SODE_CODESIGN_IDENTITY:--}" "$app"

echo "$app"
