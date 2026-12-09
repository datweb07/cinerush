import type { SeatEffectiveStatus, SeatStateChange } from "../types/seatMap";

export type SemanticSeatState = "available" | "selected" | "held" | "sold";
export type SemanticSeatType = "standard" | "vip" | "couple" | "accessible";

export interface SeatModel {
  id: string;
  code: string;
  rowLabel: string;
  colNumber: number;
  seatType: SemanticSeatType;
  price: number;
  status: SeatEffectiveStatus;
  heldByMe: boolean;
}

export interface SeatStoreEvent {
  changedSeatIds: string[];
  reason: "init" | "select" | "hold" | "release" | "expire" | "realtime" | "preview";
}

export interface RealtimeApplyResult {
  changedSeatIds: string[];
  anyMySeatLost: boolean;
  latestHoldExpiresAt: string | null;
}

export type SeatStoreListener = (store: SeatStore, event: SeatStoreEvent) => void;

export function normalizeSeatType(raw: string | undefined, isAccessible = false): SemanticSeatType {
  if (isAccessible) return "accessible";
  switch ((raw ?? "").trim().toLowerCase()) {
    case "vip":
      return "vip";
    case "couple":
      return "couple";
    case "accessible":
      return "accessible";
    default:
      return "standard";
  }
}

export class SeatStore {
  private readonly seats = new Map<string, SeatModel>();
  private readonly selectedIds = new Set<string>();
  private readonly heldIds = new Set<string>();
  private previewSeatId: string | null = null;
  private readonly listeners = new Set<SeatStoreListener>();

  constructor(initialSeats: SeatModel[]) {
    for (const seat of initialSeats) {
      this.seats.set(seat.id, { ...seat });
      if (seat.heldByMe) {
        this.heldIds.add(seat.id);
        this.selectedIds.add(seat.id);
      }
    }
  }

  subscribe(listener: SeatStoreListener): () => void {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  }

  private emit(changedSeatIds: string[], reason: SeatStoreEvent["reason"]): void {
    const event: SeatStoreEvent = { changedSeatIds, reason };
    for (const listener of this.listeners) {
      listener(this, event);
    }
  }

  getSeat(seatId: string): SeatModel | undefined {
    return this.seats.get(seatId);
  }

  getAllSeats(): SeatModel[] {
    return Array.from(this.seats.values());
  }

  getSelectedIds(): string[] {
    return Array.from(this.selectedIds);
  }

  getHeldIds(): string[] {
    return Array.from(this.heldIds);
  }

  getSelectedCount(): number {
    return this.selectedIds.size;
  }

  getHeldCount(): number {
    return this.heldIds.size;
  }

  isSelected(seatId: string): boolean {
    return this.selectedIds.has(seatId);
  }

  isHeldByMe(seatId: string): boolean {
    return this.heldIds.has(seatId);
  }

  getPreviewSeatId(): string | null {
    return this.previewSeatId;
  }

  setPreviewSeat(seatId: string | null): void {
    const prev = this.previewSeatId;
    if (prev === seatId) return;
    this.previewSeatId = seatId;
    const changed = [prev, seatId].filter((x): x is string => Boolean(x));
    this.emit(changed, "preview");
  }

  getVisualState(seatId: string): SemanticSeatState {
    const seat = this.seats.get(seatId);
    if (!seat) return "sold";
    if (seat.status === "Sold") return "sold";
    if (seat.status === "Held" && !seat.heldByMe) return "held";
    if (seat.heldByMe || this.selectedIds.has(seatId)) return "selected";
    return "available";
  }

  isSelectable(seatId: string): boolean {
    const seat = this.seats.get(seatId);
    if (!seat) return false;
    if (seat.status === "Sold") return false;
    if (seat.status === "Held" && !seat.heldByMe) return false;
    return true;
  }

