<#
.SYNOPSIS
    Applies a Phoenix build to an existing Discord installation and switches the
    launcher to the phoenix distribution.

.DESCRIPTION
    Copies a Phoenix build folder into the target install, renames the channel-
    branded files, rewrites discord-packaging.json, sets the install-state
    pointer and the launcher settings, then starts the launcher.

    No signed file is modified: the executables are copied byte-for-byte and
    keep their Discord Authenticode signature. Only unsigned data files are
    written (two TOML pointers and one JSON manifest).

.PARAMETER Channel
    canary | ptb | stable | development

.PARAMETER InstallRoot
    Overrides the derived install root.

.PARAMETER Payload
    Folder holding the Phoenix build (must contain discord-packaging.json).

.PARAMETER Revert
    Restores the previous distribution and removes the pointer.

.PARAMETER NoLaunch
    Applies the patch without starting Discord.

.PARAMETER DryRun
    Prints the plan and touches nothing.

.EXAMPLE
    .\apply-phoenix.ps1 -Channel canary -Payload 'D:\payload\phoenix-2.0.101497'
#>
[CmdletBinding()]
param(
    [ValidateSet('canary', 'ptb', 'stable', 'development')]
    [string]$Channel = 'canary',

    [string]$InstallRoot,

    [string]$Payload,

    [switch]$Revert,

    [switch]$NoLaunch,

    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Channel table: how Discord names itself in each ring. The folder under
# %LOCALAPPDATA% and the launcher executable are the only per-channel difference
# in an otherwise identical distribution.
$Channels = @{
    stable      = @{ Folder = 'Discord';            Exe = 'Discord.exe';            Product = 'Discord';            Token = 'stable' }
    ptb         = @{ Folder = 'DiscordPTB';         Exe = 'DiscordPTB.exe';         Product = 'Discord PTB';        Token = 'ptb' }
    canary      = @{ Folder = 'DiscordCanary';      Exe = 'DiscordCanary.exe';      Product = 'Discord Canary';     Token = 'canary' }
    development = @{ Folder = 'DiscordDevelopment'; Exe = 'DiscordDevelopment.exe'; Product = 'Discord Development'; Token = 'development' }
}

function Write-Step([string]$Message) { Write-Host "  $Message" }
function Write-Ok([string]$Message)   { Write-Host "  [ok] $Message" -ForegroundColor Green }
function Write-Warn2([string]$Message) { Write-Host "  [!]  $Message" -ForegroundColor Yellow }
function Fail([string]$Message) {
    Write-Host "  [x]  $Message" -ForegroundColor Red
    exit 1
}

# --- resolve target -------------------------------------------------------

$cfg = $Channels[$Channel]
if (-not $InstallRoot) {
    $InstallRoot = Join-Path $env:LOCALAPPDATA $cfg.Folder
}
$InstallRoot = [IO.Path]::GetFullPath($InstallRoot).TrimEnd('\')

Write-Host ""
Write-Host "Phoenix applier - channel=$Channel" -ForegroundColor Cyan
Write-Host "  root: $InstallRoot"

if (-not (Test-Path -LiteralPath $InstallRoot)) {
    Fail "install root does not exist"
}

$launcherPath = Join-Path $InstallRoot $cfg.Exe
$updaterPath = Join-Path $InstallRoot 'Update.exe'
$stateDir = Join-Path $InstallRoot 'install-state'
$settingsPath = Join-Path $InstallRoot 'launcher_settings.toml'

foreach ($p in @($launcherPath, $updaterPath, $stateDir)) {
    if (-not (Test-Path -LiteralPath $p)) { Fail "not a Discord install: missing $(Split-Path -Leaf $p)" }
}

# --- revert ---------------------------------------------------------------

$backupDir = Join-Path $InstallRoot 'phoenix-patch-backup'

if ($Revert) {
    if (-not (Test-Path -LiteralPath $backupDir)) { Fail "no backup at $backupDir; nothing to revert" }
    $manifestPath = Join-Path $backupDir 'manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) { Fail "backup manifest missing" }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json

    if (-not $DryRun) {
        Get-CimInstance Win32_Process |
            Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($InstallRoot + '\', [StringComparison]::OrdinalIgnoreCase) } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        Start-Sleep -Seconds 3

        if ($manifest.launcher_settings -and (Test-Path -LiteralPath (Join-Path $backupDir 'launcher_settings.toml'))) {
            Copy-Item (Join-Path $backupDir 'launcher_settings.toml') $settingsPath -Force
        } else {
            [IO.File]::WriteAllText($settingsPath, "distribution = `"app`"`n", [Text.UTF8Encoding]::new($false))
        }

        if (Test-Path -LiteralPath (Join-Path $backupDir 'phoenix.toml')) {
            Copy-Item (Join-Path $backupDir 'phoenix.toml') (Join-Path $stateDir 'phoenix.toml') -Force
        } elseif (Test-Path -LiteralPath (Join-Path $stateDir 'phoenix.toml')) {
            Remove-Item (Join-Path $stateDir 'phoenix.toml') -Force
        }
    }

    Write-Ok "reverted to distribution=app" 
    if (-not $NoLaunch -and -not $DryRun) { Start-Process -FilePath $launcherPath | Out-Null }
    exit 0
}

# --- validate payload -----------------------------------------------------

if (-not $Payload) { Fail "-Payload is required (folder containing discord-packaging.json)" }
if (-not (Test-Path -LiteralPath $Payload)) { Fail "payload folder does not exist: $Payload" }
$Payload = [IO.Path]::GetFullPath($Payload).TrimEnd('\')

$payloadManifest = Join-Path $Payload 'discord-packaging.json'
if (-not (Test-Path -LiteralPath $payloadManifest)) { Fail "payload has no discord-packaging.json" }

$pkg = Get-Content -LiteralPath $payloadManifest -Raw | ConvertFrom-Json
$sourceExe = $pkg.runtime_executable
if (-not $sourceExe) { Fail "payload manifest has no runtime_executable" }

$sourceExePath = Join-Path $Payload $sourceExe
if (-not (Test-Path -LiteralPath $sourceExePath)) { Fail "payload is missing $sourceExe" }

$version = (Get-Item -LiteralPath $sourceExePath).VersionInfo.FileVersion
if (-not $version) { Fail "cannot read FileVersion from $sourceExe" }
Write-Step "payload version: $version"

$sourceHelper = $null
$helpers = if ($pkg.PSObject.Properties['helpers']) { @($pkg.helpers) } else { @() }
foreach ($h in $helpers) {
    if ($h.path -like '*Crash Handler*') { $sourceHelper = $h.path }
}
if (-not $sourceHelper) { Write-Warn2 "payload has no crash-handler helper; continuing" }

$payloadSha = (Get-FileHash -LiteralPath $sourceExePath -Algorithm SHA256).Hash

# --- capability gate ------------------------------------------------------

# The launcher must know about the phoenix distribution. Older stubs predate the
# distribution switch and reject the setting with "invalid distribution" - a
# byte scan of the 677 KB stub answers this without running anything.
$launcherBytes = [IO.File]::ReadAllBytes($launcherPath)
$launcherText = [Text.Encoding]::ASCII.GetString($launcherBytes)
$hasPhoenix = $launcherText.Contains('phoenix')
$hasDistFlag = $launcherText.Contains('--distribution=')
if (-not ($hasPhoenix -and $hasDistFlag)) {
    Fail "launcher does not support the phoenix distribution (phoenix=$hasPhoenix distribution=$hasDistFlag); update Discord first"
}
Write-Ok "launcher supports distribution=phoenix"

# --- plan -----------------------------------------------------------------

$targetDir = Join-Path $InstallRoot ("phoenix-" + $version)
$targetExe = Join-Path $targetDir $cfg.Exe
$targetHelper = if ($sourceHelper) { Join-Path $targetDir ("$($cfg.Product) Helper (Crash Handler).exe") } else { $null }
$pointerPath = Join-Path $stateDir 'phoenix.toml'

Write-Host ""
Write-Host "Plan" -ForegroundColor Cyan
Write-Step "copy $(Split-Path -Leaf $Payload) -> $targetDir"
Write-Step "rename $sourceExe -> $($cfg.Exe)"
if ($sourceHelper) { Write-Step "rename $sourceHelper -> $($cfg.Product) Helper (Crash Handler).exe" }
Write-Step "rewrite discord-packaging.json (channel=$($cfg.Token))"
Write-Step "install-state/phoenix.toml -> next = `"$version`""
Write-Step "launcher_settings.toml -> distribution = `"phoenix`""

if ($DryRun) { Write-Host ""; Write-Ok "dry run - nothing changed"; exit 0 }

# --- stop the running client ---------------------------------------------

$running = @(Get-CimInstance Win32_Process |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($InstallRoot + '\', [StringComparison]::OrdinalIgnoreCase) })

if ($running) {
    Write-Step "closing $($running.Count) process(es)"
    $running | ForEach-Object { Stop-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }
    $deadline = (Get-Date).AddSeconds(8)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 400
        $alive = Get-CimInstance Win32_Process |
            Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($InstallRoot + '\', [StringComparison]::OrdinalIgnoreCase) }
        if (-not $alive) { break }
    }
    Get-CimInstance Win32_Process |
        Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($InstallRoot + '\', [StringComparison]::OrdinalIgnoreCase) } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 2
}

# --- backup ---------------------------------------------------------------

if (-not (Test-Path -LiteralPath $backupDir)) { New-Item -ItemType Directory -Path $backupDir | Out-Null }

$hadSettings = Test-Path -LiteralPath $settingsPath
if ($hadSettings) { Copy-Item -LiteralPath $settingsPath -Destination (Join-Path $backupDir 'launcher_settings.toml') -Force }

$hadPointer = Test-Path -LiteralPath $pointerPath
if ($hadPointer) { Copy-Item -LiteralPath $pointerPath -Destination (Join-Path $backupDir 'phoenix.toml') -Force }

$manifest = [ordered]@{
    channel         = $cfg.Token
    phoenix_version = $version
    payload_sha256  = $payloadSha
    payload_source  = $Payload
    applied_at      = (Get-Date).ToString('o')
    launcher_settings = $hadSettings
    phoenix_toml      = $hadPointer
}
[IO.File]::WriteAllText((Join-Path $backupDir 'manifest.json'), ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
Write-Ok "backup written to $backupDir"

# --- copy payload ---------------------------------------------------------

if (Test-Path -LiteralPath $targetDir) {
    Write-Step "target already exists; reusing (delete it to force a fresh copy)"
} else {
    Write-Step "copying payload (this is the slow part)"
    $rc = Start-Process -FilePath 'robocopy.exe' -ArgumentList @("`"$Payload`"", "`"$targetDir`"", '/E', '/NFL', '/NDL', '/NJH', '/NJS', '/NP', '/R:2', '/W:1') -Wait -PassThru -NoNewWindow
    if ($rc.ExitCode -ge 8) { Fail "robocopy failed with $($rc.ExitCode)" }
}

Write-Ok "payload in place: $targetDir"

# --- rename for the target channel ---------------------------------------

$copiedExe = Join-Path $targetDir $sourceExe
if ($copiedExe -ne $targetExe -and (Test-Path -LiteralPath $copiedExe)) {
    if (Test-Path -LiteralPath $targetExe) { Remove-Item -LiteralPath $targetExe -Force }
    Rename-Item -LiteralPath $copiedExe -NewName $cfg.Exe
}

if ($sourceHelper) {
    $copiedHelper = Join-Path $targetDir $sourceHelper
    if ((Test-Path -LiteralPath $copiedHelper) -and $copiedHelper -ne $targetHelper) {
        if (Test-Path -LiteralPath $targetHelper) { Remove-Item -LiteralPath $targetHelper -Force }
        Rename-Item -LiteralPath $copiedHelper -NewName (Split-Path -Leaf $targetHelper)
    }
}

# The signature check the updater performs at install time is on the file bytes,
# and the rename leaves those untouched.
$sig = Get-AuthenticodeSignature -LiteralPath $targetExe
if ($sig.Status -ne 'Valid') { Write-Warn2 "Authenticode on the copied exe reads $($sig.Status) - expected for an unsigned/edited payload" } else { Write-Ok "Authenticode valid on $($cfg.Exe)" }

# --- rewrite packaging manifest ------------------------------------------

$targetPkgPath = Join-Path $targetDir 'discord-packaging.json'
$pkg.channel = $cfg.Token
$pkg.runtime_executable = $cfg.Exe
foreach ($h in $pkg.helpers) {
    if ($h.path -like '*Crash Handler*') {
        $h.path = "$($cfg.Product) Helper (Crash Handler).exe"
        $h.version_resources.FileDescription = $h.path
        $h.version_resources.InternalName = $h.path
        $h.version_resources.OriginalFilename = $h.path
        $h.version_resources.ProductName = $cfg.Product
    } elseif ($h.version_resources) {
        $h.version_resources.ProductName = $cfg.Product
        if ($h.path -eq 'discord_media.exe') {
            $h.version_resources.FileDescription = "$($cfg.Product) Helper (Media Engine)"
        }
    }
}
[IO.File]::WriteAllText($targetPkgPath, ($pkg | ConvertTo-Json -Depth 10 -Compress), [Text.UTF8Encoding]::new($false))
Write-Ok "packaging manifest rewritten for $($cfg.Token)"

# --- write pointers -------------------------------------------------------

# LF endings and no BOM: the launcher parses these as TOML and the existing
# files on disk are LF-terminated.
[IO.File]::WriteAllText($pointerPath, "next = `"$version`"`n", [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($settingsPath, "distribution = `"phoenix`"`n", [Text.UTF8Encoding]::new($false))
Write-Ok "pointers written"

# --- start ----------------------------------------------------------------

if ($NoLaunch) {
    Write-Host ""
    Write-Ok "patched; launch skipped"
    exit 0
}

Write-Step "starting $($cfg.Exe)"
Start-Process -FilePath $launcherPath | Out-Null

$deadline = (Get-Date).AddSeconds(45)
$started = $null
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 750
    $started = Get-CimInstance Win32_Process |
        Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($targetDir + '\', [StringComparison]::OrdinalIgnoreCase) } |
        Select-Object -First 1
    if ($started) { break }
}

Write-Host ""
if ($started) {
    Write-Ok "running: $($started.Name) from $targetDir"
} else {
    Write-Warn2 "no process under $targetDir yet; check %LOCALAPPDATA%\<channel>-PhoenixData\logs\"
}
