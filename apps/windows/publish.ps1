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

$version = & (Join-Path $PSScriptRoot 'version.ps1')

if (Test-Path $out) {
    Remove-Item -Recurse -Force $out
}

& dotnet publish $project --configuration Release --runtime win-x64 --self-contained true --output $out "-p:Version=$($version.Version)" "-p:InformationalVersion=$($version.Display)"

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish が失敗した（終了コード $LASTEXITCODE）"
}
