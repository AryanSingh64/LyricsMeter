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
& $compiler /Qp "$PSScriptRoot\installer\LyricsMeter.iss"
exit $LASTEXITCODE
