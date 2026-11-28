import http from 'k6/http';
import { check } from 'k6';
import { Trend } from 'k6/metrics';

// Benchmark #8: Output Caching & Response Compression (TTFB + Payload bytes)
// Run WITHOUT Output Cache & Compression:
//   k6 run -e BASE_URL=http://localhost:5000 -e OPTIMIZED=false loadtests/08-output-cache-compression.js
// Run WITH Output Cache & Brotli/Gzip Compression:
//   k6 run -e BASE_URL=http://localhost:5000 -e OPTIMIZED=true loadtests/08-output-cache-compression.js

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const OPTIMIZED = __ENV.OPTIMIZED !== 'false';

const ttfbMs = new Trend('ttfb_waiting_ms');
const bodyBytes = new Trend('response_body_bytes');

export const options = {
  vus: 30,
  duration: '15s',
};

export default function () {
  const headers = OPTIMIZED
    ? { 'Accept-Encoding': 'br, gzip' }
    : { 'Accept-Encoding': 'identity', 'X-Cache-Bypass': 'true' };

  const res = http.get(`${BASE_URL}/api/v1/movies?pageSize=50`, { headers });

  ttfbMs.add(res.timings.waiting);
  bodyBytes.add(res.body ? res.body.length : 0);

  check(res, {
    'status 200': (r) => r.status === 200,
  });
}
