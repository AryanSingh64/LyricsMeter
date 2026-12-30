param(
    [ValidateSet("x64", "x86", "anycpu", "arm")] [string]$Platform = "x64",
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "bin"),
    [switch]$IncludePlatformInName
)
$framework = if ([Environment]::Is64BitOperatingSystem) { "Framework64" } else { "Framework" }
$csc = Join-Path $env:windir "Microsoft.NET\$framework\v4.0.30319\csc.exe"
if (!(Test-Path $csc)) {
    Write-Error "C# Compiler not found at $csc"
    exit 1
}

$binDir = $OutputDirectory
if (!(Test-Path $binDir)) {
    New-Item -Path $binDir -ItemType Directory -Force | Out-Null
}

$fileName = if ($IncludePlatformInName) { "LyricsMeter-$Platform.exe" } else { "LyricsMeter.exe" }
$outExe = Join-Path $binDir $fileName
$iconPath = Join-Path $PSScriptRoot "resources\app.ico"
$metadata = Join-Path $env:windir "System32\WinMetadata"
$mediaReferences = @(
    "/win32manifest:$PSScriptRoot\src\app.manifest",
    "/r:$(Split-Path $csc)\System.Runtime.dll",
    "/r:System.Runtime.InteropServices.WindowsRuntime.dll",
    "/r:$metadata\Windows.Foundation.winmd",
    "/r:$metadata\Windows.Media.winmd",
    "/r:$metadata\Windows.Storage.winmd",
    "/r:System.Net.Http.dll",
    "/r:System.Runtime.Serialization.dll"
)
$srcFiles = @(
    (Join-Path $PSScriptRoot "src\Program.cs"),
    (Join-Path $PSScriptRoot "src\MainForm.cs"),
    (Join-Path $PSScriptRoot "src\Theme.cs"),
    (Join-Path $PSScriptRoot "src\LiquidGlass.cs"),
    (Join-Path $PSScriptRoot "src\VinylCard.cs"),
    (Join-Path $PSScriptRoot "src\RadioGlyphCard.cs"),
    (Join-Path $PSScriptRoot "src\CyberDiscCard.cs"),
    (Join-Path $PSScriptRoot "src\SunsetAnimeCard.cs"),
    (Join-Path $PSScriptRoot "src\PopupSurface.cs"),
    (Join-Path $PSScriptRoot "src\ThemeEditor.cs"),
    (Join-Path $PSScriptRoot "src\SettingsPopup.cs"),
    (Join-Path $PSScriptRoot "src\Updates.cs"),
    (Join-Path $PSScriptRoot "src\UpdatesMenu.cs"),
    (Join-Path $PSScriptRoot "src\UpdateNotice.cs"),
    (Join-Path $PSScriptRoot "src\AudioPlayback.cs"),
    (Join-Path $PSScriptRoot "src\MediaMonitor.cs"),
    (Join-Path $PSScriptRoot "src\Lyrics.cs"),
    (Join-Path $PSScriptRoot "src\UserProfile.cs"),
    (Join-Path $PSScriptRoot "src\FlyoutForm.cs"),
    (Join-Path $PSScriptRoot "src\MusicPopup.cs"),
    (Join-Path $PSScriptRoot "src\NetworkMonitor.cs"),
    (Join-Path $PSScriptRoot "src\TaskbarController.cs"),
    (Join-Path $PSScriptRoot "src\DarkMenuRenderer.cs"),
    (Join-Path $PSScriptRoot "src\AppLog.cs"),
    (Join-Path $PSScriptRoot "src\NativeGfx.cs"),
    (Join-Path $PSScriptRoot "src\Properties\AssemblyInfo.cs")
)

Write-Host "Compiling LyricsMeter..." -ForegroundColor Cyan
$nativeSrc = Join-Path $PSScriptRoot "native\LyricsMeterGfx.c"
$nativeDll = Join-Path $binDir "LyricsMeterGfx.dll"
$clang = Get-Command clang -ErrorAction SilentlyContinue
if ($Platform -eq "x64" -and (Test-Path $nativeSrc) -and $clang) {
    Write-Host "Compiling native graphics engine (LyricsMeterGfx.dll)..." -ForegroundColor Cyan
    & $clang.Source -shared -O3 -msse2 -Wall -Wextra -o $nativeDll $nativeSrc -lm
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Native graphics DLL build failed ($LASTEXITCODE); continuing with managed C# fallback."
    } else {
        Write-Host "[SUCCESS] Compiled native DLL to $nativeDll ($((Get-Item $nativeDll).Length) bytes)" -ForegroundColor Green
    }
}
& $csc $mediaReferences /target:winexe /optimize+ "/platform:$Platform" "/win32icon:$iconPath" "/resource:$iconPath,LyricsMeter.app.ico" "/resource:$PSScriptRoot\resources\logo-48.png,LyricsMeter.logo-48.png" "/resource:$PSScriptRoot\resources\banner-appearance.png,LyricsMeter.banner-appearance.png" "/resource:$PSScriptRoot\resources\banner-source.png,LyricsMeter.banner-source.png" "/resource:$PSScriptRoot\resources\banner-settings.png,LyricsMeter.banner-settings.png" "/resource:$PSScriptRoot\resources\soft-knit.png,LyricsMeter.soft-knit.png" "/resource:$PSScriptRoot\resources\settings-bg.jpg,LyricsMeter.settings-bg.jpg" "/resource:$PSScriptRoot\resources\Poppins-SemiBold.ttf,LyricsMeter.Poppins-SemiBold.ttf" "/resource:$PSScriptRoot\resources\Poppins-Bold.ttf,LyricsMeter.Poppins-Bold.ttf" "/out:$outExe" $srcFiles

if ($LASTEXITCODE -eq 0) {
    Write-Host "[SUCCESS] Compiled cleanly to $outExe" -ForegroundColor Green
} else {
    Write-Host "[ERROR] Build failed with code $LASTEXITCODE" -ForegroundColor Red
    exit $LASTEXITCODE
}
