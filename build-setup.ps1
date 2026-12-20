param(
    [string]$CompilerPath,
    [string]$Version
)

$ErrorActionPreference = 'Stop'
if (!$CompilerPath) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $CompilerPath = $command.Source }
}
if (!$CompilerPath) {
    $candidates = @(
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
    throw 'Cần Inno Setup 7. Truyền đường dẫn ISCC.exe qua -CompilerPath nếu cần.'
}

# Ưu tiên -Version; nếu không có thì lấy từ tag git gần nhất (bỏ chữ v đầu).
if (!$Version) {
    $tag = git -C $PSScriptRoot describe --tags --abbrev=0 2>$null
    if ($tag) { $Version = $tag.TrimStart('v') }
}
$versionDefine = ''
if ($Version) { $versionDefine = "/DAppVersion=$Version" }

$stage = Join-Path ([IO.Path]::GetTempPath()) ('ICTCKey.SetupBuild.' + [Guid]::NewGuid().ToString('N'))
try {
    & (Join-Path $PSScriptRoot 'build.ps1') -OutputPath $stage | Out-Host
    & $CompilerPath /Qp $versionDefine "/DAppBuildDir=$stage" (Join-Path $PSScriptRoot 'installer\ICTCKey.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Biên dịch bộ cài ICTC Key thất bại.' }
} finally {
    foreach ($name in 'ICTCKey.exe', 'ICTCKey.exe.config') {
        $file = Join-Path $stage $name
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage }
}
