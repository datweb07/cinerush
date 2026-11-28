import http from 'k6/http';
import { check } from 'k6';
import { Trend } from 'k6/metrics';

// Benchmark #3: Sync inline post-checkout (QR + Email) vs Async RabbitMQ Queue
// Tip: Start app with Email__SimulatedHttpDelayMs=250 (realistic external HTTP email API latency)
//      and RateLimiting__Enabled=false so both modes measure identical work!
//
// BEFORE (Sync):
//   k6 run -e BASE_URL=http://localhost:5000 -e MODE=sync loadtests/03-queue-sync-vs-async.js
// AFTER (Async via RabbitMQ):
//   k6 run -e BASE_URL=http://localhost:5000 -e MODE=async loadtests/03-queue-sync-vs-async.js

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const MODE = __ENV.MODE || 'async';

const paymentLatencyMs = new Trend('payment_complete_duration_ms');

export const options = {
  vus: 1,
  iterations: 15,
};

export function setup() {
  const email = `queue-bench-${Date.now()}@cinerush.bench`;
  const reg = http.post(
    `${BASE_URL}/api/v1/auth/register`,
    JSON.stringify({
      email,
      password: 'BenchPassword@123',
      confirmPassword: 'BenchPassword@123',
      fullName: 'Queue Bench User',
    }),
    { headers: { 'Content-Type': 'application/json' } }
  );
  const token = reg.json('accessToken');

  const movies = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing`).json('items');
  const showtimes = http.get(`${BASE_URL}/api/v1/movies/${movies[0].id}`).json('upcomingShowtimes');
  const showtimeId = showtimes[0].id;
  const availableSeats = http.get(`${BASE_URL}/api/v1/showtimes/${showtimeId}/seats`)
    .json('seats')
    .filter((s) => s.effectiveStatus === 0 || s.effectiveStatus === 'Available')
    .map((s) => s.showtimeSeatId);

  return { token, showtimeId, availableSeats };
}

export default function (data) {
  const seatId = data.availableSeats[__ITER];
  if (!seatId) return;

  const headers = {
    'Content-Type': 'application/json',
    Authorization: `Bearer ${data.token}`,
  };

  const hold = http.post(
    `${BASE_URL}/api/v1/showtimes/${data.showtimeId}/holds`,
    JSON.stringify({ showtimeSeatIds: [seatId] }),
    { headers }
  );
  if (hold.status !== 200) return;

  const booking = http.post(
    `${BASE_URL}/api/v1/bookings`,
    JSON.stringify({ showtimeId: data.showtimeId, showtimeSeatIds: [seatId], voucherCode: null }),
    { headers: { ...headers, 'Idempotency-Key': `qbook-${Date.now()}-${__ITER}` } }
  );
  if (booking.status !== 201) return;

  const bookingId = booking.json('id');
  const pay = http.post(
    `${BASE_URL}/api/v1/payments/mock/complete`,
    JSON.stringify({ bookingId, succeed: true }),
    {
      headers: {
        ...headers,
        'Idempotency-Key': `qpay-${bookingId}`,
        'X-PostCheckout-Mode': MODE,
      },
    }
  );

  paymentLatencyMs.add(pay.timings.duration);
  check(pay, { 'payment confirmed 200': (r) => r.status === 200 });
}
