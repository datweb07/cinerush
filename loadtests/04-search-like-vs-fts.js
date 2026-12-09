import http from 'k6/http';
import { check } from 'k6';

// Benchmark #4: Search on >= 100k rows - NaiveLike vs Postgres FtsTrgm vs Elasticsearch (local)
// 1. Seed 100k movies: Get-Content docs/sql/benchmark-db-queries.sql | docker exec -i cinerush-postgres psql -U cinerush -d cinerush
// 2. For Elasticsearch mode: docker compose -f docker-compose.observability.yml --profile bench up -d elasticsearch
//    and POST /api/v1/benchmark/elasticsearch/reindex (as Admin with Elasticsearch__Url=http://localhost:9200)
//
// Run NaiveLike:     k6 run -e BASE_URL=http://localhost:5000 -e MODE=NaiveLike loadtests/04-search-like-vs-fts.js
// Run FtsTrgm:       k6 run -e BASE_URL=http://localhost:5000 -e MODE=FtsTrgm loadtests/04-search-like-vs-fts.js
// Run Elasticsearch: k6 run -e BASE_URL=http://localhost:5000 -e MODE=Elasticsearch loadtests/04-search-like-vs-fts.js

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

  const url =
    MODE.toLowerCase() === 'elasticsearch'
      ? `${BASE_URL}/api/v1/benchmark/elasticsearch/search?q=${encodeURIComponent(q)}&pageSize=12`
      : `${BASE_URL}/api/v1/movies?search=${encodeURIComponent(q)}&mode=${MODE}&pageSize=12&bypassCache=true`;

  const res = http.get(url, { headers: { 'X-Cache-Bypass': 'true' } });

  check(res, {
    'status 200': (r) => r.status === 200,
  });
}
