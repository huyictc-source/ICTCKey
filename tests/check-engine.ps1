$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$output = Join-Path ([IO.Path]::GetTempPath()) ('ICTCKey.EngineChecks.' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /codepage:65001 "/out:$output" (Join-Path $root 'src/VietEngine.cs') (Join-Path $PSScriptRoot 'VietEngineChecks.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Không biên dịch được bài kiểm tra bộ gõ.' }
    & $output
    if ($LASTEXITCODE -ne 0) { throw 'Bài kiểm tra bộ gõ không đạt.' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
