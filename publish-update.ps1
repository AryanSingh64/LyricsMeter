param(
    [Parameter(Mandatory = $false)] [string]$Version,
    [string]$Notes = "",
    [switch]$Draft,
    [switch]$Prerelease,
    [switch]$NoPublish,
    [switch]$Status,
    [string]$Promote,
    [string]$Delete,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$repoRoot = $PSScriptRoot
$repo = "AryanSingh64/LyricsMeter"

function Get-CurrentVersion {
    $assemblyInfo = Get-Content -LiteralPath (Join-Path $repoRoot "src\Properties\AssemblyInfo.cs") -Raw
    if ($assemblyInfo -match 'AssemblyInformationalVersion\("([^"]+)"\)') {
        return $Matches[1]
    }
    throw "Could not read version from src\Properties\AssemblyInfo.cs"
}

function Set-ProjectVersion([string]$Ver) {
    if ($Ver -notmatch '^\d+\.\d+\.\d+$') {
        throw "Version must be in major.minor.patch format (for example: 0.3.1)."
    }
    $parts = $Ver.Split('.')
    $shortVer = if ($parts[2] -eq '0') { "$($parts[0]).$($parts[1])" } else { $Ver }
    $fourPart = "$Ver.0"

    $asmPath = Join-Path $repoRoot "src\Properties\AssemblyInfo.cs"
    $asm = Get-Content -LiteralPath $asmPath -Raw
    $asm = [regex]::Replace($asm, 'AssemblyVersion\("[^"]+"\)', "AssemblyVersion(`"$fourPart`")")
    $asm = [regex]::Replace($asm, 'AssemblyFileVersion\("[^"]+"\)', "AssemblyFileVersion(`"$fourPart`")")
    $asm = [regex]::Replace($asm, 'AssemblyInformationalVersion\("[^"]+"\)', "AssemblyInformationalVersion(`"$Ver`")")
    Set-Content -LiteralPath $asmPath -Value $asm -NoNewline

    $mainPath = Join-Path $repoRoot "src\MainForm.cs"
    $main = Get-Content -LiteralPath $mainPath -Raw
    $main = [regex]::Replace($main, 'DISPLAY_NAME = APP_NAME \+ " v[^"]+"', "DISPLAY_NAME = APP_NAME + `" v$shortVer`"")
    Set-Content -LiteralPath $mainPath -Value $main -NoNewline

    $issPath = Join-Path $repoRoot "installer\LyricsMeter.iss"
    $iss = Get-Content -LiteralPath $issPath -Raw
    $iss = [regex]::Replace($iss, '(?m)^AppVersion=.*$', "AppVersion=$shortVer")
    $iss = [regex]::Replace($iss, '(?m)^AppVerName=.*$', "AppVerName=LyricsMeter v$shortVer")
    $iss = [regex]::Replace($iss, '(?m)^VersionInfoVersion=.*$', "VersionInfoVersion=$fourPart")
    Set-Content -LiteralPath $issPath -Value $iss -NoNewline

    $buildAllPath = Join-Path $repoRoot "build_all.ps1"
    $buildAll = Get-Content -LiteralPath $buildAllPath -Raw
    $buildAll = [regex]::Replace($buildAll, 'LyricsMeter-v[0-9.]+\.zip', "LyricsMeter-v$shortVer.zip")
    Set-Content -LiteralPath $buildAllPath -Value $buildAll -NoNewline

    $nuspecPath = Join-Path $repoRoot "nuget\LyricsMeter.nuspec"
    if (Test-Path -LiteralPath $nuspecPath) {
        $nuspec = Get-Content -LiteralPath $nuspecPath -Raw
        $nuspec = [regex]::Replace($nuspec, '<version>[^<]+</version>', "<version>$Ver</version>")
        Set-Content -LiteralPath $nuspecPath -Value $nuspec -NoNewline
    }

    Write-Host "[OK] Updated project version to $Ver (display v$shortVer)" -ForegroundColor Green
    return $shortVer
}

function Write-ReleaseChecksums([string]$ZipName) {
    $bin = Join-Path $repoRoot "bin"
    $targets = @("LyricsMeter-Setup.exe", $ZipName)
    $lines = foreach ($name in $targets) {
        $full = Join-Path $bin $name
        if (!(Test-Path -LiteralPath $full)) { throw "Missing release artifact: $full" }
        $hash = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $name"
    }
    $out = Join-Path $bin "RELEASE-SHA256SUMS.txt"
    Set-Content -LiteralPath $out -Value $lines -Encoding ASCII
    Write-Host "[OK] Wrote $out" -ForegroundColor Green
    return $out
}

function Require-Gh {
    $gh = Get-Command gh -ErrorAction SilentlyContinue
    if (!$gh) {
        throw "GitHub CLI (gh) is not installed. Install it from https://cli.github.com/ and run 'gh auth login', or upload bin\LyricsMeter-Setup.exe manually on https://github.com/$repo/releases/new."
    }
    return $gh.Source
}

if ($Status) {
    $local = Get-CurrentVersion
    Write-Host "Local version:  $local" -ForegroundColor Cyan
    try {
        $headers = @{ "User-Agent" = "LyricsMeter-Publish"; "Accept" = "application/vnd.github+json" }
        $latest = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/latest" -Headers $headers -TimeoutSec 10
        Write-Host "Latest release: $($latest.tag_name) (draft=$($latest.draft), prerelease=$($latest.prerelease))"
        $setup = $latest.assets | Where-Object { $_.name -eq "LyricsMeter-Setup.exe" } | Select-Object -First 1
        if ($setup) {
            Write-Host "Installer:      $($setup.size) bytes | digest=$($setup.digest)"
        } else {
            Write-Host "Installer:      MISSING LyricsMeter-Setup.exe" -ForegroundColor Yellow
        }
    } catch {
        Write-Host "Latest release: unable to query ($($_.Exception.Message))" -ForegroundColor Yellow
    }
    exit 0
}

if ($Promote) {
    $gh = Require-Gh
    & $gh release edit $Promote --repo $repo --draft=false --prerelease=false
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "[SUCCESS] Promoted $Promote to live latest release. Installed apps will see the update dot." -ForegroundColor Green
    exit 0
}

if ($Delete) {
    $gh = Require-Gh
    & $gh release delete $Delete --repo $repo --yes
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "[SUCCESS] Deleted release $Delete." -ForegroundColor Green
    exit 0
}

$targetVer = if ($Version) { $Version } else { Get-CurrentVersion }
$shortVer = if ($Version) { Set-ProjectVersion $Version } else {
    $p = $targetVer.Split('.')
    if ($p.Length -ge 3 -and $p[2] -eq '0') { "$($p[0]).$($p[1])" } else { $targetVer }
}
$tag = "v$targetVer"
$zipName = "LyricsMeter-v$shortVer.zip"

if (!$SkipTests) {
    Write-Host "Running update verification tests..." -ForegroundColor Cyan
    & (Join-Path $repoRoot "tests\run-updates.ps1")
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & (Join-Path $repoRoot "tests\run-synced-scroll.ps1")
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host "Building binaries and packing installer..." -ForegroundColor Cyan
& (Join-Path $repoRoot "build_all.ps1")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& (Join-Path $repoRoot "build-installer.ps1")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$checksums = Write-ReleaseChecksums $zipName
$setupPath = Join-Path $repoRoot "bin\LyricsMeter-Setup.exe"
$zipPath = Join-Path $repoRoot "bin\$zipName"

if ($NoPublish) {
    Write-Host "`n[SUCCESS] Packed $tag locally (not published)." -ForegroundColor Green
    Write-Host "  Installer: $setupPath"
    Write-Host "  Portable:  $zipPath"
    Write-Host "  Checksums: $checksums"
    exit 0
}

$gh = Require-Gh
$releaseArgs = @("release", "create", $tag, $setupPath, $zipPath, $checksums, "--repo", $repo, "--title", "LyricsMeter $tag")
if ($Notes) { $releaseArgs += @("--notes", $Notes) } else { $releaseArgs += "--generate-notes" }
if ($Draft) { $releaseArgs += "--draft" }
if ($Prerelease) { $releaseArgs += "--prerelease" }

Write-Host "Publishing $tag to GitHub ($repo)..." -ForegroundColor Cyan
& $gh @releaseArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($Draft) {
    Write-Host "[SUCCESS] Draft release $tag created. Run '.\publish-update.ps1 -Promote $tag' when ready to roll out." -ForegroundColor Green
} else {
    Write-Host "[SUCCESS] Release $tag published. Installed apps will detect it on their next check." -ForegroundColor Green
}
