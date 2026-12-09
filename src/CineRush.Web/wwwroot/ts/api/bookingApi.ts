import { apiRequest } from "./httpClient";
import type { ApiResponse } from "../types/api";
import type {
  BookingDetailDto,
  BookingFoodItemRequest,
  CheckoutPaymentResponse,
  HoldSeatsResponse,
  PreviewVoucherResponse,
} from "../types/seatMap";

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

export function previewVoucher(
  voucherCode: string,
  subtotalAmount: number
): Promise<ApiResponse<PreviewVoucherResponse>> {
  return apiRequest<PreviewVoucherResponse>("/api/v1/bookings/preview-voucher", {
    method: "POST",
    body: { voucherCode, subtotalAmount },
  });
}

export function createBooking(
  showtimeId: string,
  seatIds: string[],
  voucherCode: string | null,
  foodItems: BookingFoodItemRequest[],
  idempotencyKey: string
): Promise<ApiResponse<BookingDetailDto>> {
  return apiRequest<BookingDetailDto>("/api/v1/bookings", {
    method: "POST",
    headers: { "Idempotency-Key": idempotencyKey },
    body: {
      showtimeId,
      showtimeSeatIds: seatIds,
      voucherCode,
      foodItems: foodItems.length > 0 ? foodItems : null,
    },
  });
}

export function checkoutPayment(
  bookingId: string,
  paymentMethod: string,
  idempotencyKey: string
): Promise<ApiResponse<CheckoutPaymentResponse>> {
  return apiRequest<CheckoutPaymentResponse>("/api/v1/payments/checkout", {
    method: "POST",
    headers: { "Idempotency-Key": idempotencyKey },
    body: { bookingId, paymentMethod },
  });
}

export interface ExtendHoldResponse {
  showtimeId: string;
  showtimeSeatIds: string[];
  newHoldExpiresAt: string;
  extendedMinutes: number;
}

export interface ShowtimeOverlapWarningDto {
  hasOverlap: boolean;
  conflictingMovieTitle?: string | null;
  conflictingStartsAt?: string | null;
  conflictingBookingCode?: string | null;
  message?: string | null;
}

export interface CancellationPolicyTierDto {
  id: string;
  name: string;
  minHoursBeforeShowtime: number;
  refundPercentage: number;
  allowCancellation: boolean;
  description: string;
}

export function extendHoldOnce(showtimeId: string): Promise<ApiResponse<ExtendHoldResponse>> {
  return apiRequest<ExtendHoldResponse>(
    `/api/v1/showtimes/${encodeURIComponent(showtimeId)}/holds/extend`,
    { method: "POST" }
  );
}

export function checkShowtimeOverlap(
  showtimeId: string
): Promise<ApiResponse<ShowtimeOverlapWarningDto>> {
  return apiRequest<ShowtimeOverlapWarningDto>(
    `/api/v1/showtimes/${encodeURIComponent(showtimeId)}/overlap-check`,
    { method: "GET" }
  );
}

export function getCancellationPolicies(): Promise<ApiResponse<CancellationPolicyTierDto[]>> {
  return apiRequest<CancellationPolicyTierDto[]>("/api/v1/showtimes/cancellation-policies", {
    method: "GET",
  });
}
