# Builds the DriveSync installer.
#
# Publishes the application for 64-bit Windows with the .NET runtime included, so the computer
# it is installed on needs nothing else, then compiles DriveSync.iss with the version from
# DriveSync.csproj. The installer is written to ..\release.
#
# Usage, from anywhere:  powershell -ExecutionPolicy Bypass -File Installer\build-installer.ps1

param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'DriveSync.csproj'
$release = Join-Path $root 'release'

# The version is set in one place, the project.
[xml]$xml = Get-Content -LiteralPath $project -Raw -Encoding UTF8
$version = $xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $version) {
    throw 'DriveSync.csproj has no <Version>.'
}

$iscc = @(
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $iscc) {
    throw 'Inno Setup 6 is not installed.'
}

# Nothing is deleted or written over. An installer of this version that is already there stays:
# raise the version in DriveSync.csproj, or move that installer away yourself, to build again.
$installer = Join-Path $release "DriveSync Setup $version.exe"
if (Test-Path -LiteralPath $installer) {
    throw "$installer already exists and is left as it is. Raise <Version> in DriveSync.csproj, or move that file away, then build again."
}

# A new, empty folder for each build, so nothing left from an earlier build ends up in the
# installer and no earlier build has to be removed.
$publish = Join-Path $root ('publish\' + $version + ' ' + (Get-Date -Format 'yyyy-MM-dd HHmmss'))
if (Test-Path -LiteralPath $publish) {
    throw "$publish already exists; wait a second and build again."
}
New-Item -ItemType Directory -Path $publish | Out-Null

Write-Host "Publishing DriveSync $version into $publish ..."

# Over IPv4: on this computer .NET's own connections to nuget.org fail over IPv6 ("the specified
# argument is invalid") while everything else connects, and publishing for one runtime has to
# fetch that runtime's packages. Harmless where IPv6 works.
$env:DOTNET_SYSTEM_NET_DISABLEIPV6 = '1'

& dotnet publish $project `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    '-p:SatelliteResourceLanguages=en' `
    -o $publish
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

Write-Host "Compiling the installer ..."

& $iscc "/DMyAppVersion=$version" "/DBuildPath=$publish" "/DOutputDirPath=$release" (Join-Path $PSScriptRoot 'DriveSync.iss')
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup failed with exit code $LASTEXITCODE."
}

Get-Item -LiteralPath $installer | Select-Object FullName, @{ Name = 'MB'; Expression = { [math]::Round($_.Length / 1MB, 1) } }
