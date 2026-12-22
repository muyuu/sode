# コアのバインディングを生成し、アプリをビルドして apps/windows/build にまとめる。
#
# このファイルは BOM 付きの UTF-8 で保存する。Windows PowerShell 5.1 は、BOM の無いファイルを
# システムのコードページで読む。

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $root 'apps\windows\Sode\Sode.csproj'
$out = Join-Path $root 'apps\windows\build'

& (Join-Path $PSScriptRoot 'generate-bindings.ps1')

# 前のビルドのファイルが残ると、消したはずのものが動いて見える。
if (Test-Path $out) {
    Remove-Item -Recurse -Force $out
}

$version = & (Join-Path $PSScriptRoot 'version.ps1')

& dotnet build $project --configuration Release --output $out "-p:Version=$($version.Version)" "-p:InformationalVersion=$($version.Display)"

if ($LASTEXITCODE -ne 0) {
    throw "dotnet build が失敗した（終了コード $LASTEXITCODE）"
}
