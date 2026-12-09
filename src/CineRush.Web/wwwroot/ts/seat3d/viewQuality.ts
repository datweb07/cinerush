import type { RoomLayoutDto, RoomScreenGeometryDto, RoomSeatGeometryDto } from "./roomLayoutTypes";

export type ViewQualityKey = "optimal" | "good" | "too_close" | "too_far" | "off_axis";
export type ViewQualityTone = "green" | "yellow" | "red";

export interface ViewQualityThresholds {
  optimalFovMinDeg: number;
  optimalFovMaxDeg: number;
  goodFovMinDeg: number;
  goodFovMaxDeg: number;
  maxComfortableTiltDeg: number;
  maxComfortableLateralDeg: number;
}

/**
 * Reference thresholds informed by SMPTE EG-18 (minimum ~30 deg horizontal FOV,
 * vertical viewing angle <= 35 deg to top of screen) and THX recommendations
 * (~36-40 deg optimal horizontal FOV). Provided as helpful guidance only.
 */
export const DEFAULT_VIEW_THRESHOLDS: ViewQualityThresholds = {
  optimalFovMinDeg: 32,
  optimalFovMaxDeg: 46,
  goodFovMinDeg: 25,
  goodFovMaxDeg: 55,
  maxComfortableTiltDeg: 35,
  maxComfortableLateralDeg: 24,
};

export interface SeatViewMetrics {
  distanceM: number;
  horizontalFovDeg: number;
  lateralOffsetDeg: number;
  verticalTiltDeg: number;
  quality: ViewQualityKey;
  label: string;
  tone: ViewQualityTone;
}

export interface Vec3 {
  x: number;
  y: number;
  z: number;
}

export interface CameraPose {
  position: Vec3;
  target: Vec3;
}

const RAD_TO_DEG = 180 / Math.PI;

export function easeInOutCubic(t: number): number {
  const clamped = Math.max(0, Math.min(1, t));
  return clamped < 0.5 ? 4 * clamped * clamped * clamped : 1 - Math.pow(-2 * clamped + 2, 3) / 2;
}

export function lerp(a: number, b: number, t: number): number {
  return a + (b - a) * t;
}

export function computeArcPosition(from: Vec3, to: Vec3, t: number, arcLiftM: number): Vec3 {
  const e = easeInOutCubic(t);
  const arc = Math.sin(Math.PI * e) * arcLiftM;
  return {
    x: lerp(from.x, to.x, e),
    y: lerp(from.y, to.y, e) + arc,
    z: lerp(from.z, to.z, e),
  };
}

export function computeOverviewCamera(layout: RoomLayoutDto): CameraPose {
  const topRowY = Math.max(0, layout.totalRows - 1) * layout.riserHeightM;
  const backZ = layout.screen.distanceM + Math.max(1, layout.totalRows - 1) * layout.rowPitchM;
  return {
    position: {
      x: 0,
      y: Math.min(layout.roomHeightM - 0.8, topRowY + 4.4),
      z: Math.min(layout.roomDepthM - 0.5, backZ + 3.4),
    },
    target: {
      x: 0,
      y: layout.screen.bottomElevationM + layout.screen.heightM * 0.42,
      z: layout.screen.distanceM * 0.55,
    },
  };
}

export function computeSeatPovCamera(
  seat: RoomSeatGeometryDto,
  screen: RoomScreenGeometryDto,
  eyeHeightM: number
): CameraPose {
  return {
    position: {
      x: seat.x,
      y: seat.y + eyeHeightM,
      z: seat.z,
    },
    target: {
      x: 0,
      y: screen.bottomElevationM + screen.heightM * 0.5,
      z: 0,
    },
  };
}

