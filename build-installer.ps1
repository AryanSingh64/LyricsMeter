$ErrorActionPreference = "Stop"
$compiler = @(
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
if (!$compiler) { throw "Install Inno Setup 6 to build the installer." }

& "$PSScriptRoot\build.ps1" -Platform anycpu -OutputDirectory "$PSScriptRoot\bin\setup-payload"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$nativeDll = Join-Path $PSScriptRoot "bin\LyricsMeterGfx.dll"
if (Test-Path -LiteralPath $nativeDll) {
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $PSScriptRoot "bin\setup-payload\LyricsMeterGfx.dll") -Force
}
# Windows resource updates can fail on mapped / non-system output volumes.
# Complete the compiler's resource work on the local temp volume, then publish
# only a successful installer to bin so a failed build never replaces it with a stub.
$taskStagingDirectory = Join-Path ([IO.Path]::GetTempPath()) ("LyricsMeter-installer-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $taskStagingDirectory | Out-Null
$taskCompilerArguments = @('/Qp', ('/O"' + $taskStagingDirectory + '"'), ('"' + $PSScriptRoot + '\installer\LyricsMeter.iss"'))
$taskCompiler = Start-Process -FilePath $compiler -ArgumentList $taskCompilerArguments -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput (Join-Path $taskStagingDirectory 'build.log') -RedirectStandardError (Join-Path $taskStagingDirectory 'errors.log')
if ($taskCompiler.ExitCode -ne 0) {
    Get-Content -LiteralPath (Join-Path $taskStagingDirectory 'errors.log')
    throw "Installer build failed ($($taskCompiler.ExitCode)). Logs: $taskStagingDirectory"
}
$taskInstaller = Join-Path $taskStagingDirectory 'LyricsMeter-Setup.exe'
if (!(Test-Path -LiteralPath $taskInstaller) -or (Get-Item -LiteralPath $taskInstaller).Length -lt 1048576) { throw "Installer output is incomplete: $taskInstaller" }
Copy-Item -LiteralPath $taskInstaller -Destination (Join-Path $PSScriptRoot 'bin\LyricsMeter-Setup.exe') -Force
Write-Host "[SUCCESS] Installer packed to bin\LyricsMeter-Setup.exe" -ForegroundColor Green
exit 0
