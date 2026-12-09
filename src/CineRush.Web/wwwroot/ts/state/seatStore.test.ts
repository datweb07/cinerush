import { describe, expect, it } from "vitest";
import { SeatStore, type SeatModel } from "./seatStore";

function makeSeats(count: number): SeatModel[] {
  return Array.from({ length: count }, (_, idx) => ({
    id: `seat-${idx + 1}`,
    code: `A${idx + 1}`,
    rowLabel: "A",
    colNumber: idx + 1,
    seatType: idx % 3 === 0 ? "vip" : "standard",
    price: idx % 3 === 0 ? 120000 : 85000,
    status: "Available",
    heldByMe: false,
  }));
}

describe("SeatStore single source of truth", () => {
  it("enforces max 8 seats per selection and computes subtotal", () => {
    const store = new SeatStore(makeSeats(10));
    for (let i = 1; i <= 8; i++) {
      expect(store.toggleSelect(`seat-${i}`, 8).ok).toBe(true);
    }
    const ninth = store.toggleSelect("seat-9", 8);
    expect(ninth.ok).toBe(false);
    expect(ninth.reason).toBe("max_limit");
    expect(store.getSelectedCount()).toBe(8);
    expect(store.getSeatSubtotal()).toBeGreaterThan(0);
  });

  it("handles realtime seat taken mid-preview without losing already-held seats", () => {
    const store = new SeatStore(makeSeats(4));
    store.markHeld(["seat-1"]);
    store.setPreviewSeat("seat-2");
    expect(store.getVisualState("seat-1")).toBe("selected");
    expect(store.isSelectable("seat-2")).toBe(true);

    const res = store.applyRealtimeChanges(
      [
        {
          showtimeSeatId: "seat-2",
          status: "Held",
          heldByUserId: "other-user",
          holdExpiresAt: null,
          reason: "SeatHeld",
        },
      ],
      "my-user"
    );

    expect(res.changedSeatIds).toContain("seat-2");
    expect(store.getVisualState("seat-2")).toBe("held");
    expect(store.isSelectable("seat-2")).toBe(false);
    // Already-held seat-1 remains intact
    expect(store.isHeldByMe("seat-1")).toBe(true);
  });

  it("supports 20+ rapid preview transitions and cleanly unsubscribes listeners", () => {
    const store = new SeatStore(makeSeats(24));
    let events = 0;
    const unsub = store.subscribe(() => {
      events++;
    });

    for (let i = 1; i <= 20; i++) {
      store.setPreviewSeat(`seat-${i}`);
    }
    expect(store.getPreviewSeatId()).toBe("seat-20");
    expect(events).toBe(20);

    unsub();
    store.setPreviewSeat("seat-1");
    expect(events).toBe(20);
  });
});
