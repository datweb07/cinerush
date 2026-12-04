export interface ApiErrorResult {
  status: number;
  title?: string;
  detail?: string;
  errorCode?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export interface ApiResponse<T> {
  ok: boolean;
  status: number;
  data?: T;
  error?: ApiErrorResult;
}

export interface AuthTokenResponse {
  accessToken: string;
  refreshToken: string;
  accessTokenExpiresAt: string;
}
