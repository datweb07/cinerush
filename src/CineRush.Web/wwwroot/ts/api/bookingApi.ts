import { apiRequest } from "./httpClient";
import type { ApiResponse } from "../types/api";
import type { BookingDetailDto, HoldSeatsResponse } from "../types/seatMap";

export function holdSeats(
  showtimeId: string,
  seatIds: string[]
): Promise<ApiResponse<HoldSeatsResponse>> {
  return apiRequest<HoldSeatsResponse>(
    `/api/v1/showtimes/${encodeURIComponent(showtimeId)}/holds`,
    {
      method: "POST",
      body: { showtimeSeatIds: seatIds },
    }
  );
}

export function releaseSeats(showtimeId: string, seatIds: string[]): Promise<ApiResponse<void>> {
  return apiRequest<void>(`/api/v1/showtimes/${encodeURIComponent(showtimeId)}/holds`, {
    method: "DELETE",
    body: { showtimeSeatIds: seatIds },
  });
}

export function createBooking(
  showtimeId: string,
  seatIds: string[],
  voucherCode: string | null,
  idempotencyKey: string
): Promise<ApiResponse<BookingDetailDto>> {
  return apiRequest<BookingDetailDto>("/api/v1/bookings", {
    method: "POST",
    headers: { "Idempotency-Key": idempotencyKey },
    body: {
      showtimeId,
      showtimeSeatIds: seatIds,
      voucherCode,
    },
  });
}

export function completePayment(
  bookingId: string,
  idempotencyKey: string
): Promise<ApiResponse<BookingDetailDto>> {
  return apiRequest<BookingDetailDto>("/api/v1/payments/mock/complete", {
    method: "POST",
    headers: { "Idempotency-Key": idempotencyKey },
    body: { bookingId, succeed: true },
  });
}
