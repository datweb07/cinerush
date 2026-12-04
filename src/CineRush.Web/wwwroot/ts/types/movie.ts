export interface ShowtimeSummaryDto {
  id: string;
  cinemaId: string;
  cinemaName: string;
  city: string;
  auditoriumId: string;
  auditoriumName: string;
  startsAt: string;
  endsAt: string;
  basePrice: number;
  availableSeats: number;
  totalSeats: number;
}

export interface MovieSummaryDto {
  id: string;
  title: string;
  slug: string;
  director: string;
  durationMinutes: number;
  releaseDate: string;
  status: number | string;
  ratingLabel: string;
  posterUrl: string | null;
  genres: string[];
  language?: string;
  format?: string;
  isFeatured?: boolean;
}

export interface MovieDetailDto {
  id: string;
  title: string;
  slug: string;
  synopsis: string;
  director: string;
  castList: string;
  durationMinutes: number;
  releaseDate: string;
  status: number | string;
  ratingLabel: string;
  posterUrl: string | null;
  backdropUrl?: string | null;
  trailerUrl?: string | null;
  language?: string;
  format?: string;
  genres: string[];
  upcomingShowtimes: ShowtimeSummaryDto[];
}

export interface MovieSuggestionDto {
  id: string;
  title: string;
  slug: string;
  posterUrl: string | null;
  ratingLabel: string;
  durationMinutes: number;
  releaseDate: string;
  format: string;
}

export interface CursorPagedResult<T> {
  items: T[];
  pageSize: number;
  nextCursor: string | null;
  hasMore: boolean;
}
