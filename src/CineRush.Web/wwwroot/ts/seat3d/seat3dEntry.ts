import type { SeatStore } from "../state/seatStore";
import { CinemaScene3d } from "./cinemaScene3d";
import type { RoomLayoutDto, RoomSeatGeometryDto } from "./roomLayoutTypes";
import { computeSeatViewMetrics, type SeatViewMetrics } from "./viewQuality";

export interface MountSeat3dParams {
  container: HTMLElement;
  showtimeId: string;
  seatStore: SeatStore;
  onIntroStateChange?: (playing: boolean) => void;
  onSeatClick?: (seat: RoomSeatGeometryDto, metrics: SeatViewMetrics) => void;
  onSeatHover?: (seat: RoomSeatGeometryDto | null, clientX: number, clientY: number) => void;
  onContextLost?: () => void;
}

export interface Seat3dController {
  skipIntro(): void;
  setPaused(paused: boolean): void;
  getStats(): { triangles: number; drawCalls: number };
  dispose(): void;
}

export async function mountSeat3d(params: MountSeat3dParams): Promise<Seat3dController> {
  const res = await fetch(
    `/api/v1/showtimes/${encodeURIComponent(params.showtimeId)}/room-layout`,
    { headers: { Accept: "application/json" } }
  );
  if (!res.ok) {
    throw new Error(`Không thể tải dữ liệu phòng chiếu 3D (HTTP ${res.status}).`);
  }
  const layout = (await res.json()) as RoomLayoutDto;

  const introKey = `cinerush_3d_intro_${params.showtimeId}`;
  let alreadyPlayed = false;
  try {
    alreadyPlayed = window.sessionStorage.getItem(introKey) === "1";
    window.sessionStorage.setItem(introKey, "1");
  } catch {
    // Ignore storage errors
  }

  const scene = new CinemaScene3d({
    container: params.container,
    layout,
    seatStore: params.seatStore,
    skipIntroInitially: alreadyPlayed,
    onIntroStateChange: params.onIntroStateChange,
    onSeatClick: (seat) => {
      const metrics = computeSeatViewMetrics(seat, layout.screen, layout.eyeHeightM);
      params.onSeatClick?.(seat, metrics);
    },
    onSeatHover: params.onSeatHover,
    onContextLost: params.onContextLost,
  });

  return {
    skipIntro: () => scene.skipIntro(),
    setPaused: (paused) => scene.setPaused(paused),
    getStats: () => scene.getStats(),
    dispose: () => scene.dispose(),
  };
}
