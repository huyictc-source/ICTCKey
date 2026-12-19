param(
    [switch]$RegenerateIcon,
    [string]$OutputPath = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Cần .NET Framework 4.8 trên Windows.' }
$assetsPath = Join-Path $PSScriptRoot 'assets'
$iconPath = Join-Path $assetsPath 'ictc-key.ico'
New-Item -ItemType Directory -Path $outputPath -Force | Out-Null

if ($RegenerateIcon -or !(Test-Path -LiteralPath $iconPath)) {
    $generator = Join-Path ([IO.Path]::GetTempPath()) ('ICTCKey.DrawIcon.' + [Guid]::NewGuid().ToString('N') + '.exe')
    try {
        & $compiler /nologo /r:System.Drawing.dll "/out:$generator" (Join-Path $assetsPath 'DrawIcon.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Không biên dịch được công cụ tạo icon.' }
        & $generator $assetsPath
        if ($LASTEXITCODE -ne 0) { throw 'Không tạo được icon.' }
    } finally {
        if (Test-Path -LiteralPath $generator) { Remove-Item -LiteralPath $generator }
    }
}

$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' |
    Select-Object -ExpandProperty FullName
$exe = Join-Path $outputPath 'ICTCKey.exe'
$manifest = Join-Path $PSScriptRoot 'src\app.manifest'
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "/out:$exe" "/win32manifest:$manifest" "/win32icon:$iconPath" "/resource:$iconPath,ICTCKey.Icon" $sources
if ($LASTEXITCODE -ne 0) { throw 'Không biên dịch được ICTC Key.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\runtime.config') -Destination "$exe.config" -Force
Get-Item -LiteralPath $exe
