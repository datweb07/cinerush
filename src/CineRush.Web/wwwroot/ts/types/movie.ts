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
  genres: string[];
  upcomingShowtimes: ShowtimeSummaryDto[];
}
