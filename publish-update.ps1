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

function Get-GhCommand {
    $gh = Get-Command gh -ErrorAction SilentlyContinue
    if ($gh) { return $gh.Source }
    return $null
}

function Get-GitHubHeaders {
    $token = $env:GH_TOKEN
    if ([string]::IsNullOrWhiteSpace($token)) { $token = $env:GITHUB_TOKEN }
    if ([string]::IsNullOrWhiteSpace($token)) {
        $credOut = "protocol=https`nhost=github.com`n`n" | git credential fill
        $pwLine = ($credOut | Where-Object { $_ -like "password=*" }) | Select-Object -First 1
        if (-not $pwLine) {
            throw "No GitHub token found. Sign in via Git Credential Manager, set GH_TOKEN, or install gh CLI."
        }
        $token = $pwLine.Substring(9).Trim()
    }
    return @{
        Authorization          = "Bearer $token"
        Accept                 = "application/vnd.github+json"
        "X-GitHub-Api-Version" = "2022-11-28"
        "User-Agent"           = "LyricsMeter-Publish"
    }
}

function Invoke-ApiReleaseCreateOrUpdate([string]$Tag, [string[]]$Files, [string]$Title, [string]$Body, [bool]$IsDraft, [bool]$IsPre) {
    $headers = Get-GitHubHeaders
    $existing = $null
    try {
        $existing = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/tags/$Tag" -Headers $headers -Method Get
    } catch {
        if ($_.Exception.Response -and $_.Exception.Response.StatusCode.value__ -ne 404) { throw }
    }

    $payload = @{
        tag_name   = $Tag
        name       = $Title
        draft      = $IsDraft
        prerelease = $IsPre
    }
    if (-not [string]::IsNullOrWhiteSpace($Body)) {
        $payload.body = $Body
    } elseif (-not $existing) {
        $payload.generate_release_notes = $true
    }
    if (-not $IsDraft -and -not $IsPre) {
        $payload.make_latest = "true"
    }

    $json = $payload | ConvertTo-Json -Depth 4
    if ($existing) {
        $rel = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/$($existing.id)" -Headers $headers -Method Patch -Body $json -ContentType "application/json; charset=utf-8"
        Write-Host "[OK] Updated existing release $Tag (id=$($rel.id))" -ForegroundColor Green
    } else {
        $rel = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases" -Headers $headers -Method Post -Body $json -ContentType "application/json; charset=utf-8"
        Write-Host "[OK] Created release $Tag (id=$($rel.id))" -ForegroundColor Green
    }

    $uploadBase = $rel.upload_url -replace '\{\?name,label\}$',''
    $currentAssets = @{}
    foreach ($ea in $rel.assets) { $currentAssets[$ea.name] = $ea.id }

    foreach ($file in $Files) {
        $name = [System.IO.Path]::GetFileName($file)
        if ($currentAssets.ContainsKey($name)) {
            Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/assets/$($currentAssets[$name])" -Headers $headers -Method Delete | Out-Null
        }
        $ct = switch ([System.IO.Path]::GetExtension($name).ToLowerInvariant()) {
            ".zip" { "application/zip" }
            ".txt" { "text/plain" }
            default { "application/octet-stream" }
        }
        $bytes = [System.IO.File]::ReadAllBytes($file)
        $u = "$uploadBase`?name=$([uri]::EscapeDataString($name))"
        $up = Invoke-RestMethod -Uri $u -Headers $headers -Method Post -Body $bytes -ContentType $ct
        Write-Host "  [UPLOADED] $($up.name) ($($up.size) bytes)"
    }
    return $rel.html_url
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
    $gh = Get-GhCommand
    if ($gh) {
        & $gh release edit $Promote --repo $repo --draft=false --prerelease=false --latest
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    } else {
        $headers = Get-GitHubHeaders
        $rel = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/tags/$Promote" -Headers $headers -Method Get
        $body = @{ draft = $false; prerelease = $false; make_latest = "true" } | ConvertTo-Json
        Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/$($rel.id)" -Headers $headers -Method Patch -Body $body -ContentType "application/json; charset=utf-8" | Out-Null
    }
    Write-Host "[SUCCESS] Promoted $Promote to live latest release. Installed apps will see the update dot." -ForegroundColor Green
    exit 0
}

if ($Delete) {
    $gh = Get-GhCommand
    if ($gh) {
        & $gh release delete $Delete --repo $repo --yes
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    } else {
        $headers = Get-GitHubHeaders
        $rel = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/tags/$Delete" -Headers $headers -Method Get
        Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/$($rel.id)" -Headers $headers -Method Delete | Out-Null
    }
    Write-Host "[SUCCESS] Deleted release $Delete." -ForegroundColor Green
    exit 0
}

$targetVer = if ($Version) { $Version } else { Get-CurrentVersion }
$shortVer = if ($Version) { Set-ProjectVersion $Version } else {
    $p = $targetVer.Split('.')
    if ($p.Length -ge 3 -and $p[2] -eq '0') { "$($p[0]).$($p[1])" } else { $targetVer }
}
$tag = "v$shortVer"
$zipName = "LyricsMeter-v$shortVer.zip"

if (!$SkipTests) {
    Write-Host "Running verification tests..." -ForegroundColor Cyan
    foreach ($test in @("run-updates.ps1", "run-cover-refresh.ps1", "run-synced-scroll.ps1", "run-media-recognition.ps1")) {
        & (Join-Path $repoRoot "tests\$test")
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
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

$files = @($setupPath, $zipPath, $checksums)
$title = "LyricsMeter $tag for Windows"
$gh = Get-GhCommand

Write-Host "Publishing $tag to GitHub ($repo)..." -ForegroundColor Cyan
if ($gh) {
    $releaseArgs = @("release", "create", $tag) + $files + @("--repo", $repo, "--title", $title)
    if ($Notes) { $releaseArgs += @("--notes", $Notes) } else { $releaseArgs += "--generate-notes" }
    if ($Draft) { $releaseArgs += "--draft" }
    if ($Prerelease) { $releaseArgs += "--prerelease" }
    if (-not $Draft -and -not $Prerelease) { $releaseArgs += "--latest" }
    & $gh @releaseArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} else {
    Write-Host "GitHub CLI (gh) not found — publishing via GitHub REST API..." -ForegroundColor Yellow
    $url = Invoke-ApiReleaseCreateOrUpdate -Tag $tag -Files $files -Title $title -Body $Notes -IsDraft ([bool]$Draft) -IsPre ([bool]$Prerelease)
    Write-Host "  URL: $url"
}

if ($Draft) {
    Write-Host "[SUCCESS] Draft release $tag created. Run '.\publish-update.ps1 -Promote $tag' when ready to roll out." -ForegroundColor Green
} else {
    Write-Host "[SUCCESS] Release $tag published. Installed apps will detect it on their next check." -ForegroundColor Green
}
