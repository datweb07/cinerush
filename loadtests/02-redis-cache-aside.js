import http from 'k6/http';
import { check } from 'k6';

// Benchmark #2: Redis Cache-Aside (+ Stampede Protection) vs Direct PostgreSQL
// Run BEFORE (DB only):
//   k6 run -e BASE_URL=http://localhost:5000 -e BYPASS_CACHE=true loadtests/02-redis-cache-aside.js
// Run AFTER (Redis Cache-Aside):
//   k6 run -e BASE_URL=http://localhost:5000 -e BYPASS_CACHE=false loadtests/02-redis-cache-aside.js

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const BYPASS_CACHE = __ENV.BYPASS_CACHE === 'true';

export const options = {
  scenarios: {
    steady_read: {
      executor: 'constant-vus',
      vus: 50,
      duration: '20s',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
  },
};

export default function () {
  const headers = BYPASS_CACHE ? { 'X-Cache-Bypass': 'true' } : {};
  const res = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing&page=1&pageSize=12`, { headers });

  check(res, {
    'status 200': (r) => r.status === 200,
    'has items': (r) => Array.isArray(r.json('items')),
  });
}
