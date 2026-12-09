using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Services;

public sealed record SeatGridSlot(
    Guid ShowtimeSeatId,
    string RowLabel,
    int ColNumber,
    string SeatCode,
    SeatType SeatType,
    bool IsAccessible,
    bool IsAvailable);

public sealed record OrphanSeatValidationResult(
    bool IsValid,
    string? OrphanSeatCode,
    string? SuggestedAlternativeCode,
    string? Message);

/// <summary>
/// Pure domain business rules for seat selection & booking eligibility (Section 6.3).
/// </summary>
public static class BookingRulesEngine
{
    public static void ValidateOnlineSalesCutoff(
        DateTimeOffset utcNow,
        DateTimeOffset showtimeStartsAt,
        int cutoffMinutes)
    {
        if (cutoffMinutes <= 0) return;
        if (showtimeStartsAt - utcNow < TimeSpan.FromMinutes(cutoffMinutes))
        {
            throw new DomainException(
                "ONLINE_SALES_CLOSED",
                $"Suất chiếu đã đóng bán trực tuyến ({cutoffMinutes} phút trước giờ chiếu). Vui lòng chọn suất khác hoặc mua trực tiếp tại quầy.");
        }
    }

    public static void ValidateAgeRestriction(
        string? movieRatingLabel,
        DateOnly? userDateOfBirth,
        DateTimeOffset localShowtimeStart,
        bool enforceAgeRestriction,
        int? youthCurfewHour = null)
    {
        if (!enforceAgeRestriction) return;

        var rating = (movieRatingLabel ?? "P").Trim().ToUpperInvariant();
        var requiredAge = rating switch
        {
            "T18" or "C18" => 18,
            "T16" or "C16" => 16,
            "T13" or "C13" => 13,
            _ => 0
        };

        var today = DateOnly.FromDateTime(localShowtimeStart.Date);
        int? userAge = null;
        if (userDateOfBirth.HasValue)
        {
            var age = today.Year - userDateOfBirth.Value.Year;
            if (userDateOfBirth.Value > today.AddYears(-age)) age--;
            userAge = age;
        }

        if (requiredAge >= 16)
        {
            if (!userAge.HasValue)
            {
                throw new DomainException(
                    "AGE_DOB_REQUIRED",
                    $"Phim phân loại {rating} yêu cầu cập nhật ngày sinh trong hồ sơ cá nhân trước khi đặt vé.");
            }
            if (userAge.Value < requiredAge)
            {
                throw new DomainException(
                    "AGE_RESTRICTION_VIOLATION",
                    $"Phim phân loại {rating} chỉ dành cho khán giả từ đủ {requiredAge} tuổi trở lên.");
            }
        }

        if (youthCurfewHour.HasValue && userAge.HasValue && userAge.Value < 16 && localShowtimeStart.Hour >= youthCurfewHour.Value)
        {
            throw new DomainException(
                "YOUTH_LATE_CURFEW",
                $"Khán giả dưới 16 tuổi không được đặt suất chiếu sau {youthCurfewHour.Value}:00.");
        }
    }

    public static void ValidateMaxSeatsPerUserShowtime(
        int existingUserSeatsInShowtime,
        int requestedNewSeats,
        int maxSeatsPerUserPerShowtime)
    {
        if (maxSeatsPerUserPerShowtime <= 0) return;
        if (existingUserSeatsInShowtime + requestedNewSeats > maxSeatsPerUserPerShowtime)
        {
            throw new DomainException(
                "MAX_SEATS_PER_SHOWTIME_EXCEEDED",
                $"Mỗi tài khoản chỉ được đặt tối đa {maxSeatsPerUserPerShowtime} ghế cho cùng một suất chiếu.");
        }
    }

    /// <summary>
    /// Checks whether the selected seats leave an isolated 1-seat gap between a selected seat
    /// and a wall/aisle/occupied seat. Returns a friendly message + suggested replacement seat.
    /// </summary>
    public static OrphanSeatValidationResult ValidateNoOrphanSingleSeat(
        IReadOnlyCollection<SeatGridSlot> allRowSeats,
        IReadOnlyCollection<Guid> selectedSeatIds,
        IReadOnlyCollection<int>? aisleAfterColumns = null)
    {
        var selectedSet = selectedSeatIds.ToHashSet();
        var aisles = aisleAfterColumns?.ToHashSet() ?? [];

        foreach (var rowGroup in allRowSeats.GroupBy(s => s.RowLabel))
        {
            var ordered = rowGroup.OrderBy(s => s.ColNumber).ToArray();
            var hasSelectedInRow = ordered.Any(s => selectedSet.Contains(s.ShowtimeSeatId));
            if (!hasSelectedInRow) continue;

            // Split row into contiguous blocks separated by aisles or column gaps
            var blocks = new List<List<SeatGridSlot>>();
            var current = new List<SeatGridSlot>();
            for (var i = 0; i < ordered.Length; i++)
            {
                current.Add(ordered[i]);
                var isLast = i == ordered.Length - 1;
                var hasAisleAfter = aisles.Contains(ordered[i].ColNumber);
                var hasColGap = !isLast && ordered[i + 1].ColNumber != ordered[i].ColNumber + 1;
                if (isLast || hasAisleAfter || hasColGap)
                {
                    blocks.Add(current);
                    current = [];
                }
            }

            foreach (var block in blocks)
            {
                if (!block.Any(s => selectedSet.Contains(s.ShowtimeSeatId))) continue;

                // Find contiguous runs of remaining-available seats inside this block
                var runStart = -1;
                for (var i = 0; i <= block.Count; i++)
                {
                    var isStillFree = i < block.Count && block[i].IsAvailable && !selectedSet.Contains(block[i].ShowtimeSeatId);
                    if (isStillFree && runStart < 0)
                    {
                        runStart = i;
                    }
                    else if (!isStillFree && runStart >= 0)
                    {
                        var runLen = i - runStart;
                        if (runLen == 1)
                        {
                            var orphan = block[runStart];
                            var leftSelected = runStart > 0 && selectedSet.Contains(block[runStart - 1].ShowtimeSeatId);
                            var rightSelected = i < block.Count && selectedSet.Contains(block[i].ShowtimeSeatId);
                            if (leftSelected || rightSelected)
                            {
                                var suggested = orphan.SeatCode;
                                return new OrphanSeatValidationResult(
                                    false,
                                    orphan.SeatCode,
                                    suggested,
                                    $"Vui lòng không để trống lẻ 1 ghế ({orphan.SeatCode}). Gợi ý: chọn thêm hoặc dịch sang ghế {suggested}.");
                            }
                        }
                        runStart = -1;
                    }
                }
            }
        }

        return new OrphanSeatValidationResult(true, null, null, null);
    }

    public static bool HasTimeOverlap(
        DateTimeOffset startA,
        DateTimeOffset endA,
        DateTimeOffset startB,
        DateTimeOffset endB) => startA < endB && startB < endA;
}
