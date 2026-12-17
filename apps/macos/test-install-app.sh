#!/bin/sh
# install-app.sh のテスト。
#
# 一時ディレクトリに、Sode とは別のバンドル ID の小さなアプリを作って、入れる・入れ替える。
# 動いている Sode にも、/Applications にも触らない。

set -eu

install="$(cd "$(dirname "$0")" && pwd)/install-app.sh"
bundle_id="io.github.muyuu.sode.install-test.$$"

root=$(mktemp -d)
root=$(cd "$root" && pwd -P)
dir="$root/Applications"
dest="$dir/Sode.app"
log="$root/log"
failures=0

cleanup() {
    chflags -R nouchg "$root"
    chmod -R u+w "$root"
    pkill -f "^$root/" || true
    rm -rf "$root"
}
trap cleanup EXIT

# 画面に何も出さない、常駐するアプリ。「refuse」があると、終了を断る。
cat > "$root/fake.swift" <<'SWIFT'
import AppKit

final class Delegate: NSObject, NSApplicationDelegate {
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        let marker = Bundle.main.bundleURL.deletingLastPathComponent().appending(path: "refuse")

        return FileManager.default.fileExists(atPath: marker.path) ? .terminateCancel : .terminateNow
    }
}

let delegate = Delegate()
NSApplication.shared.delegate = delegate
NSApplication.shared.setActivationPolicy(.accessory)
NSApplication.shared.run()
SWIFT
xcrun swiftc -target "$(uname -m)-apple-macosx13.0" "$root/fake.swift" -o "$root/fake"

# 版が $1 のアプリを、$root/build-$1/Sode.app に作る。
make_app() {
    app="$root/build-$1/Sode.app"
    mkdir -p "$app/Contents/MacOS"
    cp "$root/fake" "$app/Contents/MacOS/Sode"

    plist="$app/Contents/Info.plist"
    plutil -create xml1 "$plist"
    plutil -insert CFBundleIdentifier -string "${2:-$bundle_id}" "$plist"
    plutil -insert CFBundleExecutable -string Sode "$plist"
    plutil -insert CFBundlePackageType -string APPL "$plist"
    plutil -insert CFBundleShortVersionString -string "$1" "$plist"
    plutil -insert LSUIElement -bool true "$plist"
    codesign --force --sign - "$app" 2> /dev/null
}

run_install() {
    SODE_INSTALL_DIR="$dir" "$install" "$1" > "$log" 2>&1
}

installed_version() {
    plutil -extract CFBundleShortVersionString raw "$dest/Contents/Info.plist"
}

installed_pid() {
    pgrep -f "^$dest/Contents/MacOS/Sode" || true
}

wait_for_start() {
    for _ in $(seq 50); do
        [ -z "$(installed_pid)" ] || return 0
        sleep 0.2
    done
    return 1
}

start() {
    open "$dest"
    wait_for_start
    # 起動し終える前の終了の頼みは、届かないことがある。
    sleep 1
}

stop() {
    pkill -f "^$root/" || true
    while pgrep -f "^$root/" > /dev/null; do sleep 0.1; done
}

# 続けて渡したコマンドが成功すれば、合格。
check() {
    name=$1
    shift
    if "$@"; then
        echo "ok: $name"
    else
        echo "NG: $name"
        sed 's/^/    /' "$log"
        failures=$((failures + 1))
    fi
}

is_version() { [ "$(installed_version)" = "$1" ]; }
is_stopped() { [ -z "$(installed_pid)" ]; }
is_clean() { [ "$(ls -A "$dir")" = "${1:-Sode.app}" ]; }
says() { grep -q "$1" "$log"; }
fails() { ! "$@"; }

reset() {
    stop
    chflags -R nouchg "$dir" 2> /dev/null || true
    chmod -R u+w "$dir" 2> /dev/null || true
    rm -rf "$dir"
    mkdir "$dir"
}

make_app 1
make_app 2
make_app other "$bundle_id.other"

reset
check "入れられる" run_install "$root/build-1/Sode.app"
check "入れた版になる" is_version 1
check "途中のファイルが残らない" is_clean
check "入れただけでは起動しない" is_stopped
check "許可が要ることを伝える" says "アクセシビリティの許可が要ります"

check "入れ替えられる" run_install "$root/build-2/Sode.app"
check "新しい版になる" is_version 2
check "入れ替えた後も、途中のファイルが残らない" is_clean
check "動いていなければ、起動しない" is_stopped
check "署名が変わると、許可の与え直しを伝える" says "許可を与え直してください"

check "同じ署名のものに入れ替えられる" run_install "$root/build-2/Sode.app"
check "署名が同じなら、許可が残ることを伝える" says "許可はそのまま"

reset
run_install "$root/build-1/Sode.app"
start
before=$(installed_pid)
check "動いていても入れ替えられる" run_install "$root/build-2/Sode.app"
check "動いていたら、起動し直す" wait_for_start
check "起動し直したのは、別のプロセス" [ "$(installed_pid)" != "$before" ]
check "動いていても、新しい版になる" is_version 2

reset
run_install "$root/build-1/Sode.app"
start
before=$(installed_pid)
touch "$dir/refuse"
check "終了できないと、失敗する" fails run_install "$root/build-2/Sode.app"
rm "$dir/refuse"
check "終了できないと、前の版が残る" is_version 1
check "終了できなかったアプリは、動いたまま" [ "$(installed_pid)" = "$before" ]
check "終了できなかったとき、途中のファイルが残らない" is_clean

reset
run_install "$root/build-1/Sode.app"
start
chflags uchg "$dest"
check "終了した後に入れ替えられないと、失敗する" fails run_install "$root/build-2/Sode.app"
chflags nouchg "$dest"
check "入れ替えられないと、前の版が残る" is_version 1
check "入れ替えられないと、前の版を起動し直す" wait_for_start
check "入れ替えられないとき、途中のファイルが残らない" is_clean

reset
run_install "$root/build-1/Sode.app"
chmod a-w "$dir"
check "書けない場所では、失敗する" fails run_install "$root/build-2/Sode.app"
chmod u+w "$dir"
check "書けない場所では、前の版が残る" is_version 1

reset
run_install "$root/build-other/Sode.app"
check "別のアプリがあると、失敗する" fails run_install "$root/build-1/Sode.app"
check "別のアプリに手を加えない" is_version other

[ "$failures" -eq 0 ] || { echo "$failures 件が失敗"; exit 1; }
