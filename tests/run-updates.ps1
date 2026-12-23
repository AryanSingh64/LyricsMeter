$cscDir="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$units=(Get-ChildItem src\*.cs,src\Properties\AssemblyInfo.cs).FullName
& "$cscDir\csc.exe" /nologo /warnaserror /win32manifest:src\app.manifest /target:exe /main:UpdatesTest /platform:x64 "/out:$env:TEMP\LyricsMeter-UpdatesTest.exe" "/r:$cscDir\System.Runtime.dll" /r:System.Runtime.InteropServices.WindowsRuntime.dll "/r:$env:windir\System32\WinMetadata\Windows.Foundation.winmd" "/r:$env:windir\System32\WinMetadata\Windows.Media.winmd" "/r:$env:windir\System32\WinMetadata\Windows.Storage.winmd" /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll $units "$PSScriptRoot\Updates.cs"
if($LASTEXITCODE -eq 0){& "$env:TEMP\LyricsMeter-UpdatesTest.exe"}
exit $LASTEXITCODE

