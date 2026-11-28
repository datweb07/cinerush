import http from 'k6/http';
import { check } from 'k6';

// Benchmark #4: Search on >= 100k rows — NaiveLike vs FtsTrgm (seed 100k rows first via docs/sql/benchmark-db-queries.sql)
// Run BEFORE (NaiveLike):
//   k6 run -e BASE_URL=http://localhost:5000 -e MODE=NaiveLike loadtests/04-search-like-vs-fts.js
// Run AFTER (FtsTrgm):
//   k6 run -e BASE_URL=http://localhost:5000 -e MODE=FtsTrgm loadtests/04-search-like-vs-fts.js

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const MODE = __ENV.MODE || 'FtsTrgm';
const QUERIES = ['Interstellar', 'Saigon', 'Christopher', 'Horizon', 'Runner'];

export const options = {
  vus: 20,
  duration: '15s',
  thresholds: {
    http_req_failed: ['rate<0.01'],
  },
};

export default function () {
  const q = QUERIES[(__VU + __ITER) % QUERIES.length];
  // Always bypass cache here so we measure genuine PostgreSQL query execution speed
  const res = http.get(
    `${BASE_URL}/api/v1/movies?search=${encodeURIComponent(q)}&mode=${MODE}&pageSize=12&bypassCache=true`,
    { headers: { 'X-Cache-Bypass': 'true' } }
  );

  check(res, {
    'status 200': (r) => r.status === 200,
  });
}
