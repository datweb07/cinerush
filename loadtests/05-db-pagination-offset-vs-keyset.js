import http from 'k6/http';
import { check } from 'k6';

// Benchmark #5: Deep Offset Pagination vs Keyset (Cursor) Pagination on 100k movies
// Seed 100k rows first via docs/sql/benchmark-db-queries.sql
//
// BEFORE (Deep Offset page=2000):
//   k6 run -e BASE_URL=http://localhost:5000 -e MODE=offset -e PAGE=2000 loadtests/05-db-pagination-offset-vs-keyset.js
// AFTER (Keyset Cursor seek):
//   k6 run -e BASE_URL=http://localhost:5000 -e MODE=keyset loadtests/05-db-pagination-offset-vs-keyset.js

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const MODE = __ENV.MODE || 'keyset';
const PAGE = Number(__ENV.PAGE || 2000);

export const options = {
  vus: 20,
  duration: '15s',
  thresholds: {
    http_req_failed: ['rate<0.01'],
  },
};

export function setup() {
  if (MODE === 'keyset') {
    const first = http.get(`${BASE_URL}/api/v1/movies/cursor?status=NowShowing&pageSize=12&bypassCache=true`, {
      headers: { 'X-Cache-Bypass': 'true' },
    });
    return { cursor: first.json('nextCursor') || '' };
  }
  return { cursor: '' };
}

export default function (data) {
  const url =
    MODE === 'offset'
      ? `${BASE_URL}/api/v1/movies?status=NowShowing&page=${PAGE}&pageSize=12&bypassCache=true`
      : `${BASE_URL}/api/v1/movies/cursor?status=NowShowing&cursor=${encodeURIComponent(data.cursor)}&pageSize=12&bypassCache=true`;

  const res = http.get(url, { headers: { 'X-Cache-Bypass': 'true' } });
  check(res, { 'status 200': (r) => r.status === 200 });
}
