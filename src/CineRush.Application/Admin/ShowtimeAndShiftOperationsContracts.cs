namespace CineRush.Application.Admin;

public sealed record BlockSeatRequest(Guid ShowtimeSeatId, string Reason = "Maintenance", string? Notes = null);

public sealed record SeatBlockDto(
    Guid Id,
    Guid ShowtimeId,
    Guid ShowtimeSeatId,
    string SeatCode,
    string Reason,
    string? Notes,
    bool IsActive,
    DateTimeOffset CreatedAt);

public sealed record CopyWeekScheduleRequest(Guid CinemaId, DateOnly SourceWeekStart);

public sealed record CopyWeekScheduleResult(int CreatedShowtimes, int SkippedConflicts);

public sealed record FormatRevenueRowDto(string Experience, int BookingsCount, int TicketsSold, decimal Revenue);

public sealed record ExtendedOperationsReportDto(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalRevenue,
    int ConfirmedBookings,
    int CancelledBookings,
    double CancellationRatePercent,
    double FoodAttachRatePercent,
    decimal FoodRevenue,
    decimal VoucherDiscountTotal,
    int VouchersUsedCount,
    IReadOnlyCollection<FormatRevenueRowDto> RevenueByExperience);

public sealed record OpenCashShiftRequest(Guid CinemaId, decimal OpeningCash);

public sealed record CloseCashShiftRequest(decimal ActualCash, string? Notes = null);

public sealed record CashShiftDto(
    Guid Id,
    Guid CinemaId,
    Guid StaffUserId,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    decimal OpeningCash,
    decimal ExpectedCash,
    decimal? ActualCash,
    decimal? Variance,
    decimal CardAndTransferTotal,
    decimal WalletTotal,
    string Status,
    string? Notes);

public sealed record AssignCinemaStaffRequest(Guid UserId, Guid CinemaId, string RoleScope = "CinemaManager");

public sealed record CinemaStaffAssignmentDto(Guid Id, Guid UserId, Guid CinemaId, string CinemaName, string RoleScope);

public sealed record ManagerOverrideRefundRequest(string Reason);

public sealed record ReissueTicketRequest(string BookingCode, string VerificationEmail);

public sealed record ReissuedTicketDto(Guid TicketId, string OldTicketCode, string NewTicketCode, string SeatCode);

public interface IShowtimeAndShiftOperationsService
{
    Task<bool> ToggleShowtimeSalesLockAsync(Guid showtimeId, CancellationToken cancellationToken = default);
    Task CloseShowtimeAsync(Guid showtimeId, CancellationToken cancellationToken = default);
    Task<CopyWeekScheduleResult> CopyWeekScheduleAsync(CopyWeekScheduleRequest request, CancellationToken cancellationToken = default);

    Task<SeatBlockDto> BlockSeatAsync(Guid showtimeId, BlockSeatRequest request, Guid? actorUserId, CancellationToken cancellationToken = default);
    Task UnblockSeatAsync(Guid blockId, CancellationToken cancellationToken = default);
    Task<IReadOnlyCollection<SeatBlockDto>> GetActiveSeatBlocksAsync(Guid showtimeId, CancellationToken cancellationToken = default);

    Task<ExtendedOperationsReportDto> GetExtendedReportAsync(DateOnly? fromDate, DateOnly? toDate, Guid? cinemaId = null, CancellationToken cancellationToken = default);
    Task<byte[]> ExportExtendedReportCsvAsync(DateOnly? fromDate, DateOnly? toDate, Guid? cinemaId = null, CancellationToken cancellationToken = default);

    Task<CinemaStaffAssignmentDto> AssignStaffToCinemaAsync(AssignCinemaStaffRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyCollection<CinemaStaffAssignmentDto>> GetStaffAssignmentsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> HasCinemaAccessAsync(Guid userId, Guid cinemaId, bool isGlobalAdmin, CancellationToken cancellationToken = default);

    Task<CashShiftDto> OpenShiftAsync(Guid staffUserId, OpenCashShiftRequest request, CancellationToken cancellationToken = default);
    Task<CashShiftDto> CloseShiftAsync(Guid shiftId, Guid staffUserId, CloseCashShiftRequest request, CancellationToken cancellationToken = default);
    Task<CashShiftDto?> GetOpenShiftAsync(Guid staffUserId, CancellationToken cancellationToken = default);

    Task<ReissuedTicketDto> ReissueLostTicketAsync(ReissueTicketRequest request, Guid staffUserId, CancellationToken cancellationToken = default);
}
