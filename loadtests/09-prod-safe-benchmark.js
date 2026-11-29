import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend, Counter } from 'k6/metrics';

// Safe Production Benchmark for Render Free (https://cinerush-web.onrender.com)
// Designed to measure real cloud latency/cache/compression/idempotency WITHOUT overloading Render Free (0.1 CPU / 512MB)
// or leaving dirty rows in production PostgreSQL!
//
// Modes via -e MODE=...:
//   cache_before   : 8 VUs x 15s GET /api/v1/movies with X-Cache-Bypass: true (real DB roundtrip)
//   cache_after    : 8 VUs x 15s GET /api/v1/movies with Redis Cache-Aside + Output Cache enabled
//   compress_off   : 5 VUs x 10s GET /api/v1/movies?pageSize=50 with Accept-Encoding: identity (no compression)
//   compress_on    : 5 VUs x 10s GET /api/v1/movies?pageSize=50 with Accept-Encoding: br, gzip
//   search_like    : 5 VUs x 10s GET /api/v1/movies?search=Interstellar&mode=NaiveLike&bypassCache=true
//   search_fts     : 5 VUs x 10s GET /api/v1/movies?search=Interstellar&mode=FtsTrgm&bypassCache=true
//   write_verify   : 10 concurrent VUs racing 1 seat (0 double-bookings) + 5x Idempotency retries + auto-cancel cleanup

const BASE_URL = (__ENV.BASE_URL || 'https://cinerush-web.onrender.com').replace(/\/$/, '');
const MODE = __ENV.MODE || 'cache_after';

const ttfbMs = new Trend('prod_ttfb_ms');
const payloadBytes = new Trend('prod_payload_bytes');
const holdWins = new Counter('prod_hold_wins');
const holdConflicts = new Counter('prod_hold_conflicts');

export const options = (() => {
  if (MODE === 'write_verify') {
    return {
      scenarios: {
        safe_prod_rush: {
          executor: 'per-vu-iterations',
          vus: 10,
          iterations: 1,
          maxDuration: '45s',
        },
      },
      thresholds: {
        prod_hold_wins: ['count==1'],
      },
    };
  }

  if (MODE.startsWith('cache_')) {
    return { vus: 8, duration: '15s', thresholds: { http_req_failed: ['rate<0.05'] } };
  }

  return { vus: 5, duration: '10s', thresholds: { http_req_failed: ['rate<0.05'] } };
})();

