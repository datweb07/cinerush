<#
.SYNOPSIS
    Runs CineRush local Docker k6 performance benchmarks and prints a Markdown summary table with REAL measured metrics.
.DESCRIPTION
    Supports both native 'k6' CLI and automatic fallback to Docker 'grafana/k6' (no manual k6 install needed).
    Always run CineRush.Web in Release mode first:
      $env:RateLimiting__Enabled="false"
      $env:Email__SimulatedHttpDelayMs="250"
      dotnet run -c Release --project src/CineRush.Web --urls http://localhost:5000

.EXAMPLE
    ./loadtests/run-local-benchmarks.ps1 -Scenario 1 -Vus 500
    ./loadtests/run-local-benchmarks.ps1 -Scenario 2
    ./loadtests/run-local-benchmarks.ps1 -Scenario all
#>
param(
    [ValidateSet("all", "1", "2", "3", "4", "5", "6", "7", "8")]
    [string]$Scenario = "all",
    [string]$BaseUrl = "http://localhost:5000",
    [string]$ScaleUrl = "http://localhost:8088",
    [int]$Vus = 500,
    [switch]$IncludeElasticsearch
)

$ErrorActionPreference = "Stop"

$resultsDir = Join-Path $PSScriptRoot "results/local"
New-Item -ItemType Directory -Force -Path $resultsDir | Out-Null

$hasLocalK6 = [bool](Get-Command k6 -ErrorAction SilentlyContinue)
if ($hasLocalK6) {
    Write-Host "Using native k6 CLI: $(k6 version)" -ForegroundColor Green
} else {
    Write-Host "Native 'k6' not found -> using Docker image 'grafana/k6' automatically." -ForegroundColor Yellow
}

function Invoke-K6 {
    param(
        [string]$ScriptRelPath,
        [string]$OutputName,
        [hashtable]$EnvVars
    )

    $summaryPath = Join-Path $resultsDir "$OutputName.json"
    Write-Host "`n>>> Running $OutputName ($ScriptRelPath)..." -ForegroundColor Cyan

    if ($hasLocalK6) {
        $argsList = @("run", "--summary-export=$summaryPath")
        foreach ($k in $EnvVars.Keys) {
            $argsList += @("-e", "$k=$($EnvVars[$k])")
        }
        $argsList += (Join-Path (Get-Location) $ScriptRelPath)
        & k6 @argsList
    } else {
        # Inside Docker container, localhost on host Windows is reachable via host.docker.internal
        $dockerEnvArgs = @()
        foreach ($k in $EnvVars.Keys) {
            $val = "$($EnvVars[$k])" -replace "http://localhost", "http://host.docker.internal" -replace "ws://localhost", "ws://host.docker.internal"
            $dockerEnvArgs += @("-e", "$k=$val")
        }
        $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
        $containerScript = "/work/$($ScriptRelPath -replace '\\', '/')"
        $containerSummary = "/work/loadtests/results/local/$OutputName.json"
        & docker run --rm --add-host=host.docker.internal:host-gateway -v "${repoRoot}:/work" @dockerEnvArgs grafana/k6 run --summary-export=$containerSummary $containerScript
    }

    if (Test-Path $summaryPath) {
        return (Get-Content $summaryPath -Raw | ConvertFrom-Json)
    }
    return $null
}

function Get-MetricValue {
    param($Json, [string]$MetricName, [string]$StatName)
    if ($null -eq $Json -or $null -eq $Json.metrics) { return "N/A" }
    $m = $Json.metrics.PSObject.Properties[$MetricName]
    if ($null -eq $m) { return "N/A" }
    $v = $m.Value.PSObject.Properties[$StatName]
    if ($null -eq $v) { return "N/A" }
    return [math]::Round([double]$v.Value, 2)
}

$summaryRows = New-Object System.Collections.Generic.List[string]