  toggleSelect(
    seatId: string,
    maxSeats = 8
  ): { ok: boolean; reason?: "unavailable" | "max_limit" } {
    if (!this.isSelectable(seatId)) {
      return { ok: false, reason: "unavailable" };
    }

    if (this.selectedIds.has(seatId)) {
      this.selectedIds.delete(seatId);
      this.emit([seatId], "select");
      return { ok: true };
    }

    if (this.selectedIds.size >= maxSeats) {
      return { ok: false, reason: "max_limit" };
    }

    this.selectedIds.add(seatId);
    this.emit([seatId], "select");
    return { ok: true };
  }

  replaceSelectionWith(seatIds: string[]): void {
    const touched = new Set<string>(this.selectedIds);
    this.selectedIds.clear();
    for (const id of this.heldIds) {
      this.selectedIds.add(id);
      touched.add(id);
    }
    for (const id of seatIds) {
      if (this.isSelectable(id)) {
        this.selectedIds.add(id);
        touched.add(id);
      }
    }
    this.emit(Array.from(touched), "select");
  }

  markHeld(seatIds: string[]): void {
    const touched = new Set<string>(this.heldIds);
    this.heldIds.clear();
    for (const id of seatIds) {
      const seat = this.seats.get(id);
      if (seat) {
        seat.status = "Held";
        seat.heldByMe = true;
      }
      this.heldIds.add(id);
      this.selectedIds.add(id);
      touched.add(id);
    }
    this.emit(Array.from(touched), "hold");
  }

  releaseHeld(seatIds: string[]): void {
    const touched: string[] = [];
    for (const id of seatIds) {
      this.heldIds.delete(id);
      this.selectedIds.delete(id);
      const seat = this.seats.get(id);
      if (seat) {
        seat.status = "Available";
        seat.heldByMe = false;
      }
      touched.push(id);
    }
    this.emit(touched, "release");
  }

  expireHeld(): void {
    const ids = Array.from(this.heldIds);
    for (const id of ids) {
      this.selectedIds.delete(id);
      const seat = this.seats.get(id);
      if (seat) {
        seat.status = "Available";
        seat.heldByMe = false;
      }
    }
    this.heldIds.clear();
    this.emit(ids, "expire");
  }

  applyRealtimeChanges(changes: SeatStateChange[], currentUserId: string): RealtimeApplyResult {
    const normalizedUser = currentUserId.toLowerCase();
    const changedSeatIds: string[] = [];
    let anyMySeatLost = false;
    let latestHoldExpiresAt: string | null = null;

    for (const change of changes) {
      const seat = this.seats.get(change.showtimeSeatId);
      if (!seat) continue;

      const isMine =
        change.status === "Held" &&
        !!change.heldByUserId &&
        change.heldByUserId.toLowerCase() === normalizedUser;

      seat.status = change.status;
      seat.heldByMe = isMine;
      changedSeatIds.push(change.showtimeSeatId);

      if (change.status === "Sold" || (change.status === "Held" && !isMine)) {
        if (
          this.selectedIds.has(change.showtimeSeatId) &&
          !this.heldIds.has(change.showtimeSeatId)
        ) {
          this.selectedIds.delete(change.showtimeSeatId);
          anyMySeatLost = true;
        }
        this.heldIds.delete(change.showtimeSeatId);
      } else if (change.status === "Available") {
        if (this.heldIds.has(change.showtimeSeatId)) {
          this.heldIds.delete(change.showtimeSeatId);
          this.selectedIds.delete(change.showtimeSeatId);
          if (change.reason === "HoldExpired") {
            anyMySeatLost = true;
          }
        }
      } else if (isMine) {
        this.heldIds.add(change.showtimeSeatId);
        this.selectedIds.add(change.showtimeSeatId);
        if (change.holdExpiresAt) {
          latestHoldExpiresAt = change.holdExpiresAt;
        }
      }
    }

    if (changedSeatIds.length > 0) {
      this.emit(changedSeatIds, "realtime");
    }

    return { changedSeatIds, anyMySeatLost, latestHoldExpiresAt };
  }

  getSelectedSeats(): SeatModel[] {
    return Array.from(this.selectedIds)
      .map((id) => this.seats.get(id))
      .filter((s): s is SeatModel => Boolean(s));
  }

  getSeatSubtotal(): number {
    return this.getSelectedSeats().reduce((sum, s) => sum + s.price, 0);
  }
}
