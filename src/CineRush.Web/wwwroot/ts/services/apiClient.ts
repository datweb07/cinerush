import type {
  ApiErrorResult,
  BookingDetailDto,
  HoldSeatsResponse,
  SeatLockStrategy,
} from "../types/seatMap";

export interface ApiResponse<T> {
  ok: boolean;
  status: number;
  data?: T;
  error?: ApiErrorResult;
  replayed?: boolean;
}

async function parseResponse<T>(res: Response): Promise<ApiResponse<T>> {
  const replayed = res.headers.get("X-Idempotency-Replayed") === "true";

  if (res.status === 204) {
    return { ok: true, status: 204, replayed };
  }

  let body: unknown = undefined;
  try {
    body = await res.json();
  } catch {
    body = undefined;
  }

  if (res.ok) {
    return { ok: true, status: res.status, data: body as T, replayed };
  }

  const err = (body ?? {}) as Partial<ApiErrorResult>;
  return {
    ok: false,
    status: res.status,
    error: {
      status: res.status,
      title: err.title ?? `HTTP ${res.status}`,
      detail: err.detail ?? "Request failed.",
      errorCode: err.errorCode,
    },
  };
}

export async function holdSeats(
  showtimeId: string,
  seatIds: string[],
  strategy: SeatLockStrategy
): Promise<ApiResponse<HoldSeatsResponse>> {
  const res = await fetch(`/api/v1/showtimes/${showtimeId}/holds`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      "X-Lock-Strategy": strategy,
    },
    body: JSON.stringify({ showtimeSeatIds: seatIds }),
  });
  return parseResponse<HoldSeatsResponse>(res);
}

export async function releaseSeats(
  showtimeId: string,
  seatIds: string[]
): Promise<ApiResponse<void>> {
  const res = await fetch(`/api/v1/showtimes/${showtimeId}/holds`, {
    method: "DELETE",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ showtimeSeatIds: seatIds }),
  });
  return parseResponse<void>(res);
}

export async function createBooking(
  showtimeId: string,
  seatIds: string[],
  voucherCode: string | null,
  idempotencyKey: string
): Promise<ApiResponse<BookingDetailDto>> {
  const res = await fetch("/api/v1/bookings", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      "Idempotency-Key": idempotencyKey,
    },
    body: JSON.stringify({
      showtimeId,
      showtimeSeatIds: seatIds,
      voucherCode,
    }),
  });
  return parseResponse<BookingDetailDto>(res);
}

export async function completeMockPayment(
  bookingId: string,
  succeed: boolean,
  idempotencyKey: string
): Promise<ApiResponse<BookingDetailDto>> {
  const res = await fetch("/api/v1/payments/mock/complete", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      "Idempotency-Key": idempotencyKey,
    },
    body: JSON.stringify({ bookingId, succeed }),
  });
  return parseResponse<BookingDetailDto>(res);
}
