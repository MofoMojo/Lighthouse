<#
.SYNOPSIS
    Cleans up old local dist\ release artifacts and old GitHub Releases, keeping the latest N versions.

.EXAMPLE
    .\cleanup-releases.ps1                 # Keeps latest 1 version locally (dist\) and on GitHub (with tags)
    .\cleanup-releases.ps1 -Keep 2         # Keeps latest 2 versions
    .\cleanup-releases.ps1 -WhatIf         # Preview what would be deleted without deleting anything
    .\cleanup-releases.ps1 -LocalOnly      # Only clean local dist\ files
    .\cleanup-releases.ps1 -GitHubOnly     # Only clean GitHub Releases
    .\cleanup-releases.ps1 -KeepTags       # Delete GitHub Releases but keep their git tags
#>
param(
    [ValidateRange(1, 50)]
    [int]$Keep = 1,

    [switch]$LocalOnly,
    [switch]$GitHubOnly,
    [switch]$KeepTags,
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'

function Parse-SemVerOrNull([string]$text) {
    if ($text -match 'v?(\d+\.\d+\.\d+(?:\.\d+)?)') {
        try { return [version]$Matches[1] } catch { return $null }
    }
    return $null
}

# 1. Clean local dist\ folder
if (-not $GitHubOnly) {
    $distDir = Join-Path $PSScriptRoot 'dist'
    if (Test-Path $distDir) {
        $items = Get-ChildItem -Path $distDir
        $versioned = $items | ForEach-Object {
            [pscustomobject]@{
                Item    = $_
                Version = Parse-SemVerOrNull $_.Name
            }
        } | Where-Object { $_.Version -ne $null }

        $keepVersions = $versioned |
            Select-Object -ExpandProperty Version -Unique |
            Sort-Object -Descending |
            Select-Object -First $Keep

        $toDeleteLocal = $versioned | Where-Object { $keepVersions -notcontains $_.Version }

        Write-Host "Local dist\ (keeping $($keepVersions -join ', ')):" -ForegroundColor Cyan
        if (-not $toDeleteLocal) {
            Write-Host "  Nothing to clean." -ForegroundColor DarkGray
        } else {
            foreach ($entry in $toDeleteLocal) {
                if ($WhatIf) {
                    Write-Host "  [WhatIf] Would remove $($entry.Item.Name)" -ForegroundColor Yellow
                } else {
                    Remove-Item -Path $entry.Item.FullName -Recurse -Force
                    Write-Host "  Removed $($entry.Item.Name)" -ForegroundColor Green
                }
            }
        }
    }
}

# 2. Clean GitHub Releases
if (-not $LocalOnly) {
    $gh = Get-Command gh -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
    if (-not $gh) {
        throw "GitHub CLI (gh) was not found. Install it via 'winget install GitHub.cli' or pass -LocalOnly."
    }

    $json = & $gh release list --limit 100 --json tagName,isLatest | ConvertFrom-Json
    $releases = $json | ForEach-Object {
        [pscustomobject]@{
            Tag      = $_.tagName
            IsLatest = $_.isLatest
            Version  = Parse-SemVerOrNull $_.tagName
        }
    }

    $sortedTags = $releases |
        Sort-Object -Property @{ Expression = { $_.Version }; Descending = $true }, @{ Expression = { $_.Tag }; Descending = $true }
    $tagsToKeep = $sortedTags | Select-Object -First $Keep -ExpandProperty Tag
    $toDeleteGh = $sortedTags | Where-Object { $tagsToKeep -notcontains $_.Tag }

    Write-Host "GitHub Releases (keeping $($tagsToKeep -join ', ')):" -ForegroundColor Cyan
    if (-not $toDeleteGh) {
        Write-Host "  Nothing to clean." -ForegroundColor DarkGray
    } else {
        foreach ($rel in $toDeleteGh) {
            if ($WhatIf) {
                $tagNote = if ($KeepTags) { "(keeping tag)" } else { "(+ tag)" }
                Write-Host "  [WhatIf] Would delete release $($rel.Tag) $tagNote" -ForegroundColor Yellow
            } else {
                $ghArgs = @('release', 'delete', $rel.Tag, '--yes')
                if (-not $KeepTags) { $ghArgs += '--cleanup-tag' }
                & $gh @ghArgs | Out-Host
                if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
                Write-Host "  Deleted release $($rel.Tag)" -ForegroundColor Green
            }
        }
    }
}
