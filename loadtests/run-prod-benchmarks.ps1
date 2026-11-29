<#
.SYNOPSIS
    Runs a safe, non-destructive production benchmark against live Render deployment (https://cinerush-web.onrender.com).
.DESCRIPTION
    Measures real-world cloud metrics:
      1. Cold Start vs Warm /health/ready latency
      2. Cache-Aside + Output Cache BEFORE vs AFTER (real Supabase/Aiven DB vs Redis/Edge)
      3. Response Compression (identity vs br/gzip payload & TTFB)
      4. Search NaiveLike vs Postgres FTS+pg_trgm
      5. (Optional -IncludeWriteVerify) 10-VU Double-Booking + 5x Idempotency Retry with automatic seat cleanup
#>
param(
    [string]$BaseUrl = "https://cinerush-web.onrender.com",
    [switch]$IncludeWriteVerify
)

$ErrorActionPreference = "Stop"

$resultsDir = Join-Path $PSScriptRoot "results/prod"
New-Item -ItemType Directory -Force -Path $resultsDir | Out-Null

$hasLocalK6 = [bool](Get-Command k6 -ErrorAction SilentlyContinue)

# 1. Measure Cold/First vs Warm /health/ready
Write-Host ">>> Probing $BaseUrl/health/ready (1st call = potential cold start)..." -ForegroundColor Cyan
$sw1 = [System.Diagnostics.Stopwatch]::StartNew()
$r1 = Invoke-RestMethod -Uri "$BaseUrl/health/ready" -TimeoutSec 90
$sw1.Stop()
$firstMs = [math]::Round($sw1.Elapsed.TotalMilliseconds, 0)

$sw2 = [System.Diagnostics.Stopwatch]::StartNew()
$r2 = Invoke-RestMethod -Uri "$BaseUrl/health/ready" -TimeoutSec 30
$sw2.Stop()
$warmMs = [math]::Round($sw2.Elapsed.TotalMilliseconds, 0)

Write-Host "Health Ready #1: $($r1.status) in ${firstMs}ms | #2 (warm): $($r2.status) in ${warmMs}ms" -ForegroundColor Green

function Invoke-ProdK6([string]$Mode) {
    $summaryPath = Join-Path $resultsDir "prod-$Mode.json"
    Write-Host "`n>>> Running Production Safe Probe: $Mode..." -ForegroundColor Cyan

    if ($hasLocalK6) {
        & k6 run --summary-export=$summaryPath -e "BASE_URL=$BaseUrl" -e "MODE=$Mode" (Join-Path $PSScriptRoot "09-prod-safe-benchmark.js")
    } else {
        $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
        & docker run --rm -v "${repoRoot}:/work" -e "BASE_URL=$BaseUrl" -e "MODE=$Mode" grafana/k6 run --summary-export="/work/loadtests/results/prod/prod-$Mode.json" /work/loadtests/09-prod-safe-benchmark.js
    }

    if (Test-Path $summaryPath) {
        return (Get-Content $summaryPath -Raw | ConvertFrom-Json)
    }
    return $null
}

function Get-Stat($Json, [string]$Metric, [string]$Stat) {
    if ($null -eq $Json -or $null -eq $Json.metrics) { return "N/A" }
    $m = $Json.metrics.PSObject.Properties[$Metric]
    if ($null -eq $m) { return "N/A" }
    $v = $m.Value.PSObject.Properties[$Stat]
    if ($null -eq $v) { return "N/A" }
    return [math]::Round([double]$v.Value, 2)
}

$rows = New-Object System.Collections.Generic.List[string]
$rows.Add("| Warm-up Probe (`/health/ready`) | 1st=${firstMs} ms | Warm=${warmMs} ms | - | Status=$($r2.status) |")

foreach ($m in @("cache_before", "cache_after", "compress_off", "compress_on", "search_like", "search_fts")) {
    $json = Invoke-ProdK6 $m
    $p50 = Get-Stat $json "http_req_duration" "med"
    $p95 = Get-Stat $json "http_req_duration" "p(95)"
    $rps = Get-Stat $json "http_reqs" "rate"
    $extra = if ($m -like "compress_*") { "AvgBytes=$(Get-Stat $json 'prod_payload_bytes' 'avg') B, TTFB p95=$(Get-Stat $json 'prod_ttfb_ms' 'p(95)') ms" } else { "TTFB p95=$(Get-Stat $json 'prod_ttfb_ms' 'p(95)') ms" }
    $rows.Add("| $m | $p50 ms | $p95 ms | $rps req/s | $extra |")
}

if ($IncludeWriteVerify) {
    $wv = Invoke-ProdK6 "write_verify"
    $p50 = Get-Stat $wv "http_req_duration" "med"
    $p95 = Get-Stat $wv "http_req_duration" "p(95)"
    $wins = Get-Stat $wv "prod_hold_wins" "count"
    $conflicts = Get-Stat $wv "prod_hold_conflicts" "count"
    $rows.Add("| write_verify (10 VUs + 5x Idempotency) | $p50 ms | $p95 ms | - | Wins=$wins, Conflicts=$conflicts (auto-cleaned) |")
}

Write-Host "`n=================================================================" -ForegroundColor Green
Write-Host "  LIVE PRODUCTION BENCHMARK SUMMARY ($BaseUrl)" -ForegroundColor Green
Write-Host "=================================================================" -ForegroundColor Green
$header = @(
    "| Production Probe | p50 | p95 | RPS | Notes |",
    "| :--- | :---: | :---: | :---: | :--- |"
)
$md = ($header + $rows) -join "`n"
Write-Host $md
$md | Out-File -FilePath (Join-Path $resultsDir "SUMMARY.md") -Encoding utf8
Write-Host "`nSaved production results to: $resultsDir" -ForegroundColor Cyan
