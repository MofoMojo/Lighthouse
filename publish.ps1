<#
.SYNOPSIS
    Builds, tests, and packages Lighthouse across all 3 deployment options with automatic versioning.

.EXAMPLE
    .\publish.ps1                                        # 1. Portable self-contained .exe (default)
    .\publish.ps1 -DeployType Portable                   # 1. Portable self-contained .exe
    .\publish.ps1 -DeployType Slim                       # 2. Small framework-dependent .exe
    .\publish.ps1 -DeployType Installer                  # 3. Windows Setup.exe (Inno Setup)
    .\publish.ps1 -DeployType All                        # Builds Portable + Slim + Installer
    .\publish.ps1 -DeployType All -GitHubRelease         # Builds All, commits & pushes Release v<ver>, and creates GitHub Release
    .\publish.ps1 -DeployType Portable -GitHubRelease -Draft # Builds Portable, commits & pushes, creates Draft GitHub Release
    .\publish.ps1 -DeployType All -CommitAndPush         # Builds All, commits & pushes Release v<ver> (no GitHub Release)
    .\publish.ps1 -DeployType Portable -Bump Minor       # Auto-bump Minor (0.1.x -> 0.2.0)
    .\publish.ps1 -VersionMode GitHeight -Bump None      # Version from Git commit count
