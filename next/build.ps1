param(
    [string]$OutputDir = (Join-Path $PSScriptRoot 'dist'),
    [string]$Toolchain = (Join-Path $PSScriptRoot '..\tools')
)

$ErrorActionPreference = 'Stop'
$gpp = Get-ChildItem -Path $Toolchain -Recurse -Filter 'g++.exe' -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match 'mingw64\\bin' } | Select-Object -First 1
if (!$gpp) {
    # Tìm trong thư mục con winlibs-*
    $gpp = Get-ChildItem -Path $Toolchain -Recurse -Filter 'g++.exe' -ErrorAction SilentlyContinue |
        Select-Object -First 1
}
if (!$gpp) { throw "Không tìm thấy g++.exe trong $Toolchain — giải nén winlibs trước." }
$bin = $gpp.DirectoryName

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$src = Get-ChildItem -Path (Join-Path $PSScriptRoot 'src') -Filter '*.cpp' |
    ForEach-Object { '"' + $_.FullName + '"' }
$exe = Join-Path $OutputDir 'ICTCKey.exe'

$env:PATH = "$bin;$env:PATH"
$windres = Join-Path $bin 'windres.exe'
$resObj = Join-Path $env:TEMP 'ictckey_res.o'
& $windres -O coff -I (Join-Path $PSScriptRoot 'src') -o "$resObj" (Join-Path $PSScriptRoot 'src\app.rc')
if ($LASTEXITCODE -ne 0) { throw 'Biên dịch resource thất bại.' }
& (Join-Path $bin 'g++.exe') -std=c++17 -O2 -flto -ffunction-sections -fdata-sections `
    -municode -static -static-libgcc -static-libstdc++ `
    '-Wl,-subsystem,windows' '-Wl,--gc-sections' '-s' `
    -o "$exe" $src "$resObj" `
    -luser32 -lgdi32 -lshell32 -lole32 -lwininet -lnormaliz -lcomctl32 -lcomdlg32 -ladvapi32 -luuid
if ($LASTEXITCODE -ne 0) { throw 'Biên dịch thất bại.' }
Get-Item -LiteralPath $exe
