#!/bin/sh
# macOS アプリをビルドして、/Applications に入れる。もう入っているときは、入れ替える。
#
# sode が動いているときは、どこから起動したものでも、終了してから入れ替え、起動し直す。
# 失敗したときは、前の版が残る。
#
# 引数にアプリの場所を渡すと、ビルドせずに、それを入れる。
#
# 環境変数
#   SODE_CODESIGN_IDENTITY  署名に使う証明書の名前。build-app.sh を参照。
#   SODE_INSTALL_DIR        入れる場所。既定は /Applications。

set -eu

root=$(cd "$(dirname "$0")/../.." && pwd)
dir=${SODE_INSTALL_DIR:-/Applications}
dest="$dir/Sode.app"

if [ $# -gt 0 ]; then
    app=$1
else
    "$root/apps/macos/generate-bindings.sh"
    "$root/apps/macos/build-app.sh"
    app="$root/apps/macos/build/Sode.app"
fi

bundle_id_of() {
    plutil -extract CFBundleIdentifier raw "$1/Contents/Info.plist"
}

# macOS が、許可を与えたアプリと同じものかを見分ける条件。
requirement_of() {
    codesign --display --requirements - "$1" 2> /dev/null | sed -n 's/^.*designated => //p'
}

# $1 のバンドル ID で動いているアプリの、プロセスの番号と場所を、1 行に 1 つずつ出す。
running_apps() {
    osascript -l JavaScript - "$1" << 'JXA'
ObjC.import("AppKit");
function run([id]) {
    return $.NSRunningApplication.runningApplicationsWithBundleIdentifier(id).js
        .map((app) => `${app.processIdentifier} ${app.bundleURL.path.js}`)
        .join("\n");
}
JXA
}

# シグナルで終わらせると、アプリは保存していないスニペットを保存できない。
# メニューの「終了」と同じ頼み方をする。
ask_to_quit() {
    osascript -l JavaScript - "$1" << 'JXA'
ObjC.import("AppKit");
function run([id]) {
    $.NSRunningApplication.runningApplicationsWithBundleIdentifier(id).js
        .forEach((app) => app.terminate);
}
JXA
}

wait_for_exit() {
    for _ in $(seq 50); do
        kill -0 "$1" 2> /dev/null || return 0
        sleep 0.2
    done

    return 1
}

bundle_id=$(bundle_id_of "$app")

if [ -e "$dest" ] && [ "$(bundle_id_of "$dest")" != "$bundle_id" ]; then
    echo "$dest は sode ではないので、入れ替えません。" >&2
    exit 1
fi

# 名前の変更だけで入れ替えられるよう、同じディスクに用意する。
if ! work=$(mktemp -d "$dir/.sode-install.XXXXXX"); then
    echo "$dir に書き込めません。" >&2
    exit 1
fi

# 終了させたアプリの場所。
quit_app=""

finish() {
    status=$?
    trap - EXIT

    if [ -e "$work/old.app" ] && [ ! -e "$dest" ] && ! mv "$work/old.app" "$dest"; then
        echo "前の版を戻せませんでした。$work/old.app にあります。" >&2
        exit 1
    fi
    rm -rf "$work"

    if [ "$status" -ne 0 ]; then
        echo "入れられませんでした。前の版があれば、そのまま残っています。" >&2
        [ -z "$quit_app" ] || open "$quit_app"
    fi

    exit "$status"
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' HUP TERM

ditto "$app" "$work/new.app"

old_requirement=""
[ ! -e "$dest" ] || old_requirement=$(requirement_of "$dest")
new_requirement=$(requirement_of "$work/new.app")

running=$(running_apps "$bundle_id")
if [ -n "$running" ]; then
    echo "sode を終了します。"
    ask_to_quit "$bundle_id"

    while read -r pid path; do
        if ! wait_for_exit "$pid"; then
            echo "sode が終了しません。保存できないスニペットがあるときは、保存するか取り消してください。" >&2
            exit 1
        fi
        quit_app=$path
    done << EOF
$running
EOF
fi

[ ! -e "$dest" ] || mv "$dest" "$work/old.app"
mv "$work/new.app" "$dest"

echo "$dest に入れました。"

if [ -z "$old_requirement" ]; then
    echo "貼り付けるには、アクセシビリティの許可が要ります。"
elif [ "$old_requirement" = "$new_requirement" ]; then
    echo "署名は前の版と同じなので、アクセシビリティの許可はそのまま使えます。"
else
    echo "署名が前の版と変わったので、アクセシビリティの許可を与え直してください。"
    echo "「システム設定」の「アクセシビリティ」の一覧から sode を消して、追加し直します。"
fi

# ビルドのたびに変わる署名では、許可を与えても、次の版で外れる。
case $new_requirement in
    cdhash*)
        echo "SODE_CODESIGN_IDENTITY で証明書を指定すると、入れ替えても許可が外れなくなります。"
        ;;
esac

[ -z "$quit_app" ] || open "$dest" || echo "起動し直せませんでした。$dest を開いてください。" >&2
