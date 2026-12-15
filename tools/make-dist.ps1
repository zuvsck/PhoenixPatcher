#Requires -Version 5.1
<#
.SYNOPSIS
    Stages PhoenixPatcher.exe next to the 7z-packed Phoenix payload and writes
    the single archive that gets sent, or just the small updater zip.

.DESCRIPTION
    Full package, written to dist\ :

        PhoenixPatcher.exe
        7zr.exe                     unpacker for the payload archive
        Data-<payload>.7z           password-protected payload
        PhoenixPatcher.<app>.zip    the three above, flat, ready to send

    With -ExeOnly, only the small updater zip is written:

        PhoenixPatcher.<app>.zip    PhoenixPatcher.exe + 7zr.exe

    <app> is the <Version> in the csproj, so the archive name always matches the
    binary inside it. <payload> is the FileVersion of the Phoenix client.

    The 7z carries the password compiled into the patcher. That is obfuscation,
    not secrecy: anyone with a hex editor can recover it. The real gains are the
    size (676 MB of payload becomes ~182 MB) and a payload that a double click
    cannot open.

    An existing Data-<payload>.7z in the output folder is reused, so rebuilding
    after a code change takes seconds instead of six minutes. Pass -ForcePayload
    to compress again.

.PARAMETER Payload
    Phoenix build to package: a build folder, or an existing Data-*.7z.
    Defaults to the newest build under the stable channel.

.PARAMETER Out
    Staging directory. Defaults to dist\ at the repository root.

.PARAMETER Version
    Patcher version used in the archive name. Defaults to the csproj <Version>.

.PARAMETER ForcePayload
    Recompress the payload even when an archive for that version already exists.

.PARAMETER ExeOnly
    Write only the small updater zip (exe + 7zr), no payload, no full bundle.
#>
param(
    [string]$Payload,
    [string]$Out = (Join-Path $PSScriptRoot "..\dist"),
    [string]$Version,
    [switch]$ForcePayload,
    [switch]$ExeOnly
)

$ErrorActionPreference = "Stop"

# Kept in step with PayloadArchive.Password in Core\PayloadArchive.cs.
$Password = "Phx!2f8c1aQz#2026"

$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$project = Join-Path $root "src\PhoenixPatcher\PhoenixPatcher.csproj"
$exe = Join-Path $root "src\PhoenixPatcher\bin\Release\net48\PhoenixPatcher.exe"
$sevenZip = Join-Path $root "tools\7zr.exe"

# Default and caller-supplied paths are resolved to absolute, normalized form
# once. Comparing a "..\dist" path against a DirectoryInfo.FullName silently
# fails, and every path comparison below decides whether a file is deleted.
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
if ($Payload) { $Payload = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Payload) }

if (-not (Test-Path $sevenZip)) { throw "7zr.exe not found: $sevenZip" }

if (-not $Version) {
    [xml]$proj = Get-Content $project
    $Version = ($proj.Project.PropertyGroup | ForEach-Object { $_.Version } |
        Where-Object { $_ } | Select-Object -First 1)
    if (-not $Version) { throw "no <Version> in $project; pass -Version" }
}
$Version = $Version.Trim()

Write-Host "building..." -ForegroundColor Cyan
dotnet build $project -c Release -v minimal | Out-Null
if ($LASTEXITCODE -ne 0) { throw "build failed" }
if (-not (Test-Path $exe)) { throw "build produced no exe: $exe" }

New-Item -ItemType Directory -Force -Path $Out | Out-Null
Copy-Item $exe (Join-Path $Out "PhoenixPatcher.exe") -Force
Copy-Item $sevenZip (Join-Path $Out "7zr.exe") -Force

