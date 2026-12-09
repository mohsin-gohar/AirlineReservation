# Repeatable local load-test baseline for AirlineReservation.
#
# This is a smoke/performance baseline, NOT a production capacity test: it runs against one
# machine (and, in Development, the in-memory database). Record the environment with the result.
#
# Usage:
#   powershell -File scripts/loadtest.ps1 -BaseUrl http://127.0.0.1:5080 -DurationSeconds 15 -Concurrency 8
#   powershell -File scripts/loadtest.ps1 -OutFile docs/audit/evidence/load/load-baseline-local.json

param(
    [string]$BaseUrl = "http://127.0.0.1:5080",
    [int]$DurationSeconds = 15,
    [int]$Concurrency = 8,
    [string]$OutFile = ""
)

$ErrorActionPreference = "Stop"
$paths = @("/", "/Flight/Search", "/Home/Offers", "/Home/Destinations", "/Home/About", "/health/live")
$warmup = Invoke-WebRequest -Uri "$BaseUrl/health/live" -UseBasicParsing -TimeoutSec 30
if ($warmup.StatusCode -ne 200) { throw "Target is not healthy: $BaseUrl/health/live returned $($warmup.StatusCode)" }

Write-Host "Load baseline: $BaseUrl, ${Concurrency} workers, ${DurationSeconds}s, paths: $($paths -join ', ')"

$jobs = 1..$Concurrency | ForEach-Object {
    Start-Job -ScriptBlock {
        param($baseUrl, $paths, $seconds)
        Add-Type -AssemblyName System.Net.Http
        $handler = New-Object System.Net.Http.HttpClientHandler
        $handler.MaxConnectionsPerServer = 64
        $client = New-Object System.Net.Http.HttpClient($handler)
        $client.Timeout = [TimeSpan]::FromSeconds(15)
        $rng = New-Object System.Random ($PID + [Environment]::TickCount)
        $items = New-Object System.Collections.ArrayList
        $end = [DateTime]::UtcNow.AddSeconds($seconds)
        while ([DateTime]::UtcNow -lt $end) {
            $path = $paths[$rng.Next($paths.Count)]
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            try {
                $resp = $client.GetAsync($baseUrl + $path).GetAwaiter().GetResult()
                $sw.Stop()
                [void]$items.Add([pscustomobject]@{ path = $path; ms = $sw.Elapsed.TotalMilliseconds; status = [int]$resp.StatusCode })
                $resp.Dispose()
            }
            catch {
                $sw.Stop()
                [void]$items.Add([pscustomobject]@{ path = $path; ms = $sw.Elapsed.TotalMilliseconds; status = 0 })
            }
        }
        $client.Dispose()
        return $items.ToArray()
    } -ArgumentList $BaseUrl, $paths, $DurationSeconds
}

$all = New-Object System.Collections.ArrayList
foreach ($job in $jobs) {
    $received = Receive-Job -Job $job -Wait
    foreach ($item in @($received)) { [void]$all.Add($item) }
    Remove-Job $job -Force
}

if ($all.Count -eq 0) { throw "No requests were completed." }

$failed = @($all | Where-Object { $_.status -lt 200 -or $_.status -ge 400 })
$latencies = @($all | ForEach-Object { [double]$_.ms } | Sort-Object)

function Get-Percentile($sorted, $percent) {
    if ($sorted.Count -eq 0) { return 0 }
    $index = [Math]::Ceiling(($percent / 100.0) * $sorted.Count) - 1
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $sorted.Count) { $index = $sorted.Count - 1 }
    return [Math]::Round($sorted[$index], 2)
}

$summary = [pscustomobject]@{
    generatedUtc        = [DateTime]::UtcNow.ToString("o")
    baseUrl             = $BaseUrl
    durationSeconds     = $DurationSeconds
    concurrency         = $Concurrency
    requests            = $all.Count
    failures            = $failed.Count
    requestsPerSecond   = [Math]::Round($all.Count / $DurationSeconds, 2)
    latencyMs = [pscustomobject]@{
        min  = [Math]::Round($latencies[0], 2)
        p50  = Get-Percentile $latencies 50
        p95  = Get-Percentile $latencies 95
        p99  = Get-Percentile $latencies 99
        max  = [Math]::Round($latencies[$latencies.Count - 1], 2)
        mean = [Math]::Round(($latencies | Measure-Object -Average).Average, 2)
    }
    statusCounts = @($all | Group-Object status | ForEach-Object { [pscustomobject]@{ status = [int]$_.Name; count = $_.Count } })
    environment = [pscustomobject]@{
        machine     = [Environment]::MachineName
        processors  = [Environment]::ProcessorCount
        os          = [Environment]::OSVersion.VersionString
        dotnet      = (& dotnet --version)
        note        = "Local single-machine smoke baseline; not a production capacity test."
    }
}

$summary | ConvertTo-Json -Depth 6

if ($OutFile) {
    $dir = Split-Path -Parent $OutFile
    if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $summary | ConvertTo-Json -Depth 6 | Set-Content -Path $OutFile -Encoding UTF8
    Write-Host "Wrote $OutFile"
}

if ($failed.Count -gt 0) {
    Write-Warning "$($failed.Count) request(s) failed; inspect statusCounts."
    exit 1
}
