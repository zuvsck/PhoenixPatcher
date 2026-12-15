#Requires -Version 5.1
<#
.SYNOPSIS
    Cuts a GitHub release: builds the packages, tags the commit and uploads the
    two zips.

.DESCRIPTION
    Produces and uploads, for version <app> :

        PhoenixPatcher.<app>.zip        full bundle: exe + 7zr + Data-<payload>.7z
        PhoenixPatcher.<app>-exe.zip    updater: exe + 7zr only

    The release tag is v<app>. The working tree must be clean, so the tag always
    points at a commit that contains exactly the source the binary was built
    from. The version in the csproj and the version stamped into the exe are
    compared before anything is uploaded.

    Run it from anywhere:

        powershell -ExecutionPolicy Bypass -File tools\release.ps1

    or with an explicit version and payload:

        powershell -ExecutionPolicy Bypass -File tools\release.ps1 -Version 0.2 -Payload "C:\...\phoenix-2.0.101700"

.PARAMETER Version
    Release version, without the leading v. Defaults to the csproj <Version>.

.PARAMETER Payload
    Phoenix build folder or Data-*.7z to package. Defaults to the newest stable
    build on this machine.

.PARAMETER Notes
    Release notes. Defaults to the commit subjects since the previous tag.

.PARAMETER Draft
    Create the release as a draft instead of publishing it.

.PARAMETER SkipBuild
    Reuse whatever is already in dist\ (still verifies the exe version).

.PARAMETER AllowDirty
    Skip the clean-tree check. The tag then may not match the binary.
#>
param(
    [string]$Version,
    [string]$Payload,
    [string]$Notes,
    [switch]$Draft,
    [switch]$SkipBuild,
    [switch]$AllowDirty
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
Push-Location $root
try {
    $gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
    if (-not $gh -and (Test-Path "C:\Program Files\GitHub CLI\gh.exe")) {
        $gh = "C:\Program Files\GitHub CLI\gh.exe"
    }
    if (-not $gh) { throw "GitHub CLI not found. Install it: winget install GitHub.cli" }

    & $gh auth status 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "gh is not authenticated. Run: gh auth login" }

    $project = Join-Path $root "src\PhoenixPatcher\PhoenixPatcher.csproj"
    if (-not $Version) {
        [xml]$proj = Get-Content $project
        $Version = ($proj.Project.PropertyGroup | ForEach-Object { $_.Version } |
            Where-Object { $_ } | Select-Object -First 1)
    }
    if (-not $Version) { throw "no version: set <Version> in the csproj or pass -Version" }
    $Version = $Version.Trim()
    $tag = "v$Version"

    if (-not $AllowDirty) {
        $dirty = git status --porcelain
        if ($dirty) { throw "working tree is dirty; commit first`n$dirty" }
    }

    git rev-parse -q --verify "refs/tags/$tag" 2>&1 | Out-Null
    if ($LASTEXITCODE -eq 0) { throw "tag $tag already exists locally" }
    $remote = git ls-remote --tags origin "refs/tags/$tag" 2>&1
    if ($remote) { throw "tag $tag already exists on origin" }

    # gh creates the tag on the remote commit, so the commit being released has
    # to be the one already on the origin. A local-only commit would publish a
    # tag pointing at code nobody can see.
    $branch = git rev-parse --abbrev-ref HEAD
    git fetch origin --quiet 2>&1 | Out-Null
    $localHead = (git rev-parse HEAD).Trim()
    $remoteHead = (git rev-parse "origin/$branch" 2>$null)
    if (-not $remoteHead -or $localHead -ne $remoteHead.Trim()) {
        throw "$branch is not pushed; run: git push origin $branch"
    }

    if (-not $SkipBuild) {
        $distArgs = @{ Version = $Version }
        if ($Payload) { $distArgs.Payload = $Payload }
        & (Join-Path $root "tools\make-dist.ps1") @distArgs
        if (-not $?) { throw "make-dist failed" }
    }

    & (Join-Path $root "tools\make-dist.ps1") -Version $Version -ExeOnly

    $full = Join-Path $root ("dist\PhoenixPatcher.{0}.zip" -f $Version)
    $small = Join-Path $root ("dist\PhoenixPatcher.{0}-exe.zip" -f $Version)
    foreach ($asset in @($full, $small)) {
        if (-not (Test-Path $asset)) { throw "missing asset: $asset" }
    }
    $archives = @(Get-ChildItem (Join-Path $root "dist") -File -Filter "Data-*.7z")
    if ($archives.Count -ne 1) {
        throw "dist\ must hold exactly one Data-*.7z (found $($archives.Count)); run make-dist.ps1 first"
    }

    # The binary must be the version being released, or the tag would name a
    # build nobody can identify from the file itself.
    $stamped = (Get-Item (Join-Path $root "dist\PhoenixPatcher.exe")).VersionInfo.FileVersion
    if (-not $stamped.StartsWith("$Version.")) {
        throw "dist\PhoenixPatcher.exe reports $stamped, expected $Version.x"
    }

    if (-not $Notes) {
        $previous = git describe --tags --abbrev=0 2>$null
        $range = if ($previous) { "$previous..HEAD" } else { "HEAD" }
        $subjects = git log --pretty=format:"- %s" $range
        $payloadName = $archives[0].Name
        $Notes = @"
## Phoenix Patcher $Version

$subjects

### Assets

| file | contents |
|---|---|
| ``PhoenixPatcher.$Version.zip`` | patcher + 7zr + ``$payloadName`` — extract and run |
| ``PhoenixPatcher.$Version-exe.zip`` | patcher + 7zr, for updating an existing bundle |
"@
    }

    # gh hands arguments to the Windows command line, where a quote inside the
    # notes splits the argument and the tail is read as a file name. A notes
    # file is the only reliable path for multi-line text.
    $notesFile = Join-Path ([System.IO.Path]::GetTempPath()) ("phoenix-notes-" + [System.Guid]::NewGuid().ToString("n") + ".md")
    [System.IO.File]::WriteAllText($notesFile, $Notes, (New-Object System.Text.UTF8Encoding($false)))

    $target = git rev-parse --abbrev-ref HEAD
    $createArgs = @("release", "create", $tag, $full, $small,
        "--target", $target,
        "--title", "Phoenix Patcher $Version",
        "--notes-file", $notesFile)
    if ($Draft) { $createArgs += "--draft" }

    try {
        & $gh @createArgs
        if ($LASTEXITCODE -ne 0) { throw "gh release create failed ($LASTEXITCODE)" }
    }
    finally {
        Remove-Item $notesFile -Force -ErrorAction SilentlyContinue
    }

    $url = & $gh release view $tag --json url --jq ".url"
    Write-Host ""
    Write-Host ("released {0}  {1}" -f $tag, $url) -ForegroundColor Green
}
finally {
    Pop-Location
}