if ($ExeOnly) {
    $small = Join-Path $Out ("PhoenixPatcher.{0}-exe.zip" -f $Version)
    $tempSmall = Join-Path ([System.IO.Path]::GetTempPath()) ("phoenix-exe-" + [System.Guid]::NewGuid().ToString("n") + ".zip")
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $staging = Join-Path ([System.IO.Path]::GetTempPath()) ("phoenix-exe-" + [System.Guid]::NewGuid().ToString("n"))
    New-Item -ItemType Directory -Path $staging | Out-Null
    Copy-Item $exe (Join-Path $staging "PhoenixPatcher.exe")
    Copy-Item $sevenZip (Join-Path $staging "7zr.exe")
    [System.IO.Compression.ZipFile]::CreateFromDirectory($staging, $tempSmall, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Remove-Item $staging -Recurse -Force
    Move-Item $tempSmall $small -Force
    Write-Host ("{0}  {1:N0} KB" -f (Split-Path $small -Leaf), ((Get-Item $small).Length / 1KB)) -ForegroundColor Green
    return
}

$archive = $null

if ($Payload -and $Payload -like "*.7z") {
    if (-not (Test-Path $Payload)) { throw "payload archive not found: $Payload" }
    $match = [regex]::Match((Split-Path $Payload -Leaf), '^Data-(?<v>.+)\.7z$')
    if (-not $match.Success) { throw "payload archive must be named Data-<version>.7z: $Payload" }
    $payloadVersion = $match.Groups['v'].Value
    $archive = Join-Path $Out ("Data-{0}.7z" -f $payloadVersion)
    $sameFile = (Test-Path $archive) -and
        ([System.IO.Path]::GetFullPath($Payload) -eq [System.IO.Path]::GetFullPath($archive))
    if ((-not (Test-Path $archive) -or $ForcePayload) -and -not $sameFile) {
        Copy-Item $Payload $archive -Force
        Write-Host ("payload copied: Data-{0}.7z" -f $payloadVersion) -ForegroundColor Green
    }
}
else {
    if (-not $Payload) {
        $stable = Join-Path $env:LOCALAPPDATA "Discord"
        $candidate = Get-ChildItem $stable -Directory -Filter "phoenix-*" -ErrorAction SilentlyContinue |
            Where-Object { Test-Path (Join-Path $_.FullName "discord-packaging.json") } |
            Sort-Object Name -Descending |
            Select-Object -First 1
        if (-not $candidate) {
            throw "no Phoenix build found under $stable. Pass -Payload <build folder> or -Payload <Data-*.7z>; on a machine with no Phoenix access, use -ExeOnly."
        }
        $Payload = $candidate.FullName
    }

    if (-not (Test-Path (Join-Path $Payload "discord-packaging.json"))) {
        throw "not a Phoenix build (no discord-packaging.json): $Payload"
    }

    $pkg = Get-Content (Join-Path $Payload "discord-packaging.json") -Raw | ConvertFrom-Json
    $payloadExe = Join-Path $Payload $pkg.runtime_executable
    if (-not (Test-Path $payloadExe)) { throw "payload has no $($pkg.runtime_executable)" }
    $payloadVersion = (Get-Item $payloadExe).VersionInfo.FileVersion
    if (-not $payloadVersion) { throw "could not read the payload version" }
    $payloadVersion = $payloadVersion.Trim()

    $archive = Join-Path $Out ("Data-{0}.7z" -f $payloadVersion)

    if ((Test-Path $archive) -and -not $ForcePayload) {
        Write-Host ("reusing Data-{0}.7z (pass -ForcePayload to recompress)" -f $payloadVersion) -ForegroundColor DarkGray
    }
    else {
        # The archive is built from inside the payload folder so entries are
        # flat: unpacking it with -o<build dir> yields the build itself, not
        # Data\ inside it. Header encryption hides the file names too.
        Write-Host "compressing (this takes a few minutes)..." -ForegroundColor Cyan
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
        Write-Host ("{0}  {1:N0} MB  ({2:N0}s)" -f (Split-Path $archive -Leaf), ((Get-Item $archive).Length / 1MB), $watch.Elapsed.TotalSeconds) -ForegroundColor Green
    }
}

# One payload version per dist: a stale archive would show up in the picker as a
# second bundled build.
Get-ChildItem $Out -File -Filter "Data-*.7z" -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -ne $archive } |
    Remove-Item -Force

# One file to send. Written outside dist\ so it cannot include itself, and
# stored uncompressed because the payload archive is already compressed.
# Old bundles go first: they would be picked up by the directory scan below and
# land inside the new zip.
Get-ChildItem $Out -File -Filter "*.zip" -ErrorAction SilentlyContinue | Remove-Item -Force

$bundle = Join-Path $Out ("PhoenixPatcher.{0}.zip" -f $Version)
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
