#Requires -Version 5.1
<#
.SYNOPSIS
    Stages PhoenixPatcher.exe next to the 7z-packed Phoenix payload and writes
    the single archive that gets sent.

.DESCRIPTION
    Output in dist\ :

        PhoenixPatcher.exe
        7zr.exe                 unpacker for the payload archive
        Data-<version>.7z       password-protected payload
        PhoenixBundle.zip       the three above in one file to send

    The 7z carries the password compiled into the patcher, so the payload cannot
    be opened by hand. That is obfuscation: anyone who opens the patcher with a
    hex editor can recover it. It is also the smaller format — 676 MB of payload
    becomes 181 MB, against 268 MB for a plain zip.

    Send PhoenixBundle.zip (or the three loose files). Extracted side by side,
    the patcher finds Data-*.7z on its own and offers it as the build source.

.PARAMETER Payload
    Phoenix build to package. Defaults to the newest build in the stable channel.

.PARAMETER Out
    Staging directory. Everything is written here.
#>
param(
    [string]$Payload,
    [string]$Out = (Join-Path $PSScriptRoot "..\dist")
)

$ErrorActionPreference = "Stop"

# Kept in step with PayloadArchive.Password in Core\PayloadArchive.cs.
$Password = "Phx!2f8c1aQz#2026"

$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$project = Join-Path $root "src\PhoenixPatcher\PhoenixPatcher.csproj"
$exe = Join-Path $root "src\PhoenixPatcher\bin\Release\net48\PhoenixPatcher.exe"
$sevenZip = Join-Path $root "tools\7zr.exe"

if (-not (Test-Path $sevenZip)) { throw "7zr.exe not found: $sevenZip" }

if (-not $Payload) {
    $stable = Join-Path $env:LOCALAPPDATA "Discord"
    $candidate = Get-ChildItem $stable -Directory -Filter "phoenix-*" -ErrorAction SilentlyContinue |
        Where-Object { Test-Path (Join-Path $_.FullName "discord-packaging.json") } |
        Sort-Object Name -Descending |
        Select-Object -First 1
    if (-not $candidate) { throw "no Phoenix build found under $stable; pass -Payload" }
    $Payload = $candidate.FullName
}

if (-not (Test-Path (Join-Path $Payload "discord-packaging.json"))) {
    throw "not a Phoenix build (no discord-packaging.json): $Payload"
}

$pkg = Get-Content (Join-Path $Payload "discord-packaging.json") -Raw | ConvertFrom-Json
$payloadExe = Join-Path $Payload $pkg.runtime_executable
if (-not (Test-Path $payloadExe)) { throw "payload has no $($pkg.runtime_executable)" }
$version = (Get-Item $payloadExe).VersionInfo.FileVersion
if (-not $version) { throw "could not read the payload version" }

Write-Host "building..." -ForegroundColor Cyan
dotnet build $project -c Release -v minimal | Out-Null
if ($LASTEXITCODE -ne 0) { throw "build failed" }

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
New-Item -ItemType Directory -Path $Out | Out-Null

Write-Host "staging..." -ForegroundColor Cyan
Copy-Item $exe (Join-Path $Out "PhoenixPatcher.exe")
Copy-Item $sevenZip (Join-Path $Out "7zr.exe")

$archive = Join-Path $Out ("Data-{0}.7z" -f $version)

# The archive is built from inside the payload folder so entries are flat:
# unpacking it with -o<build dir> yields the build itself, not Data\ inside it.
# Header encryption (-mhe) hides the file names as well as the contents.
Write-Host "compressing (this takes a couple of minutes)..." -ForegroundColor Cyan
$watch = [System.Diagnostics.Stopwatch]::StartNew()
Push-Location $Payload
try {
    & $sevenZip a -t7z -m0=lzma2 -mx=9 -mmt=on -ms=on "-p$Password" -mhe=on $archive "*" |
        Select-Object -Last 3
    if ($LASTEXITCODE -ne 0) { throw "7zr failed ($LASTEXITCODE)" }
}
finally {
    Pop-Location
}
$watch.Stop()
$archiveMb = (Get-Item $archive).Length / 1MB
Write-Host ("{0}  {1:N0} MB  ({2:N0}s)" -f (Split-Path $archive -Leaf), $archiveMb, $watch.Elapsed.TotalSeconds) -ForegroundColor Green

# One file to send. Written outside dist\ so it cannot include itself, and
# stored uncompressed because the payload archive is already compressed.
$bundle = Join-Path $Out "PhoenixBundle.zip"
$tempZip = Join-Path ([System.IO.Path]::GetTempPath()) ("phoenix-bundle-" + [System.Guid]::NewGuid().ToString("n") + ".zip")
Write-Host "bundling..." -ForegroundColor Cyan
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $Out, $tempZip, [System.IO.Compression.CompressionLevel]::NoCompression, $false)
Move-Item $tempZip $bundle -Force

$bundleMb = (Get-Item $bundle).Length / 1MB
Write-Host ""
Get-ChildItem $Out | Select-Object Name, @{n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } |
    Format-Table -AutoSize | Out-String | Write-Host
Write-Host ("{0}  {1:N0} MB" -f $bundle, $bundleMb) -ForegroundColor Green
