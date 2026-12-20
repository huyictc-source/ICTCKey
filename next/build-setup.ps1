param(
    [string]$CompilerPath,
    [string]$Version
)

$ErrorActionPreference = 'Stop'
if (!$CompilerPath) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        (Join-Path ([IO.Path]::GetTempPath()) 'ICTCKey-InnoSetup-7.1.1\compiler\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )
    if (${env:ProgramFiles(x86)}) {
        $candidates += Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe'
        $candidates += Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    }
    $CompilerPath = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'Không tìm thấy ISCC.exe của Inno Setup. Truyền đường dẫn qua -CompilerPath.'
}

# Ưu tiên -Version; nếu không có thì lấy từ tag git gần nhất (bỏ chữ v đầu).
if (!$Version) {
    $tag = git -C (Join-Path $PSScriptRoot '..') describe --tags --abbrev=0 2>$null
    if ($tag) { $Version = $tag.TrimStart('v') }
}
$versionDefine = ''
if ($Version) { $versionDefine = "/DAppVersion=$Version" }

& (Join-Path $PSScriptRoot 'build.ps1') | Out-Host
& $CompilerPath /Qp $versionDefine "/DAppBuildDir=$(Join-Path $PSScriptRoot 'dist')" (Join-Path $PSScriptRoot 'installer\ICTCKeyCpp.iss')
if ($LASTEXITCODE -ne 0) { throw 'Biên dịch bộ cài thất bại.' }
