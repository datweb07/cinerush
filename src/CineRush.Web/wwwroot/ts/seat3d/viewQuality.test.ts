import { describe, expect, it } from "vitest";
import {
  computeArcPosition,
  computeSeatViewMetrics,
  easeInOutCubic,
  findAdjacentSeat,
} from "./viewQuality";
import type { RoomScreenGeometryDto } from "./roomLayoutTypes";

const sampleScreen: RoomScreenGeometryDto = {
  widthM: 10.0,
  heightM: 4.5,
  curvature: 0,
  distanceM: 4.0,
  bottomElevationM: 1.2,
  aspectRatio: 2.22,
};

describe("viewQuality pure 3D geometry helpers", () => {
  it("rates a centered mid-room seat as optimal", () => {
    const metrics = computeSeatViewMetrics({ x: 0, y: 1.0, z: 14.0 }, sampleScreen, 1.12);
    expect(metrics.quality).toBe("optimal");
    expect(metrics.label).toBe("Tối ưu");
    expect(metrics.tone).toBe("green");
    expect(metrics.horizontalFovDeg).toBeGreaterThanOrEqual(32);
    expect(metrics.horizontalFovDeg).toBeLessThanOrEqual(46);
  });

  it("rates a very close front-row seat as too_close", () => {
    const metrics = computeSeatViewMetrics({ x: 0, y: 0, z: 3.5 }, sampleScreen, 1.12);
    expect(metrics.quality).toBe("too_close");
    expect(metrics.label).toBe("Hơi gần");
    expect(metrics.tone).toBe("yellow");
  });

  it("rates a far back seat as too_far", () => {
    const metrics = computeSeatViewMetrics({ x: 0, y: 3.5, z: 28.0 }, sampleScreen, 1.12);
    expect(metrics.quality).toBe("too_far");
    expect(metrics.label).toBe("Hơi xa");
  });

  it("rates a far-side seat as off_axis", () => {
    const metrics = computeSeatViewMetrics({ x: 6.5, y: 0.6, z: 8.0 }, sampleScreen, 1.12);
    expect(metrics.quality).toBe("off_axis");
    expect(metrics.label).toBe("Lệch nhiều");
    expect(metrics.tone).toBe("red");
  });

  it("computes smooth arc interpolation lifting camera in the middle", () => {
    const start = { x: 0, y: 2, z: 10 };
    const end = { x: 2, y: 2, z: 6 };
    const mid = computeArcPosition(start, end, 0.5, 1.5);
    expect(mid.x).toBeCloseTo(1, 3);
    expect(mid.y).toBeCloseTo(3.5, 3);
    expect(mid.z).toBeCloseTo(8, 3);
    expect(easeInOutCubic(0)).toBe(0);
    expect(easeInOutCubic(1)).toBe(1);
  });

  it("navigates to adjacent seats across rows and columns", () => {
    const grid = [
      { showtimeSeatId: "a1", rowIndex: 0, colNumber: 1 },
      { showtimeSeatId: "a2", rowIndex: 0, colNumber: 2 },
      { showtimeSeatId: "b1", rowIndex: 1, colNumber: 1 },
      { showtimeSeatId: "b2", rowIndex: 1, colNumber: 2 },
      { showtimeSeatId: "b3", rowIndex: 1, colNumber: 3 },
    ];
    expect(findAdjacentSeat(grid, grid[3], "left")?.showtimeSeatId).toBe("b1");
    expect(findAdjacentSeat(grid, grid[3], "right")?.showtimeSeatId).toBe("b3");
    expect(findAdjacentSeat(grid, grid[3], "up")?.showtimeSeatId).toBe("a2");
    expect(findAdjacentSeat(grid, grid[1], "down")?.showtimeSeatId).toBe("b2");
    expect(findAdjacentSeat(grid, grid[0], "left")).toBeNull();
  });
});
