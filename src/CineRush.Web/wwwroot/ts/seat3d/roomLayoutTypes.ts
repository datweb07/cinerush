export interface RoomScreenGeometryDto {
  widthM: number;
  heightM: number;
  curvature: number;
  distanceM: number;
  bottomElevationM: number;
  aspectRatio: number;
}

export interface RoomSeatGeometryDto {
  showtimeSeatId: string;
  seatId: string;
  rowLabel: string;
  rowIndex: number;
  colNumber: number;
  seatCode: string;
  seatType: number | string;
  isAccessible: boolean;
  x: number;
  y: number;
  z: number;
  widthM: number;
}

export interface RoomLayoutDto {
  showtimeId: string;
  auditoriumId: string;
  auditoriumName: string;
  cinemaName: string;
  experience: string;
  layoutVersion: number;
  totalRows: number;
  totalCols: number;
  rowPitchM: number;
  seatPitchM: number;
  riserHeightM: number;
  eyeHeightM: number;
  roomWidthM: number;
  roomDepthM: number;
  roomHeightM: number;
  aisleAfterColumns: number[];
  screen: RoomScreenGeometryDto;
  movieBackdropUrl: string | null;
  moviePosterUrl: string | null;
  seats: RoomSeatGeometryDto[];
}