export function computeSeatViewMetrics(
  seat: Pick<RoomSeatGeometryDto, "x" | "y" | "z">,
  screen: RoomScreenGeometryDto,
  eyeHeightM: number,
  thresholds: ViewQualityThresholds = DEFAULT_VIEW_THRESHOLDS
): SeatViewMetrics {
  const eyeY = seat.y + eyeHeightM;
  const screenCenterY = screen.bottomElevationM + screen.heightM * 0.5;
  const screenTopY = screen.bottomElevationM + screen.heightM;
  const z = Math.max(0.5, seat.z);

  const distanceM = Math.sqrt(seat.x * seat.x + (eyeY - screenCenterY) ** 2 + z * z);

  // Horizontal subtended angle between left edge (-W/2, 0) and right edge (+W/2, 0) from (x, z)
  const halfW = screen.widthM / 2;
  const angleLeft = Math.atan2(-halfW - seat.x, z);
  const angleRight = Math.atan2(halfW - seat.x, z);
  const horizontalFovDeg = Math.abs(angleRight - angleLeft) * RAD_TO_DEG;

  const lateralOffsetDeg = Math.abs(Math.atan2(seat.x, z)) * RAD_TO_DEG;
  const horizDistToCenter = Math.sqrt(seat.x * seat.x + z * z);
  const verticalTiltDeg = Math.atan2(screenTopY - eyeY, horizDistToCenter) * RAD_TO_DEG;

  let quality: ViewQualityKey = "good";
  let label = "Tốt";
  let tone: ViewQualityTone = "green";

  if (lateralOffsetDeg > thresholds.maxComfortableLateralDeg) {
    quality = "off_axis";
    label = "Lệch nhiều";
    tone = "red";
  } else if (
    horizontalFovDeg > thresholds.goodFovMaxDeg ||
    verticalTiltDeg > thresholds.maxComfortableTiltDeg
  ) {
    quality = "too_close";
    label = "Hơi gần";
    tone = "yellow";
  } else if (horizontalFovDeg < thresholds.goodFovMinDeg) {
    quality = "too_far";
    label = "Hơi xa";
    tone = "yellow";
  } else if (
    horizontalFovDeg >= thresholds.optimalFovMinDeg &&
    horizontalFovDeg <= thresholds.optimalFovMaxDeg &&
    lateralOffsetDeg <= thresholds.maxComfortableLateralDeg * 0.6
  ) {
    quality = "optimal";
    label = "Tối ưu";
    tone = "green";
  }

  return {
    distanceM: Number(distanceM.toFixed(1)),
    horizontalFovDeg: Math.round(horizontalFovDeg),
    lateralOffsetDeg: Math.round(lateralOffsetDeg),
    verticalTiltDeg: Math.round(verticalTiltDeg),
    quality,
    label,
    tone,
  };
}

export function findAdjacentSeat<
  T extends Pick<RoomSeatGeometryDto, "rowIndex" | "colNumber" | "showtimeSeatId">,
>(seats: readonly T[], current: T, direction: "left" | "right" | "up" | "down"): T | null {
  if (direction === "left" || direction === "right") {
    const sameRow = seats
      .filter((s) => s.rowIndex === current.rowIndex)
      .sort((a, b) => a.colNumber - b.colNumber);
    const idx = sameRow.findIndex((s) => s.showtimeSeatId === current.showtimeSeatId);
    if (idx < 0) return null;
    const nextIdx = direction === "left" ? idx - 1 : idx + 1;
    return sameRow[nextIdx] ?? null;
  }

  // Up = closer to screen (rowIndex - 1), Down = further back (rowIndex + 1)
  const targetRow = direction === "up" ? current.rowIndex - 1 : current.rowIndex + 1;
  const candidates = seats.filter((s) => s.rowIndex === targetRow);
  if (candidates.length === 0) return null;

  let best = candidates[0];
  let bestDist = Math.abs(best.colNumber - current.colNumber);
  for (const c of candidates) {
    const d = Math.abs(c.colNumber - current.colNumber);
    if (d < bestDist) {
      best = c;
      bestDist = d;
    }
  }
  return best;
}
