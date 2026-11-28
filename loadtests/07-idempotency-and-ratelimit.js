import http from 'k6/http';
import { check } from 'k6';

// Usage:
//   k6 run -e BASE_URL=http://localhost:5000 loadtests/07-idempotency-and-ratelimit.js

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';

export const options = {
  vus: 1,
  iterations: 1,
};

export default function () {
  const email = `idem-k6-${Date.now()}@cinerush.bench`;
  const reg = http.post(
    `${BASE_URL}/api/v1/auth/register`,
    JSON.stringify({
      email,
      password: 'BenchPassword@123',
      confirmPassword: 'BenchPassword@123',
      fullName: 'Idempotency Bench User',
    }),
    { headers: { 'Content-Type': 'application/json' } }
  );
  check(reg, { 'registered user': (r) => r.status === 201 });
  const token = reg.json('accessToken');

  const movies = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing`).json('items');
  const showtimes = http.get(`${BASE_URL}/api/v1/movies/${movies[0].id}`).json('upcomingShowtimes');
  const showtimeId = showtimes[0].id;
  const seat = http.get(`${BASE_URL}/api/v1/showtimes/${showtimeId}/seats`)
    .json('seats')
    .find((s) => s.effectiveStatus === 0 || s.effectiveStatus === 'Available');

  const authHeaders = {
    'Content-Type': 'application/json',
    Authorization: `Bearer ${token}`,
  };

  const holdRes = http.post(
    `${BASE_URL}/api/v1/showtimes/${showtimeId}/holds`,
    JSON.stringify({ showtimeSeatIds: [seat.showtimeSeatId] }),
    { headers: authHeaders }
  );
  check(holdRes, { 'seat held': (r) => r.status === 200 });

  // 1. Retry POST /api/v1/bookings 10 times with the SAME Idempotency-Key
  const idemKey = `k6-retry-${Date.now()}`;
  const bookingIds = new Set();
  let replayHeaders = 0;

  for (let i = 0; i < 10; i++) {
    const res = http.post(
      `${BASE_URL}/api/v1/bookings`,
      JSON.stringify({ showtimeId, showtimeSeatIds: [seat.showtimeSeatId], voucherCode: null }),
      { headers: { ...authHeaders, 'Idempotency-Key': idemKey } }
    );
    check(res, { 'retry returned 201': (r) => r.status === 201 });
    bookingIds.add(res.json('id'));
    if (res.headers['X-Idempotency-Replayed'] === 'true') {
      replayHeaders++;
    }
  }

  check(null, {
    '10 retries produced exactly 1 unique bookingId': () => bookingIds.size === 1,
    '9 responses marked X-Idempotency-Replayed=true': () => replayHeaders === 9,
  });

  // 2. Verify Rate Limiter triggers 429 after burst
  let saw429 = false;
  for (let i = 0; i < 40; i++) {
    const r = http.post(
      `${BASE_URL}/api/v1/showtimes/${showtimeId}/holds`,
      JSON.stringify({ showtimeSeatIds: [seat.showtimeSeatId] }),
      { headers: authHeaders }
    );
    if (r.status === 429) {
      saw429 = true;
      break;
    }
  }

  check(null, {
    'rate limiter enforced 429 Too Many Requests': () => saw429,
  });
}
