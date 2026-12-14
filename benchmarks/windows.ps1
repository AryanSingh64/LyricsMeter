param(
    [string]$Executable = (Join-Path $PSScriptRoot '..\bin\setup-payload\LyricsMeter.exe'),
    [ValidateRange(1,20)][int]$Runs = 3,
    [ValidateRange(1,120)][int]$Warmup = 5,
    [ValidateRange(5,600)][int]$Samples = 20
)
$ErrorActionPreference = 'Stop'
$binary = (Resolve-Path -LiteralPath $Executable).Path
$results = Join-Path $env:TEMP ("LyricsMeter-Benchmark-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $results | Out-Null
$probe = Join-Path $results 'DesktopSample.exe'
$snapshot = Join-Path $results 'LyricsMeter.exe'
Copy-Item -LiteralPath $binary -Destination $snapshot
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 "/out:$probe" "$PSScriptRoot\DesktopSample.cs"
if ($LASTEXITCODE) { throw "Benchmark compilation failed" }
$cases = 'speed','default','synced'
$rows = foreach ($round in 0..($Runs-1)) {
    for ($i = 0; $i -lt $cases.Count; $i++) {
        $case = $cases[($round+$i) % $cases.Count]
        $file = Join-Path $results "$case-$round.csv"
        & $probe $snapshot $case $Warmup $Samples | Set-Content -Encoding ASCII $file
        if ($LASTEXITCODE) { throw "Benchmark failed in $case" }
        $points = @(Import-Csv $file)
        if ($points.Count -ne $Samples+1) { throw "Incomplete sample window" }
        $culture = [Globalization.CultureInfo]::InvariantCulture
        $elapsed = [double]::Parse($points[-1].seconds,$culture) - [double]::Parse($points[0].seconds,$culture)
        $cpu = [double]::Parse($points[-1].cpu_ms,$culture) - [double]::Parse($points[0].cpu_ms,$culture)
        $ws = @($points | ForEach-Object { [int64]$_.working_bytes } | Sort-Object)
        $private = @($points | ForEach-Object { [int64]$_.private_bytes } | Sort-Object)
        [pscustomobject]@{
            Scenario=$case; Run=$round+1; Seconds=[math]::Round($elapsed,2)
            CPU_one_core_pct=[math]::Round($cpu/(10*$elapsed),3)
            Median_WS_MiB=[math]::Round($ws[[int][math]::Floor($ws.Count/2)]/1MB,2)
            P95_WS_MiB=[math]::Round($ws[[int][math]::Ceiling(.95*$ws.Count)-1]/1MB,2)
            Median_private_MiB=[math]::Round($private[[int][math]::Floor($private.Count/2)]/1MB,2)
            Media_samples=@($points | Where-Object media -eq '1').Count
        }
    }
}
$rows | Export-Csv -NoTypeInformation (Join-Path $results 'summary.csv')
$rows | Format-Table -AutoSize
Write-Host "Measurements and per-second samples: $results"
Get-FileHash $snapshot -Algorithm SHA256