function Add-Row([string]$Name, $Json, [string]$Extra = "") {
    if ($null -eq $Json) { return }
    $p50 = Get-MetricValue $Json "http_req_duration" "med"
    $p95 = Get-MetricValue $Json "http_req_duration" "p(95)"
    $p99 = Get-MetricValue $Json "http_req_duration" "p(99)"
    $rps = Get-MetricValue $Json "http_reqs" "rate"
    $summaryRows.Add("| $Name | $p50 ms | $p95 ms | $p99 ms | $rps req/s | $Extra |")
}

# Check target is reachable
try {
    $health = Invoke-RestMethod -Uri "$BaseUrl/health/ready" -TimeoutSec 5
    Write-Host "Target $BaseUrl/health/ready => $($health.status)" -ForegroundColor Green
} catch {
    Write-Host "ERROR: Cannot reach $BaseUrl/health/ready. Start CineRush.Web in Release mode first!" -ForegroundColor Red
    exit 1
}

if ($Scenario -in @("all", "1")) {
    foreach ($strategy in @("OptimisticConcurrency", "PessimisticLock", "UniqueConstraint", "RedisDistributedLock")) {
        $res = Invoke-K6 "loadtests/01-double-booking.js" "01-double-booking-$strategy" @{
            BASE_URL = $BaseUrl
            STRATEGY = $strategy
            VUS      = $Vus
        }
        $wins = Get-MetricValue $res "hold_wins" "count"
        $conflicts = Get-MetricValue $res "hold_conflicts" "count"
        Add-Row "1. Double-Booking ($strategy, $Vus VUs)" $res "Wins=$wins, Conflicts=$conflicts"
    }
}

if ($Scenario -in @("all", "2")) {
    $before = Invoke-K6 "loadtests/02-redis-cache-aside.js" "02-cache-before-bypass" @{ BASE_URL = $BaseUrl; BYPASS_CACHE = "true" }
    $after  = Invoke-K6 "loadtests/02-redis-cache-aside.js" "02-cache-after-redis"  @{ BASE_URL = $BaseUrl; BYPASS_CACHE = "false" }
    Add-Row "2A. Catalog Read BEFORE (DB Direct)" $before "BypassCache=true"
    Add-Row "2B. Catalog Read AFTER (Redis+OutputCache)" $after "BypassCache=false"
}

if ($Scenario -in @("all", "3")) {
    $sync  = Invoke-K6 "loadtests/03-queue-sync-vs-async.js" "03-queue-before-sync"  @{ BASE_URL = $BaseUrl; MODE = "sync" }
    $async = Invoke-K6 "loadtests/03-queue-sync-vs-async.js" "03-queue-after-async"  @{ BASE_URL = $BaseUrl; MODE = "async" }
    $syncPayP95  = Get-MetricValue $sync  "payment_complete_duration_ms" "p(95)"
    $asyncPayP95 = Get-MetricValue $async "payment_complete_duration_ms" "p(95)"
    Add-Row "3A. Checkout BEFORE (Sync QR+Email)" $sync "Payment p95=$syncPayP95 ms"
    Add-Row "3B. Checkout AFTER (Async RabbitMQ)" $async "Payment p95=$asyncPayP95 ms"
}

if ($Scenario -in @("all", "4")) {
    $like = Invoke-K6 "loadtests/04-search-like-vs-fts.js" "04-search-like" @{ BASE_URL = $BaseUrl; MODE = "NaiveLike" }
    $fts  = Invoke-K6 "loadtests/04-search-like-vs-fts.js" "04-search-fts"  @{ BASE_URL = $BaseUrl; MODE = "FtsTrgm" }
    Add-Row "4A. Search BEFORE (Naive ILIKE)" $like "mode=NaiveLike"
    Add-Row "4B. Search AFTER (Postgres FTS+pg_trgm)" $fts "mode=FtsTrgm"

    if ($IncludeElasticsearch) {
        $es = Invoke-K6 "loadtests/04-search-like-vs-fts.js" "04-search-es" @{ BASE_URL = $BaseUrl; MODE = "Elasticsearch" }
        Add-Row "4C. Search Local (Elasticsearch 8)" $es "mode=Elasticsearch"
    }
}