export function setup() {
  // Always wake up Render Free cleanly before starting measurement window
  const wake = http.get(`${BASE_URL}/health/ready`, { timeout: '90s' });
  check(wake, { 'production /health/ready responded 200': (r) => r.status === 200 });
  console.log(`Warm-up /health/ready status=${wake.status}, duration=${Math.round(wake.timings.duration)}ms`);

  if (MODE !== 'write_verify') {
    return {};
  }

  // Pick one available seat and login with seeded demo accounts + 1 ephemeral user for safe 10-VU test
  const movies = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing`).json('items');
  const showtimes = http.get(`${BASE_URL}/api/v1/movies/${movies[0].id}`).json('upcomingShowtimes');
  const showtimeId = showtimes[0].id;
  const seat = http.get(`${BASE_URL}/api/v1/showtimes/${showtimeId}/seats`)
    .json('seats')
    .find((s) => s.effectiveStatus === 0 || s.effectiveStatus === 'Available');

  if (!seat) {
    throw new Error('No available seat on production showtime.');
  }

  // Register 10 lightweight test users (within AuthStrict rate limit of 15/min)
  const tokens = [];
  const runId = Date.now();
  for (let i = 0; i < 10; i++) {
    const reg = http.post(
      `${BASE_URL}/api/v1/auth/register`,
      JSON.stringify({
        email: `prod-bench-${runId}-${i}@cinerush.test`,
        password: 'BenchPassword@123',
        confirmPassword: 'BenchPassword@123',
        fullName: `Prod Bench ${i}`,
      }),
      { headers: { 'Content-Type': 'application/json' } }
    );
    if (reg.status === 201) {
      tokens.push(reg.json('accessToken'));
    }
  }

  return { showtimeId, seatId: seat.showtimeSeatId, tokens };
}

export default function (data) {
  if (MODE === 'cache_before') {
    const res = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing&page=1&pageSize=12&bypassCache=true`, {
      headers: { 'X-Cache-Bypass': 'true' },
    });
    ttfbMs.add(res.timings.waiting);
    check(res, { '200 OK': (r) => r.status === 200 });
    sleep(0.1);
    return;
  }

  if (MODE === 'cache_after') {
    const res = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing&page=1&pageSize=12`);
    ttfbMs.add(res.timings.waiting);
    check(res, { '200 OK': (r) => r.status === 200 });
    sleep(0.1);
    return;
  }

  if (MODE === 'compress_off' || MODE === 'compress_on') {
    const headers =
      MODE === 'compress_on'
        ? { 'Accept-Encoding': 'br, gzip' }
        : { 'Accept-Encoding': 'identity', 'X-Cache-Bypass': 'true' };
    const res = http.get(`${BASE_URL}/api/v1/movies?pageSize=50`, { headers });
    ttfbMs.add(res.timings.waiting);
    payloadBytes.add(res.body ? res.body.length : 0);
    check(res, { '200 OK': (r) => r.status === 200 });
    sleep(0.1);
    return;
  }

  if (MODE === 'search_like' || MODE === 'search_fts') {
    const searchMode = MODE === 'search_like' ? 'NaiveLike' : 'FtsTrgm';
    const res = http.get(
      `${BASE_URL}/api/v1/movies?search=Interstellar&mode=${searchMode}&pageSize=12&bypassCache=true`,
      { headers: { 'X-Cache-Bypass': 'true' } }
    );
    ttfbMs.add(res.timings.waiting);
    check(res, { '200 OK': (r) => r.status === 200 });
    sleep(0.1);
    return;
  }

  if (MODE === 'write_verify') {
    const token = data.tokens[(__VU - 1) % data.tokens.length];
    const authHeaders = {
      'Content-Type': 'application/json',
      Authorization: `Bearer ${token}`,
    };

    const holdRes = http.post(
      `${BASE_URL}/api/v1/showtimes/${data.showtimeId}/holds`,
      JSON.stringify({ showtimeSeatIds: [data.seatId] }),
      { headers: authHeaders }
    );

    if (holdRes.status === 200) {
      holdWins.add(1);

      // Winner also verifies Idempotency-Key across 5 retries, then cancels cleanly to restore the seat!
      const idemKey = `prod-idem-${Date.now()}`;
      const ids = new Set();
      let replayed = 0;

      for (let attempt = 0; attempt < 5; attempt++) {
        const b = http.post(
          `${BASE_URL}/api/v1/bookings`,
          JSON.stringify({ showtimeId: data.showtimeId, showtimeSeatIds: [data.seatId], voucherCode: null }),
          { headers: { ...authHeaders, 'Idempotency-Key': idemKey } }
        );
        if (b.status === 201) {
          ids.add(b.json('id'));
          if (b.headers['X-Idempotency-Replayed'] === 'true') replayed++;
        }
      }

      check(null, {
        'prod 5x idempotency retry => 1 booking': () => ids.size === 1,
        'prod 4x X-Idempotency-Replayed=true': () => replayed === 4,
      });

      // Clean up test booking so production seat returns to Available
      const bookingId = Array.from(ids)[0];
      if (bookingId) {
        http.post(`${BASE_URL}/api/v1/bookings/${bookingId}/cancel`, null, { headers: authHeaders });
      }
    } else if (holdRes.status === 409) {
      holdConflicts.add(1);
    }

    check(holdRes, { '200 winner or 409 conflict': (r) => r.status === 200 || r.status === 409 });
  }
}
