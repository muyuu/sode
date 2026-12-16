# コアをビルドし、C# のバインディングとコアの DLL を apps/windows/Sode.Core/Generated に生成する。
#
# このファイルは BOM 付きの UTF-8 で保存する。Windows PowerShell 5.1 は、BOM の無いファイルを
# システムのコードページで読む。

$ErrorActionPreference = 'Stop'

# 版は v0.12.1+v0.32.2。タグは v<生成器の版>+v<対応する uniffi の版> で、コアが使う uniffi と
# 同じ版に対応するものにする。版が違うと、コアのライブラリを読めない。
# タグは付け替えられるので、コミットで固定する。
$generatorRepository = 'https://github.com/NordSecurity/uniffi-bindgen-cs'
$generatorRevision = 'b9c7a749336545753068aff0e454cefe392ae22d'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$out = Join-Path $root 'apps\windows\Sode.Core\Generated'
$target = Join-Path $root 'target'
$tools = Join-Path $target 'tools'
$lib = Join-Path $target 'release\sode_core.dll'

function Invoke-Checked {
    param([string] $Command, [string[]] $Arguments)

    & $Command @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "$Command が失敗した（終了コード $LASTEXITCODE）"
    }
}

# 生成器は、クレートの設定（uniffi.toml）を cargo metadata で探す。
Push-Location $root
try {
    # DLL にするのは Windows だけなので、コアの crate-type には足さず、ここで指定する。
    Invoke-Checked cargo @(
        'rustc', '--package', 'sode-core', '--release', '--lib', '--crate-type', 'cdylib',
        '--target-dir', $target
    )

    # --locked で、生成器のリポにある Cargo.lock のとおりにビルドする。
    # 入っているものが同じコミットなら、何もしない。
    Invoke-Checked cargo @(
        'install', 'uniffi-bindgen-cs',
        '--git', $generatorRepository, '--rev', $generatorRevision,
        '--locked', '--root', $tools
    )

    if (Test-Path $out) {
        Remove-Item -Recurse -Force $out
    }
    New-Item -ItemType Directory -Path $out | Out-Null

    # --no-format を付けないと、生成器は CSharpier での整形を試みる。
    Invoke-Checked (Join-Path $tools 'bin\uniffi-bindgen-cs.exe') @(
        '--library', $lib, '--out-dir', $out, '--no-format'
    )

    Copy-Item $lib $out
}
finally {
    Pop-Location
}