if ($Scenario -in @("all", "5")) {
    $offset = Invoke-K6 "loadtests/05-db-pagination-offset-vs-keyset.js" "05-page-offset" @{ BASE_URL = $BaseUrl; MODE = "offset"; PAGE = 2000 }
    $keyset = Invoke-K6 "loadtests/05-db-pagination-offset-vs-keyset.js" "05-page-keyset" @{ BASE_URL = $BaseUrl; MODE = "keyset" }
    Add-Row "5A. Pagination BEFORE (OFFSET p=2000)" $offset "mode=offset"
    Add-Row "5B. Pagination AFTER (Keyset Cursor)" $keyset "mode=keyset"
}

if ($Scenario -eq "6") {
    $wsUrl = $ScaleUrl -replace "^http", "ws"
    $sr = Invoke-K6 "loadtests/06-signalr-backplane.js" "06-signalr-backplane" @{ BASE_URL = $ScaleUrl; WS_URL = $wsUrl; VUS = 100 }
    $latP95 = Get-MetricValue $sr "signalr_broadcast_latency_ms" "p(95)"
    Add-Row "6. SignalR + Valkey Backplane (2 instances)" $sr "Broadcast p95=$latP95 ms"
}

if ($Scenario -eq "7") {
    Write-Host "NOTE: Scenario 7 requires RateLimiting__Enabled=true on the server!" -ForegroundColor Yellow
    $r7 = Invoke-K6 "loadtests/07-idempotency-and-ratelimit.js" "07-idempotency-ratelimit" @{ BASE_URL = $BaseUrl }
    Add-Row "7. Idempotency (10x retry) + RateLimit 429" $r7 "See k6 checks"
}

if ($Scenario -in @("all", "8")) {
    $raw = Invoke-K6 "loadtests/08-output-cache-compression.js" "08-unoptimized" @{ BASE_URL = $BaseUrl; OPTIMIZED = "false" }
    $opt = Invoke-K6 "loadtests/08-output-cache-compression.js" "08-optimized"   @{ BASE_URL = $BaseUrl; OPTIMIZED = "true" }
    $rawBytes = Get-MetricValue $raw "response_body_bytes" "avg"
    $optBytes = Get-MetricValue $opt "response_body_bytes" "avg"
    $rawTtfb  = Get-MetricValue $raw "ttfb_waiting_ms" "p(95)"
    $optTtfb  = Get-MetricValue $opt "ttfb_waiting_ms" "p(95)"
    Add-Row "8A. Transfer BEFORE (No Cache/No Compress)" $raw "AvgBody=$rawBytes B, TTFB p95=$rawTtfb ms"
    Add-Row "8B. Transfer AFTER (OutputCache+Brotli/Gzip)" $opt "AvgBody=$optBytes B, TTFB p95=$optTtfb ms"
}

Write-Host "`n=================================================================" -ForegroundColor Green
Write-Host "  LOCAL BENCHMARK SUMMARY (Copy real numbers into PERFORMANCE.md)" -ForegroundColor Green
Write-Host "=================================================================" -ForegroundColor Green
$tableHeader = @(
    "| Scenario | p50 | p95 | p99 | RPS | Notes |",
    "| :--- | :---: | :---: | :---: | :---: | :--- |"
)
$markdown = ($tableHeader + $summaryRows) -join "`n"
Write-Host $markdown
$markdown | Out-File -FilePath (Join-Path $resultsDir "SUMMARY.md") -Encoding utf8
Write-Host "`nSaved raw JSON & Markdown summary to: $resultsDir" -ForegroundColor Cyan
