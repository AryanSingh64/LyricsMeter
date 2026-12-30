param([string]$OutputDirectory = (Join-Path $PSScriptRoot "bin"))
$ErrorActionPreference = "Stop"
$bin = $OutputDirectory
foreach ($arch in @("x64", "x86", "AnyCpu", "arm")) {
    & "$PSScriptRoot\build.ps1" -Platform $arch -IncludePlatformInName -OutputDirectory $bin
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Copy-Item "$bin\LyricsMeter-x64.exe" -Destination "$bin\LyricsMeter.exe" -Force

# Create portable distribution zip
$zipPath = Join-Path $bin "LyricsMeter-v0.4.13.zip"
$packageFiles = @(
    (Join-Path $bin "LyricsMeter.exe"),
    (Join-Path $bin "LyricsMeter-x64.exe"),
    (Join-Path $bin "LyricsMeter-x86.exe"),
    (Join-Path $bin "LyricsMeter-AnyCpu.exe"),
    (Join-Path $bin "LyricsMeter-arm.exe"),
    (Join-Path $PSScriptRoot "resources\app.ico"),
    (Join-Path $PSScriptRoot "README.md"),
    (Join-Path $PSScriptRoot "LICENSE")
)
$nativeDll = Join-Path $bin "LyricsMeterGfx.dll"
if (Test-Path -LiteralPath $nativeDll) { $packageFiles += $nativeDll }
Compress-Archive -LiteralPath $packageFiles -DestinationPath $zipPath -Force

# Generate SHA256SUMS.txt
$checksumPath = Join-Path $bin "SHA256SUMS.txt"
$hashTargets = @(
    "LyricsMeter-x64.exe",
    "LyricsMeter-x86.exe",
    "LyricsMeter-AnyCpu.exe",
    "LyricsMeter-arm.exe",
    "LyricsMeter-v0.4.13.zip"
)
$lines = foreach ($name in $hashTargets) {
    $h = (Get-FileHash (Join-Path $bin $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $name"
}
Set-Content -Path $checksumPath -Value $lines -Encoding ASCII

Write-Host "`n[SUCCESS] All architectures and distribution packages built successfully:" -ForegroundColor Green
Get-ChildItem $bin | Select-Object Name, Length
