export type SeatEffectiveStatus = "Available" | "Held" | "Sold";

export interface SeatStateChange {
  showtimeSeatId: string;
  status: SeatEffectiveStatus;
  heldByUserId: string | null;
  holdExpiresAt: string | null;
  reason: string;
}

export interface SeatsUpdatedPayload {
  showtimeId: string;
  sentAtUtc: string;
  changes: SeatStateChange[];
}

export interface HoldSeatsResponse {
  showtimeId: string;
  showtimeSeatIds: string[];
  holdExpiresAt: string;
  subtotalAmount: number;
}

export interface BookingDetailDto {
  id: string;
  bookingCode: string;
  status: string;
  subtotalAmount: number;
  discountAmount: number;
  totalAmount: number;
  expiresAt: string;
}

export interface BookingRealtimeNotification {
  bookingId: string;
  bookingCode: string;
  type: string;
  message: string;
  timestampUtc: string;
}
