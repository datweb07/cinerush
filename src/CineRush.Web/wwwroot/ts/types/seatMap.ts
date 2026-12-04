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

export interface BookingFoodItemRequest {
  foodItemId: string;
  quantity: number;
}

export interface PreviewVoucherResponse {
  voucherCode: string;
  subtotalAmount: number;
  discountAmount: number;
  finalAmount: number;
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

export interface CheckoutPaymentResponse {
  bookingId: string;
  bookingCode: string;
  paymentMethod: string;
  requiresRedirect: boolean;
  redirectUrl: string | null;
  booking: BookingDetailDto | null;
}

export interface BookingRealtimeNotification {
  bookingId: string;
  bookingCode: string;
  type: string;
  message: string;
  timestampUtc: string;
}
