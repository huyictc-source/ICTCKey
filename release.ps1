param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [string]$Notes = "Nâng cấp và cải thiện hiệu năng ICTC Key.",
    [switch]$SkipGit
)

$ErrorActionPreference = 'Stop'
$utf8Bom = New-Object System.Text.UTF8Encoding($true)

Write-Host "=== Đóng gói & phát hành ICTC Key v$Version ===" -ForegroundColor Cyan

# 1. Cập nhật số phiên bản trong AssemblyInfo.cs, ICTCKey.iss, README.md
$asm = [IO.File]::ReadAllText('src\AssemblyInfo.cs')
$asm = [regex]::Replace($asm, 'AssemblyVersion\("[^"]+"\)', "AssemblyVersion(`"$Version.0`")")
$asm = [regex]::Replace($asm, 'AssemblyFileVersion\("[^"]+"\)', "AssemblyFileVersion(`"$Version.0`")")
[IO.File]::WriteAllText('src\AssemblyInfo.cs', $asm, $utf8Bom)

$iss = [IO.File]::ReadAllText('installer\ICTCKey.iss')
$iss = [regex]::Replace($iss, '#define AppVersion "[^"]+"', "#define AppVersion `"$Version`"")
[IO.File]::WriteAllText('installer\ICTCKey.iss', $iss, $utf8Bom)

$shortVer = ($Version -split '\.')[0..1] -join '.'
$readme = [IO.File]::ReadAllText('README.md')
$readme = [regex]::Replace($readme, '# ICTC Key \d+\.\d+', "# ICTC Key $shortVer")
$readme = [regex]::Replace($readme, 'ICTCKey-Setup-\d+\.\d+\.\d+\.exe', "ICTCKey-Setup-$Version.exe")
$readme = [regex]::Replace($readme, 'ICTCKey-\d+\.\d+\.\d+-Portable\.zip', "ICTCKey-$Version-Portable.zip")
[IO.File]::WriteAllText('README.md', $readme, $utf8Bom)

# 2. Biên dịch ứng dụng bằng csc.exe (.NET Framework 4.8)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) { throw 'Cần .NET Framework 4.8 trên Windows.' }
$stage = Join-Path ([IO.Path]::GetTempPath()) ("ictc-rel-$Version")
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

$exe = Join-Path $stage 'ICTCKey.exe'
$sources = (Get-ChildItem -Path 'src' -Filter '*.cs').FullName
& $csc /nologo /warn:1 /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
    "/out:$exe" "/win32manifest:src\app.manifest" "/win32icon:assets\ictc-key.ico" `
    "/resource:assets\ictc-key.ico,ICTCKey.Icon" $sources
if ($LASTEXITCODE -ne 0) { throw 'Biên dịch ICTC Key thất bại.' }
Copy-Item 'src\runtime.config' "$exe.config" -Force

# 3. Kiểm tra khởi chạy giao diện
$pr = Start-Process $exe -ArgumentList '--check-ui' -PassThru
$pr.WaitForExit(15000) | Out-Null
if ($pr.ExitCode -ne 0) { throw "Kiểm tra giao diện --check-ui thất bại (mã $($pr.ExitCode))." }

# 4. Tạo bản Portable ZIP
New-Item -ItemType Directory -Force 'dist' | Out-Null
$zipDir = Join-Path $stage 'portable'
New-Item -ItemType Directory -Force (Join-Path $zipDir 'Mau') | Out-Null
Copy-Item $exe (Join-Path $zipDir 'ICTCKey.exe') -Force
Copy-Item "$exe.config" (Join-Path $zipDir 'ICTCKey.exe.config') -Force
Copy-Item 'examples\danh-muc-ictc.json' (Join-Path $zipDir 'Mau\danh-muc-ictc.json') -Force
Copy-Item 'LICENSE' (Join-Path $zipDir 'LICENSE.txt') -Force
Copy-Item 'README.md' (Join-Path $zipDir 'README.md') -Force
$zipPath = "dist\ICTCKey-$Version-Portable.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path "$zipDir\*" -DestinationPath $zipPath -CompressionLevel Optimal

# 5. Tạo bộ cài Inno Setup (nếu có ISCC.exe)
$iscc = @(
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    (Join-Path ([IO.Path]::GetTempPath()) 'ICTCKey-InnoSetup-7.1.1\compiler\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1

$setupPath = "dist\ICTCKey-Setup-$Version.exe"
try {
    Copy-Item $exe 'dist\ICTCKey.exe' -Force -ErrorAction Stop
    Copy-Item "$exe.config" 'dist\ICTCKey.exe.config' -Force
} catch {
    Write-Warning 'dist\ICTCKey.exe đang chạy nền — vẫn tạo bộ cài từ bản biên dịch mới.'
}
if ($iscc) {
    $issTmp = Join-Path $stage 'ICTCKey.iss'
    $issBody = [IO.File]::ReadAllText('installer\ICTCKey.iss') `
        .Replace('..\dist\ICTCKey.exe', $exe) `
        .Replace('..\dist\ICTCKey.exe.config', "$exe.config") `
        .Replace('..\assets\ictc-key.ico', (Resolve-Path 'assets\ictc-key.ico').Path) `
        .Replace('..\examples\danh-muc-ictc.json', (Resolve-Path 'examples\danh-muc-ictc.json').Path) `
        .Replace('..\dist', (Resolve-Path 'dist').Path)
    [IO.File]::WriteAllText($issTmp, $issBody, $utf8Bom)
    & $iscc /Qp $issTmp
    if ($LASTEXITCODE -ne 0) { throw 'Biên dịch bộ cài Inno Setup thất bại.' }
} else {
    Write-Warning 'Không tìm thấy ISCC.exe — chỉ tạo bản Portable ZIP.'
}

# 6. Đẩy Git + tạo GitHub Release để ứng dụng tự phát hiện cập nhật
if (!$SkipGit) {
    git add src\AssemblyInfo.cs installer\ICTCKey.iss README.md
    git commit -m "chore: release v$Version"
    git tag "v$Version"
    git push origin HEAD --tags
    $assets = @($zipPath)
    if (Test-Path $setupPath) { $assets = @($setupPath, $zipPath) }
    gh release create "v$Version" @assets --title "ICTC Key v$Version" --notes $Notes
    if ($LASTEXITCODE -ne 0) { throw 'Tạo GitHub Release thất bại.' }
    Write-Host "Đã phát hành thành công v$Version lên GitHub!" -ForegroundColor Green
}
