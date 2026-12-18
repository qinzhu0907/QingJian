# Run from the repository on Windows. No QQ login or network is required.
[CmdletBinding()]
param()
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    & .\build.cmd
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
    & .\test.cmd
    if ($LASTEXITCODE -ne 0) { throw "Offline tests failed ($LASTEXITCODE)" }

    $exe = Get-Item -LiteralPath '.\QingJian.exe'
    $version = $exe.VersionInfo.ProductVersion
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Unexpected product version" }
    if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$version") {
        throw "Git tag does not match executable version"
    }
    $dist = Join-Path $root 'dist'
    New-Item -ItemType Directory -Force -Path $dist | Out-Null
    $name = "QingJian-v$version-win-x64.zip"
    $zip = Join-Path $dist $name
    $files = @($exe.FullName, (Join-Path $root 'GUIDE.txt'), (Join-Path $root 'CHANGELOG.md'))
    Compress-Archive -LiteralPath $files -DestinationPath $zip -CompressionLevel Optimal -Force
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
    $sumFile = Join-Path $dist 'SHA256SUMS.txt'
    [IO.File]::WriteAllText($sumFile, "$hash  $name" + [Environment]::NewLine, [Text.Encoding]::ASCII)
    Write-Host "Portable package: $zip"
    Write-Host "SHA256: $hash"
}
finally {
    Pop-Location
}
