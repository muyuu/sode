# アプリをビルドして起動する。動いている sode は終了する。
#
# このファイルは BOM 付きの UTF-8 で保存する。Windows PowerShell 5.1 は、BOM の無いファイルを
# システムのコードページで読む。

$ErrorActionPreference = 'Stop'

# 動いている間は実行ファイルを消せず、ビルドできない。
$session = (Get-Process -Id $PID).SessionId
$running = @(Get-Process -Name 'Sode' -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })

foreach ($process in $running) {
    # スニペットの変更は、ウインドウを閉じるときに保存される。出ているウインドウが無ければ、
    # 強制的に終わらせても失われない。
    if ($process.MainWindowHandle -ne [IntPtr]::Zero) {
        throw 'sode のウインドウが開いています。スニペットの管理と設定を閉じてから、もう一度実行してください。'
    }

    Write-Host 'sode を終了します。'
    Stop-Process -InputObject $process -Force
    $process.WaitForExit()
}

& (Join-Path $PSScriptRoot 'build.ps1')

Start-Process -FilePath (Join-Path $PSScriptRoot 'build\Sode.exe')
