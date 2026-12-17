# コアのバインディングを生成し、配布用の実行ファイルを apps/windows/publish/Sode.exe に作る。
# .NET とコアの DLL を中に含み、このファイルだけで動く。
#
# このファイルは BOM 付きの UTF-8 で保存する。Windows PowerShell 5.1 は、BOM の無いファイルを
# システムのコードページで読む。

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $root 'apps\windows\Sode\Sode.csproj'
$out = Join-Path $root 'apps\windows\publish'

& (Join-Path $PSScriptRoot 'generate-bindings.ps1')

# リポ全体で 1 つの版を、コアのクレートが持っている。
# cargo pkgid の出力は「…#sode-core@0.1.0」か「…#0.1.0」の形。
$package = & cargo pkgid --manifest-path (Join-Path $root 'Cargo.toml') --package sode-core
if ($LASTEXITCODE -ne 0) {
    throw "cargo pkgid が失敗した（終了コード $LASTEXITCODE）"
}
$version = ($package -split '[#@]')[-1]

if (Test-Path $out) {
    Remove-Item -Recurse -Force $out
}

& dotnet publish $project --configuration Release --runtime win-x64 --self-contained true --output $out "-p:Version=$version"

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish が失敗した（終了コード $LASTEXITCODE）"
}
