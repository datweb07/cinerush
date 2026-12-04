import type { ApiErrorResult, ApiResponse, AuthTokenResponse } from "../types/api";

const ACCESS_TOKEN_KEY = "cinerush_access_token";
const REFRESH_TOKEN_KEY = "cinerush_refresh_token";

let refreshInFlight: Promise<boolean> | null = null;

const FRIENDLY_ERRORS: Record<string, string> = {
  SEAT_CONCURRENCY_CONFLICT: "Ghế bạn chọn vừa có khách khác đặt trước. Vui lòng chọn ghế khác.",
  SEAT_ALREADY_HELD: "Ghế bạn chọn hiện đang được khách hàng khác giữ.",
  SEAT_ALREADY_SOLD: "Ghế bạn chọn đã được bán.",
  SEAT_HOLD_EXPIRED_OR_INVALID: "Thời gian giữ ghế đã hết. Vui lòng chọn lại ghế của bạn.",
  VOUCHER_NOT_FOUND: "Mã ưu đãi không tồn tại. Vui lòng kiểm tra lại.",
  VOUCHER_INACTIVE: "Mã ưu đãi này hiện không còn hiệu lực.",
  VOUCHER_EXPIRED: "Mã ưu đãi đã hết hạn sử dụng.",
  VOUCHER_LIMIT_REACHED: "Mã ưu đãi đã hết lượt sử dụng.",
  VOUCHER_MIN_ORDER_NOT_MET: "Đơn hàng chưa đạt giá trị tối thiểu để áp dụng mã ưu đãi này.",
  BOOKING_EXPIRED: "Phiên giữ ghế đã hết hạn. Vui lòng chọn lại ghế.",
  RATE_LIMIT_EXCEEDED: "Bạn thao tác quá nhanh. Vui lòng đợi vài giây rồi thử lại.",
  AUTH_UNAUTHORIZED: "Vui lòng đăng nhập để tiếp tục.",
  AUTH_FORBIDDEN: "Bạn không có quyền thực hiện thao tác này.",
};

export function getFriendlyErrorMessage(
  error?: ApiErrorResult,
  fallback = "Đã xảy ra lỗi. Vui lòng thử lại."
): string {
  if (!error) return fallback;
  if (error.errorCode && FRIENDLY_ERRORS[error.errorCode]) {
    return FRIENDLY_ERRORS[error.errorCode];
  }
  if (error.errors) {
    const first = Object.values(error.errors).flat()[0];
    if (first) return first;
  }
  return error.detail ?? error.title ?? fallback;
}

function readToken(key: string): string | null {
  try {
    return window.sessionStorage.getItem(key) ?? window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

function saveTokens(tokens: AuthTokenResponse): void {
  try {
    window.sessionStorage.setItem(ACCESS_TOKEN_KEY, tokens.accessToken);
    window.sessionStorage.setItem(REFRESH_TOKEN_KEY, tokens.refreshToken);
  } catch {
    // Ignore storage quota or private mode restrictions
  }
}

function clearTokens(): void {
  try {
    window.sessionStorage.removeItem(ACCESS_TOKEN_KEY);
    window.sessionStorage.removeItem(REFRESH_TOKEN_KEY);
    window.localStorage.removeItem(ACCESS_TOKEN_KEY);
    window.localStorage.removeItem(REFRESH_TOKEN_KEY);
  } catch {
    // Ignore
  }
}

async function tryRefreshBearerToken(): Promise<boolean> {
  const refreshToken = readToken(REFRESH_TOKEN_KEY);
  if (!refreshToken) return false;

  if (!refreshInFlight) {
    refreshInFlight = (async () => {
      try {
        const res = await fetch("/api/v1/auth/refresh", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "same-origin",
          body: JSON.stringify({ refreshToken }),
        });
        if (!res.ok) {
          clearTokens();
          return false;
        }
        const tokens = (await res.json()) as AuthTokenResponse;
        saveTokens(tokens);
        return true;
      } catch {
        return false;
      } finally {
        refreshInFlight = null;
      }
    })();
  }

  return refreshInFlight;
}

async function parseResponse<T>(res: Response): Promise<ApiResponse<T>> {
  if (res.status === 204) {
    return { ok: true, status: 204 };
  }

  let body: unknown = undefined;
  try {
    body = await res.json();
  } catch {
    body = undefined;
  }

  if (res.ok) {
    return { ok: true, status: res.status, data: body as T };
  }

  const err = (body ?? {}) as Partial<ApiErrorResult>;
  return {
    ok: false,
    status: res.status,
    error: {
      status: res.status,
      title: err.title,
      detail: err.detail,
      errorCode: err.errorCode,
      traceId: err.traceId,
      errors: err.errors,
    },
  };
}

export interface RequestOptions {
  method?: "GET" | "POST" | "PUT" | "DELETE" | "PATCH";
  headers?: Record<string, string>;
  body?: unknown;
  signal?: AbortSignal;
}

export async function apiRequest<T>(
  url: string,
  options: RequestOptions = {}
): Promise<ApiResponse<T>> {
  const execute = async (): Promise<Response> => {
    const headers: Record<string, string> = {
      Accept: "application/json",
      ...(options.headers ?? {}),
    };

    if (options.body !== undefined && !headers["Content-Type"]) {
      headers["Content-Type"] = "application/json";
    }

    const bearer = readToken(ACCESS_TOKEN_KEY);
    if (bearer && !headers.Authorization) {
      headers.Authorization = `Bearer ${bearer}`;
    }

    return fetch(url, {
      method: options.method ?? "GET",
      headers,
      credentials: "same-origin",
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
      signal: options.signal,
    });
  };

  try {
    let res = await execute();
    if (res.status === 401 && readToken(REFRESH_TOKEN_KEY)) {
      const refreshed = await tryRefreshBearerToken();
      if (refreshed) {
        res = await execute();
      }
    }
    return parseResponse<T>(res);
  } catch {
    return {
      ok: false,
      status: 0,
      error: {
        status: 0,
        errorCode: "NETWORK_ERROR",
        detail: "Không thể kết nối đến máy chủ. Vui lòng kiểm tra mạng và thử lại.",
      },
    };
  }
}
