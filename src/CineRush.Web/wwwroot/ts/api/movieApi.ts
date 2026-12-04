import { apiRequest } from "./httpClient";
import type { ApiResponse } from "../types/api";
import type { MovieDetailDto } from "../types/movie";

export function getMovieDetail(
  movieId: string,
  signal?: AbortSignal
): Promise<ApiResponse<MovieDetailDto>> {
  return apiRequest<MovieDetailDto>(`/api/v1/movies/${encodeURIComponent(movieId)}`, {
    method: "GET",
    signal,
  });
}
