#!/bin/sh
# バンドル ID が $1 の動いているアプリを、どこから起動したものでも終了し、その場所を出力する。
# 複数あれば、最後に終了したものの場所を出力する。動いていなければ、何も出力しない。
# 終了を断られたら、それまでに終了したものの場所を出力して、失敗する。

set -eu

# 動いているアプリの、プロセスの番号と場所を、1 行に 1 つずつ出す。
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

running=$(running_apps "$1")
[ -n "$running" ] || exit 0

quit_app=""
trap '[ -z "$quit_app" ] || echo "$quit_app"' EXIT

echo "sode を終了します。" >&2
ask_to_quit "$1"

while read -r pid path; do
    if ! wait_for_exit "$pid"; then
        echo "sode が終了しません。保存できないスニペットがあるときは、保存するか取り消してください。" >&2
        exit 1
    fi
    quit_app=$path
done << EOF
$running
EOF
