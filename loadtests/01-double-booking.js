import http from 'k6/http';
import { check } from 'k6';
import { Counter } from 'k6/metrics';

// Usage:
//   k6 run -e BASE_URL=http://localhost:5000 -e STRATEGY=OptimisticConcurrency -e VUS=500 loadtests/01-double-booking.js
// Note: Temporarily set RateLimiting__Enabled=false when benchmarking raw seat lock concurrency.

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const STRATEGY = __ENV.STRATEGY || 'OptimisticConcurrency';
const VUS = Number(__ENV.VUS || 500);

const holdWins = new Counter('hold_wins');
const holdConflicts = new Counter('hold_conflicts');
const holdOtherErrors = new Counter('hold_other_errors');

export const options = {
  scenarios: {
    seat_rush: {
      executor: 'per-vu-iterations',
      vus: VUS,
      iterations: 1,
      maxDuration: '60s',
    },
  },
  thresholds: {
    // Exactly 1 winner across all VUs = 0 double-bookings!
    hold_wins: ['count==1'],
    hold_other_errors: ['count==0'],
  },
};

export function setup() {
  // 1. Discover an active showtime and pick one currently available seat
  const moviesRes = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing`);
  const movies = moviesRes.json('items');
  if (!movies || movies.length === 0) {
    throw new Error('No NowShowing movies found. Ensure dev seed ran.');
  }

  const detailRes = http.get(`${BASE_URL}/api/v1/movies/${movies[0].id}`);
  const showtimes = detailRes.json('upcomingShowtimes');
  if (!showtimes || showtimes.length === 0) {
    throw new Error('No upcoming showtimes found.');
  }
  const showtimeId = showtimes[0].id;

  const seatMapRes = http.get(`${BASE_URL}/api/v1/showtimes/${showtimeId}/seats`);
  const availableSeat = seatMapRes.json('seats').find((s) => s.effectiveStatus === 0 || s.effectiveStatus === 'Available');
  if (!availableSeat) {
    throw new Error('No available seat found for this showtime.');
  }

  // 2. Register a pool of distinct users so VUs truly compete as different customers
  const userPoolSize = Math.min(VUS, 100);
  const tokens = [];
  const runId = Date.now();
  for (let i = 0; i < userPoolSize; i++) {
    const email = `k6-${runId}-${i}@cinerush.bench`;
    const reg = http.post(
      `${BASE_URL}/api/v1/auth/register`,
      JSON.stringify({
        email,
        password: 'BenchPassword@123',
        confirmPassword: 'BenchPassword@123',
        fullName: `Bench User ${i}`,
      }),
      { headers: { 'Content-Type': 'application/json' } }
    );
    if (reg.status === 201) {
      tokens.push(reg.json('accessToken'));
    }
  }

  if (tokens.length === 0) {
    throw new Error('Failed to register benchmark users. Disable RateLimiting__Enabled=false for raw lock benchmark.');
  }

  console.log(`Target Showtime=${showtimeId}, Seat=${availableSeat.showtimeSeatId} (${availableSeat.seatCode}), Strategy=${STRATEGY}, VUs=${VUS}`);
  return { showtimeId, seatId: availableSeat.showtimeSeatId, tokens };
}

export default function (data) {
  const token = data.tokens[(__VU - 1) % data.tokens.length];
  const res = http.post(
    `${BASE_URL}/api/v1/showtimes/${data.showtimeId}/holds`,
    JSON.stringify({ showtimeSeatIds: [data.seatId] }),
    {
      headers: {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${token}`,
        'X-Lock-Strategy': STRATEGY,
      },
    }
  );

  if (res.status === 200) {
    holdWins.add(1);
  } else if (res.status === 409) {
    holdConflicts.add(1);
  } else {
    holdOtherErrors.add(1);
  }

  check(res, {
    'status is 200 (winner) or 409 (conflict)': (r) => r.status === 200 || r.status === 409,
  });
}
