param(
    [string]$Version = "",
    [string]$Destination = "",
    [string]$SourceRoot = "",
    [string]$Portable2026 = "",
    [switch]$SkipSource,
    [switch]$SkipPortables
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$defaultRepo = Split-Path -Parent $scriptDir

if (-not $SourceRoot) { $SourceRoot = $defaultRepo }
if (-not $Version) {
    $versionFile = Join-Path $SourceRoot "VERSION"
    if (Test-Path -LiteralPath $versionFile) {
        $Version = (Get-Content -LiteralPath $versionFile -Raw).Trim()
    } else {
        $Version = "unknown"
    }
}
if (-not $Destination) { $Destination = Join-Path (Split-Path -Parent $SourceRoot) "backups" }
if (-not $Portable2026) { $Portable2026 = "C:\BF-Portable2026\BF-Portable-Launcher" }

$date = Get-Date -Format "yyyyMMdd"

function Get-UniqueTarget {
    param([string]$BaseName)
    $target = Join-Path $Destination $BaseName
    $n = 2
    while (Test-Path -LiteralPath $target) {
        $target = Join-Path $Destination ($BaseName + "-" + $n)
        $n++
    }
    return $target
}

function Copy-Tree {
    param([string]$Source, [string]$Target, [string[]]$ExcludeDirs)
    if (-not (Test-Path -LiteralPath $Source)) { throw ("Source not found: " + $Source) }
    New-Item -ItemType Directory -Path $Target -Force | Out-Null
    $rcArgs = @($Source, $Target, "/E", "/NFL", "/NDL", "/NJH", "/NJS", "/NP", "/R:1", "/W:1")
    if ($ExcludeDirs -and $ExcludeDirs.Count -gt 0) {
        $rcArgs += "/XD"
        $rcArgs += $ExcludeDirs
    }
    & robocopy @rcArgs | Out-Null
    $rc = $LASTEXITCODE
    $global:LASTEXITCODE = 0
    if ($rc -ge 8) { throw ("robocopy failed (" + $rc + "): " + $Source + " -> " + $Target) }
}

function Get-DirStats {
    param([string]$Path)
    $files = @(Get-ChildItem -LiteralPath $Path -Recurse -File -Force -ErrorAction SilentlyContinue)
    $sum = 0
    if ($files.Count -gt 0) {
        $sum = ($files | Measure-Object -Property Length -Sum).Sum
        if (-not $sum) { $sum = 0 }
    }
    return [pscustomobject]@{
        Files = $files.Count
        MB    = [math]::Round($sum / 1MB, 1)
    }
}

if (-not (Test-Path -LiteralPath $Destination)) {
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
}

$results = @()

if (-not $SkipSource) {
    $target = Get-UniqueTarget ("BF-Launcher-src-" + $date + "-" + $Version)
    Copy-Tree -Source $SourceRoot -Target $target -ExcludeDirs @("bin", "obj", ".git", ".vs", ".office-verify")
    $stats = Get-DirStats -Path $target
    $results += [pscustomobject]@{ Name = (Split-Path -Leaf $target); Files = $stats.Files; MB = $stats.MB }
}

if (-not $SkipPortables) {
    $portables = @(
        @("BF-Portable-Launcher-2026", $Portable2026)
    )
    foreach ($p in $portables) {
        $src = $p[1]
        if (-not (Test-Path -LiteralPath $src)) {
            Write-Warning ("Portable folder not found, skipped: " + $src)
            continue
        }
        $target = Get-UniqueTarget ($p[0] + "-" + $date + "-" + $Version)
        Copy-Tree -Source $src -Target $target -ExcludeDirs @()
        $stats = Get-DirStats -Path $target
        $results += [pscustomobject]@{ Name = (Split-Path -Leaf $target); Files = $stats.Files; MB = $stats.MB }
    }
}

if ($results.Count -eq 0) {
    Write-Warning "Nothing was backed up."
    exit 1
}

Write-Host ("Backups for version " + $Version + " -> " + $Destination)
foreach ($r in $results) {
    Write-Host ("  " + $r.Name + "  files=" + $r.Files + "  size=" + $r.MB + " MB")
}
exit 0
