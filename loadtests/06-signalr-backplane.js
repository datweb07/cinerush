import http from 'k6/http';
import ws from 'k6/ws';
import { check } from 'k6';
import { Trend, Counter } from 'k6/metrics';

// Benchmark #6: SignalR + Redis Backplane concurrent connections & broadcast latency
// Usage:
//   k6 run -e BASE_URL=http://localhost:8088 -e WS_URL=ws://localhost:8088 -e VUS=100 loadtests/06-signalr-backplane.js

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5000';
const WS_URL = __ENV.WS_URL || BASE_URL.replace(/^http/, 'ws');
const VUS = Number(__ENV.VUS || 50);
const RECORD_SEP = '\x1e';

const broadcastLatencyMs = new Trend('signalr_broadcast_latency_ms');
const messagesReceived = new Counter('signalr_seats_updated_received');

export const options = {
  scenarios: {
    viewers: {
      executor: 'constant-vus',
      vus: VUS,
      duration: '20s',
    },
  },
};

export function setup() {
  const movies = http.get(`${BASE_URL}/api/v1/movies?status=NowShowing`).json('items');
  const showtimes = http.get(`${BASE_URL}/api/v1/movies/${movies[0].id}`).json('upcomingShowtimes');
  return { showtimeId: showtimes[0].id };
}

export default function (data) {
  const negotiate = http.post(`${BASE_URL}/hubs/seats/negotiate?negotiateVersion=1`);
  check(negotiate, { 'signalr negotiate 200': (r) => r.status === 200 });
  const connToken = negotiate.json('connectionToken');

  const url = `${WS_URL}/hubs/seats?id=${encodeURIComponent(connToken)}`;
  const res = ws.connect(url, {}, (socket) => {
    socket.on('open', () => {
      // SignalR JSON Hub Protocol handshake
      socket.send(JSON.stringify({ protocol: 'json', version: 1 }) + RECORD_SEP);
    });

    let joined = false;
    socket.on('message', (raw) => {
      const frames = raw.split(RECORD_SEP).filter(Boolean);
      for (const frame of frames) {
        const msg = JSON.parse(frame);
        if (!joined && Object.keys(msg).length === 0) {
          joined = true;
          socket.send(
            JSON.stringify({
              type: 1,
              target: 'JoinShowtime',
              arguments: [data.showtimeId],
            }) + RECORD_SEP
          );
        } else if (msg.type === 1 && msg.target === 'SeatsUpdated' && msg.arguments?.length) {
          const payload = msg.arguments[0];
          const latency = Math.max(0, Date.now() - Date.parse(payload.sentAtUtc));
          broadcastLatencyMs.add(latency);
          messagesReceived.add(1);
        }
      }
    });

    socket.setTimeout(() => {
      socket.close();
    }, 15000);
  });

  check(res, { 'websocket upgraded 101': (r) => r && r.status === 101 });
}
