param(
    [string]$Compiler = (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!(Test-Path -LiteralPath $Compiler)) { throw "Không thấy csc.exe tại $Compiler — cần .NET Framework 4.x." }

function Invoke-Checks([string]$name, [string[]]$sources) {
    $output = Join-Path ([IO.Path]::GetTempPath()) ('ICTCKey.' + $name + '.' + [Guid]::NewGuid().ToString('N') + '.exe')
    try {
        & $Compiler /nologo /codepage:65001 "/out:$output" @sources
        if ($LASTEXITCODE -ne 0) { throw ('Không biên dịch được bài kiểm tra ' + $name + '.'); }
        & $output
        if ($LASTEXITCODE -ne 0) { throw ('Bài kiểm tra ' + $name + ' không đạt.'); }
    } finally {
        if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
    }
}

Invoke-Checks 'VietEngine' @(
    (Join-Path $root 'src/VietEngine.cs'),
    (Join-Path $PSScriptRoot 'VietEngineChecks.cs'))

Invoke-Checks 'Proofreader' @(
    (Join-Path $root 'src/Proofreader.cs'),
    (Join-Path $PSScriptRoot 'ProofreaderChecks.cs'))

Write-Host 'Tất cả bài kiểm tra đơn vị đạt.'
