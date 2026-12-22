# アプリの版を返す。Version はコアの版、Display は設定に出す版。
# Display は、配布版では「0.4.0」、ローカルのビルドでは「0.4.0（ローカル a1b2c3d + 変更あり）」の形。
# apps/macos/display-version.sh と形を揃える。
#
# 環境変数
#   SODE_RELEASE  配布版のビルドで 1 にする。無ければローカルのビルドとして扱う。
#
# このファイルは BOM 付きの UTF-8 で保存する。Windows PowerShell 5.1 は、BOM の無いファイルを
# システムのコードページで読む。

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

# リポ全体で 1 つの版を、コアのクレートが持っている。
# cargo pkgid の出力は「…#sode-core@0.1.0」か「…#0.1.0」の形。
$package = & cargo pkgid --manifest-path (Join-Path $root 'Cargo.toml') --package sode-core
if ($LASTEXITCODE -ne 0) {
    throw "cargo pkgid が失敗した（終了コード $LASTEXITCODE）"
}
$version = ($package -split '[#@]')[-1]

$display = $version
if ($env:SODE_RELEASE -ne '1') {
    # ソースを zip で落としたときのように、git のリポでないこともある。
    $hash = & git -C $root rev-parse --short HEAD
    if ($LASTEXITCODE -ne 0) {
        $display = "${version}（ローカル）"
    }
    elseif (& git -C $root status --porcelain) {
        $display = "${version}（ローカル $hash + 変更あり）"
    }
    else {
        $display = "${version}（ローカル $hash）"
    }
}

[pscustomobject]@{ Version = $version; Display = $display }
