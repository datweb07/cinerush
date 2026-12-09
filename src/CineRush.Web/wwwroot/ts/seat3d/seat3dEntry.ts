import type { SeatStore } from "../state/seatStore";
import { CinemaScene3d } from "./cinemaScene3d";
import type { RoomLayoutDto, RoomSeatGeometryDto } from "./roomLayoutTypes";
import { computeSeatViewMetrics, findAdjacentSeat, type SeatViewMetrics } from "./viewQuality";

export interface MountSeat3dParams {
  container: HTMLElement;
  showtimeId: string;
  seatStore: SeatStore;
  initialSeatCode?: string | null;
  onIntroStateChange?: (playing: boolean) => void;
  onPreviewSeatChange?: (seat: RoomSeatGeometryDto | null, metrics: SeatViewMetrics | null) => void;
  onSeatDoubleClick?: (seat: RoomSeatGeometryDto) => void;
  onSeatHover?: (seat: RoomSeatGeometryDto | null, clientX: number, clientY: number) => void;
  onContextLost?: () => void;
}

export interface Seat3dController {
  skipIntro(): void;
  setPaused(paused: boolean): void;
  flyToOverview(): void;
  flyToSeatByCode(seatCode: string, instant?: boolean): boolean;
  stepSeat(direction: "left" | "right" | "up" | "down"): boolean;
  getPreviewSeat(): RoomSeatGeometryDto | null;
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

  const deepLinkCode = params.initialSeatCode?.trim().toUpperCase() || null;
  const deepLinkSeat = deepLinkCode
    ? (layout.seats.find((s) => s.seatCode.toUpperCase() === deepLinkCode) ?? null)
    : null;

  const introKey = `cinerush_3d_intro_${params.showtimeId}`;
  let alreadyPlayed = Boolean(deepLinkSeat);
  try {
    if (window.sessionStorage.getItem(introKey) === "1") {
      alreadyPlayed = true;
    }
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
    onPreviewSeatChange: (seat) => {
      const metrics = seat ? computeSeatViewMetrics(seat, layout.screen, layout.eyeHeightM) : null;
      params.onPreviewSeatChange?.(seat, metrics);
    },
    onSeatDoubleClick: params.onSeatDoubleClick,
    onSeatHover: params.onSeatHover,
    onContextLost: params.onContextLost,
  });

  if (deepLinkSeat) {
    scene.flyToSeat(deepLinkSeat, true);
  }

  return {
    skipIntro: () => scene.skipIntro(),
    setPaused: (paused) => scene.setPaused(paused),
    flyToOverview: () => scene.flyToOverview(),
    flyToSeatByCode: (seatCode, instant = false) => {
      const target = layout.seats.find(
        (s) => s.seatCode.toUpperCase() === seatCode.trim().toUpperCase()
      );
      if (!target) return false;
      scene.flyToSeat(target, instant);
      return true;
    },
    stepSeat: (direction) => {
      const current = scene.getPreviewSeat();
      if (!current) return false;
      const next = findAdjacentSeat(layout.seats, current, direction);
      if (!next) return false;
      scene.flyToSeat(next);
      return true;
    },
    getPreviewSeat: () => scene.getPreviewSeat(),
    getStats: () => scene.getStats(),
    dispose: () => scene.dispose(),
  };
}