#>
param(
    [Alias('Target')]
    [ValidateSet('Portable', 'Slim', 'Installer', 'All')]
    [string]$DeployType = 'Portable',

    [ValidateSet('SemVer', 'DateTime', 'GitHeight')]
    [string]$VersionMode = 'SemVer',

    [ValidateSet('Patch', 'Minor', 'Major', 'None')]
    [string]$Bump = 'Patch',

    [switch]$SkipTests,
    [switch]$GitHubRelease,
    [switch]$CommitAndPush,
    [switch]$SkipGit,
    [switch]$Draft,
    [switch]$Prerelease,
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$slnPath = Join-Path $PSScriptRoot 'Lighthouse.sln'
$projPath = Join-Path $PSScriptRoot 'src\Lighthouse.App\Lighthouse.App.csproj'
$issPath = Join-Path $PSScriptRoot 'installer\Lighthouse.iss'
$changelogPath = Join-Path $PSScriptRoot 'CHANGELOG.md'

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1)
if (-not $dotnet) {
    $candidates = @(
        (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'),
        (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe')
    )
    $dotnet = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $dotnet) {
    throw "The .NET 8 SDK (dotnet.exe) was not found. Install it from https://dotnet.microsoft.com/download/dotnet/8.0 or via 'winget install Microsoft.DotNet.SDK.8'."
}
if (-not $env:DOTNET_ROOT) {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
}

# Read current <Version> from Lighthouse.App.csproj
[xml]$csproj = Get-Content -Path $projPath -Raw
$verNode = $csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $verNode) { $verNode = '0.1.0' }
$parts = $verNode.Split('.') | ForEach-Object { [int]$_ }
while ($parts.Count -lt 3) { $parts += 0 }
$major = $parts[0]; $minor = $parts[1]; $patch = $parts[2]

$fileVersion = ''
$displayVersion = ''

switch ($VersionMode) {
    'SemVer' {
        switch ($Bump) {
            'Major' { $major++; $minor = 0; $patch = 0 }
            'Minor' { $minor++; $patch = 0 }
            'Patch' { $patch++ }
            'None'  { }
        }
        $displayVersion = "$major.$minor.$patch"
        $fileVersion = "$major.$minor.$patch.0"

        if ($Bump -ne 'None') {
            $raw = Get-Content -Path $projPath -Raw
            if ($raw -match '<Version>[^<]+</Version>') {
                $raw = $raw -replace '<Version>[^<]+</Version>', "<Version>$displayVersion</Version>"
            }
            Set-Content -Path $projPath -Value $raw -NoNewline -Encoding UTF8
            Write-Host "Updated Lighthouse.App.csproj <Version> -> $displayVersion" -ForegroundColor Cyan

            # Automatically stamp CHANGELOG.md: promote ## [Unreleased] -> ## [<ver>] — <date>
            if (Test-Path $changelogPath) {
                $cl = (Get-Content -Path $changelogPath -Raw) -replace "`r`n", "`n"
                $todayStr = (Get-Date).ToString('yyyy-MM-dd')
                if ($cl -match '(?ms)^## \[Unreleased\]\n(.*?)(?=^## \[|\z)') {
                    $unreleasedBody = $Matches[1].Trim()
                    if (-not [string]::IsNullOrWhiteSpace($unreleasedBody)) {
                        $replacement = "## [Unreleased]`n`n## [$displayVersion] — $todayStr`n`n$unreleasedBody`n`n"
                        $cl = [regex]::Replace($cl, '(?ms)^## \[Unreleased\]\n.*?(?=^## \[|\z)', $replacement, 1)
                        Set-Content -Path $changelogPath -Value $cl -NoNewline -Encoding UTF8
                        Write-Host "Stamped CHANGELOG.md -> [$displayVersion] — $todayStr" -ForegroundColor Cyan
                    }
                }
            }
        }
    }
    'DateTime' {
        $now = Get-Date
        $yyDdd = [int]$now.ToString('yy') * 1000 + $now.DayOfYear
        $hhMm = [int]$now.ToString('HHmm')
        $displayVersion = "$major.$minor.$yyDdd.$hhMm"
        $fileVersion = $displayVersion
    }
    'GitHeight' {
        $commitCount = (git -C $PSScriptRoot rev-list --count HEAD 2>$null)
        if ($LASTEXITCODE -ne 0 -or -not $commitCount) {
            throw "GitHeight mode requires an initialized Git repository with at least one commit."
        }
        $height = [int]$commitCount.Trim()
        $displayVersion = "$major.$minor.$height"
        $fileVersion = "$major.$minor.$height.0"
    }
}

Write-Host "Publishing Lighthouse v$displayVersion (DeployType: $DeployType, VersionMode: $VersionMode)..." -ForegroundColor Green

if (-not $SkipTests) {
    & $dotnet test $slnPath -c Release --nologo -v minimal -p:EnableProjectDataOnBuild=false
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-DotNetPublish([bool]$isSlim) {
    $tag = if ($isSlim) { 'slim' } else { 'portable' }
    $outDir = Join-Path $PSScriptRoot "dist\Lighthouse-v$displayVersion-$tag"

    $publishArgs = @(
        'publish', $projPath,
        '-c', 'Release',
        '-r', $Runtime,
        '-p:PublishSingleFile=true',
        '-p:DebugType=none',
        '-p:EnableProjectDataOnBuild=false',
        "-p:Version=$displayVersion",
        "-p:AssemblyVersion=$fileVersion",
        "-p:FileVersion=$fileVersion",
        '-o', $outDir
    )

    if ($isSlim) {
        $publishArgs += @('--self-contained', 'false')
    } else {
        $publishArgs += @(
            '--self-contained', 'true',
            '-p:IncludeNativeLibrariesForSelfExtract=true',
            '-p:EnableCompressionInSingleFile=true'
        )
    }

    & $dotnet @publishArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    # Ensure external plugins drop-in folder exists alongside Lighthouse.exe
    New-Item -ItemType Directory -Path (Join-Path $outDir 'plugins') -Force | Out-Null

    $exePath = Join-Path $outDir 'Lighthouse.exe'
    $sizeMb = [Math]::Round((Get-Item $exePath).Length / 1MB, 2)
    Write-Host "  [$tag] $exePath ($sizeMb MB)" -ForegroundColor Green
}

function Invoke-InnoInstaller([string]$portableDir) {
    $isccCandidates = @(
        (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path $_) }

    $iscc = $isccCandidates | Select-Object -First 1
    if (-not $iscc) {
        Write-Host ""
        Write-Host "Inno Setup (ISCC.exe) was not found. Install it once with:" -ForegroundColor Yellow
        Write-Host "  winget install JRSoftware.InnoSetup" -ForegroundColor White
        Write-Host "Then re-run: .\publish.ps1 -DeployType Installer -Bump None" -ForegroundColor White
        return
    }

    $distRoot = Join-Path $PSScriptRoot 'dist'
    & $iscc "/DAppVersion=$displayVersion" "/DSourceDir=$portableDir" "/DOutputDir=$distRoot" $issPath | Out-Host
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $setupExe = Join-Path $distRoot "Lighthouse-v$displayVersion-Setup.exe"
    $sizeMb = [Math]::Round((Get-Item $setupExe).Length / 1MB, 2)
    Write-Host "  [installer] $setupExe ($sizeMb MB)" -ForegroundColor Green
}

$portableDir = Join-Path $PSScriptRoot "dist\Lighthouse-v$displayVersion-portable"
$slimDir = Join-Path $PSScriptRoot "dist\Lighthouse-v$displayVersion-slim"
$releaseAssets = New-Object System.Collections.Generic.List[string]

if ($DeployType -in @('Portable', 'Installer', 'All')) {
    Invoke-DotNetPublish -isSlim $false
}
if ($DeployType -in @('Slim', 'All')) {
    Invoke-DotNetPublish -isSlim $true
}
if ($DeployType -in @('Installer', 'All')) {
    Invoke-InnoInstaller -portableDir $portableDir
}

if (($CommitAndPush -or $GitHubRelease) -and -not $SkipGit) {
    Write-Host "Committing and pushing Release v$displayVersion..." -ForegroundColor Green
    & git -C $PSScriptRoot add -A
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $pending = & git -C $PSScriptRoot status --porcelain
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    if ($pending) {
        & git -C $PSScriptRoot commit -m "Release v$displayVersion"
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    } else {
        Write-Host "  No working tree changes to commit." -ForegroundColor DarkGray
    }

    & git -C $PSScriptRoot push
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if ($GitHubRelease) {
    $gh = Get-Command gh -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
    if (-not $gh) {
        throw "GitHub CLI (gh) was not found. Install it via 'winget install GitHub.cli' and run 'gh auth login'."
    }

    if ($DeployType -in @('Portable', 'All') -and (Test-Path $portableDir)) {
        $zipPath = Join-Path $PSScriptRoot "dist\Lighthouse-v$displayVersion-portable-$Runtime.zip"
        Compress-Archive -Path (Join-Path $portableDir '*') -DestinationPath $zipPath -Force
        $releaseAssets.Add($zipPath)
        Write-Host "  [zip] $zipPath" -ForegroundColor Cyan
    }
    if ($DeployType -in @('Slim', 'All') -and (Test-Path $slimDir)) {
        $zipPath = Join-Path $PSScriptRoot "dist\Lighthouse-v$displayVersion-slim-$Runtime.zip"
        Compress-Archive -Path (Join-Path $slimDir '*') -DestinationPath $zipPath -Force
        $releaseAssets.Add($zipPath)
        Write-Host "  [zip] $zipPath" -ForegroundColor Cyan
    }
    $setupExe = Join-Path $PSScriptRoot "dist\Lighthouse-v$displayVersion-Setup.exe"
    if ($DeployType -in @('Installer', 'All') -and (Test-Path $setupExe)) {
        $releaseAssets.Add($setupExe)
    }

    if ($releaseAssets.Count -eq 0) {
        throw "No release assets were produced to upload."
    }

    $tag = "v$displayVersion"
    Write-Host "Uploading $($releaseAssets.Count) asset(s) to GitHub Release $tag..." -ForegroundColor Green

    & $gh release view $tag 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) {
        & $gh release upload $tag @releaseAssets --clobber | Out-Host
    } else {
        # Extract this version's release notes directly from CHANGELOG.md when available;
        # otherwise build notes from commits since the previous tag, or fall back to the latest changelog section
        $notesFile = $null
        $sectionNotes = $null
        if (Test-Path $changelogPath) {
            $cl = (Get-Content -Path $changelogPath -Raw) -replace "`r`n", "`n"
            $escapedVer = [regex]::Escape($displayVersion)
            if ($cl -match "(?ms)^## \[$escapedVer\][^\n]*\n(.*?)(?=^## \[|\z)") {
                $candidate = $Matches[1].Trim()
                if (-not [string]::IsNullOrWhiteSpace($candidate)) {
                    $sectionNotes = $candidate
                }
            }

            if (-not $sectionNotes) {
                $prevTag = (& git -C $PSScriptRoot tag --sort=-v:refname 2>$null | Where-Object { $_ -ne $tag } | Select-Object -First 1)
                if ($prevTag) {
                    $commitBullets = (& git -C $PSScriptRoot log "$prevTag..HEAD" --pretty=format:"- %s" 2>$null) |
                        Where-Object { $_ -and $_ -notmatch '^- Release v\d' }
                    if ($commitBullets) {
                        $sectionNotes = "### Changes since $prevTag`n" + ($commitBullets -join "`n")
                    }
                }
            }

            if (-not $sectionNotes) {
                $matchesAll = [regex]::Matches($cl, '(?ms)^## \[(?!Unreleased\])([^\]]+)\][^\n]*\n(.*?)(?=^## \[|\z)')
                foreach ($m in $matchesAll) {
                    $body = $m.Groups[2].Value.Trim()
                    if (-not [string]::IsNullOrWhiteSpace($body)) {
                        $sectionNotes = $body
                        break
                    }
                }
            }
        }

        if (-not [string]::IsNullOrWhiteSpace($sectionNotes)) {
            $notesFile = Join-Path ([System.IO.Path]::GetTempPath()) "lighthouse-release-notes-$displayVersion.md"
            Set-Content -Path $notesFile -Value $sectionNotes -Encoding UTF8
        }

        try {
            $ghArgs = @('release', 'create', $tag) + $releaseAssets + @('--title', "Lighthouse $tag")
            if ($notesFile) {
                $ghArgs += @('--notes-file', $notesFile)
            } else {
                $ghArgs += '--generate-notes'
            }
            if ($Draft) { $ghArgs += '--draft' }
            if ($Prerelease) { $ghArgs += '--prerelease' }
            & $gh @ghArgs | Out-Host
        } finally {
            if ($notesFile -and (Test-Path $notesFile)) { Remove-Item $notesFile -Force -ErrorAction SilentlyContinue }
        }
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host ""
Write-Host "Done! (Lighthouse v$displayVersion)" -ForegroundColor Cyan
