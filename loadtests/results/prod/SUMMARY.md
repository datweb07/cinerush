| Production Probe | p50 | p95 | RPS | Notes |
| :--- | :---: | :---: | :---: | :--- |
| Warm-up Probe (/health/ready) | 1st=1206 ms | Warm=513 ms | - | Status=Healthy |
| cache_before | 562.61 ms | 884.03 ms | 10.07 req/s | TTFB p95=884.16 ms |
| cache_after | 198.76 ms | 273.67 ms | 23.1 req/s | TTFB p95=259.93 ms |
| compress_off | 196.64 ms | 404.3 ms | 14.61 req/s | AvgBytes=210 B, TTFB p95=404.14 ms |
| compress_on | 193.84 ms | 247.02 ms | 14.89 req/s | AvgBytes=210 B, TTFB p95=243.24 ms |
| search_like | 557.44 ms | 870.66 ms | 7.23 req/s | TTFB p95=872.49 ms |
| search_fts | 655.24 ms | 825.46 ms | 5.8 req/s | TTFB p95=815.64 ms |
| write_verify (10 VUs + 5x Idempotency) | 3482.85 ms | 4161.21 ms | - | Wins=1, Conflicts=9 (auto-cleaned) |
