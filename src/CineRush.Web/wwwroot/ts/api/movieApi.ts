import { apiRequest } from "./httpClient";
import type { ApiResponse } from "../types/api";
import type {
  CursorPagedResult,
  MovieDetailDto,
  MovieSuggestionDto,
  MovieSummaryDto,
} from "../types/movie";

export function getMovieDetail(
  movieId: string,
  signal?: AbortSignal
): Promise<ApiResponse<MovieDetailDto>> {
  return apiRequest<MovieDetailDto>(`/api/v1/movies/${encodeURIComponent(movieId)}`, {
    method: "GET",
    signal,
  });
}

export function suggestMovies(
  query: string,
  limit = 6,
  signal?: AbortSignal
): Promise<ApiResponse<MovieSuggestionDto[]>> {
  const params = new URLSearchParams({ q: query, limit: String(limit) });
  return apiRequest<MovieSuggestionDto[]>(`/api/v1/movies/suggest?${params.toString()}`, {
    method: "GET",
    signal,
  });
}

export interface CursorMoviesParams {
  cursor: string;
  status?: string;
  search?: string;
  genre?: string;
  ratingLabel?: string;
  language?: string;
  format?: string;
  timeOfDay?: string;
  city?: string;
  pageSize?: number;
}

export function getMoviesByCursor(
  params: CursorMoviesParams,
  signal?: AbortSignal
): Promise<ApiResponse<CursorPagedResult<MovieSummaryDto>>> {
  const qs = new URLSearchParams();
  qs.set("cursor", params.cursor);
  qs.set("pageSize", String(params.pageSize ?? 12));
  if (params.status) qs.set("status", params.status);
  if (params.search) qs.set("search", params.search);
  if (params.genre) qs.set("genre", params.genre);
  if (params.ratingLabel) qs.set("ratingLabel", params.ratingLabel);
  if (params.language) qs.set("language", params.language);
  if (params.format) qs.set("format", params.format);
  if (params.timeOfDay) qs.set("timeOfDay", params.timeOfDay);
  if (params.city) qs.set("city", params.city);

  return apiRequest<CursorPagedResult<MovieSummaryDto>>(`/api/v1/movies/cursor?${qs.toString()}`, {
    method: "GET",
    signal,
  });
}
