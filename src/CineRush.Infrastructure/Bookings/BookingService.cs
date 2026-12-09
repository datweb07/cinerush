using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Loyalty;
using CineRush.Application.Notifications;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Domain.Services;
using CineRush.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CineRush.Infrastructure.Bookings;

public sealed class BookingService : IBookingService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly BookingOptions _options;
    private readonly IReadOnlyDictionary<SeatLockStrategy, ISeatHoldStrategy> _strategies;
    private readonly IPaymentSignatureService _signatureService;
    private readonly IBookingConfirmedPublisher _confirmedPublisher;
    private readonly IBookingPostConfirmationProcessor _postConfirmationProcessor;
    private readonly IRealtimeSeatNotifier _realtimeNotifier;
    private readonly INotificationService _notificationService;
    private readonly ILoyaltyService _loyaltyService;
    private readonly IEmailService _emailService;
    private readonly IValidator<HoldSeatsRequest> _holdValidator;
    private readonly IValidator<ReleaseSeatsRequest> _releaseValidator;
    private readonly IValidator<CreateBookingRequest> _createBookingValidator;
    private readonly ILogger<BookingService> _logger;

    public BookingService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        IOptions<BookingOptions> options,
        IEnumerable<ISeatHoldStrategy> strategies,
        IPaymentSignatureService signatureService,
        IBookingConfirmedPublisher confirmedPublisher,
        IBookingPostConfirmationProcessor postConfirmationProcessor,
        IRealtimeSeatNotifier realtimeNotifier,
        INotificationService notificationService,
        ILoyaltyService loyaltyService,
        IEmailService emailService,
        IValidator<HoldSeatsRequest> holdValidator,
        IValidator<ReleaseSeatsRequest> releaseValidator,
        IValidator<CreateBookingRequest> createBookingValidator,
        ILogger<BookingService> logger)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
        _strategies = strategies.ToDictionary(s => s.Strategy);
        _signatureService = signatureService;
        _confirmedPublisher = confirmedPublisher;
        _postConfirmationProcessor = postConfirmationProcessor;
        _realtimeNotifier = realtimeNotifier;
        _notificationService = notificationService;
        _loyaltyService = loyaltyService;
        _emailService = emailService;
        _holdValidator = holdValidator;
        _releaseValidator = releaseValidator;
        _createBookingValidator = createBookingValidator;
        _logger = logger;
    }

    public async Task<ShowtimeSeatMapDto> GetShowtimeSeatMapAsync(
        Guid showtimeId,
        Guid? currentUserId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        var showtime = await _db.Showtimes
            .AsNoTracking()
            .Include(s => s.Movie)
            .Include(s => s.Auditorium)
                .ThenInclude(a => a.Cinema)
            .FirstOrDefaultAsync(s => s.Id == showtimeId, cancellationToken);

        if (showtime is null)
            throw new DomainException("SHOWTIME_NOT_FOUND", "Showtime not found.");

        var seats = await _db.ShowtimeSeats
            .AsNoTracking()
            .Include(ss => ss.Seat)
            .Where(ss => ss.ShowtimeId == showtimeId)
            .OrderBy(ss => ss.Seat.RowLabel)
            .ThenBy(ss => ss.Seat.ColNumber)
            .ToListAsync(cancellationToken);

        var seatDtos = seats.Select(ss =>
        {
            var effectiveStatus = ss.GetEffectiveStatus(now);
            var isHeldByMe = effectiveStatus == ShowtimeSeatStatus.Held &&
                             currentUserId.HasValue &&
                             ss.HeldByUserId == currentUserId.Value;

            return new ShowtimeSeatDto(
                ss.Id,
                ss.SeatId,
                ss.Seat.RowLabel,
                ss.Seat.ColNumber,
                ss.Seat.SeatCode,
                ss.Seat.SeatType,
                effectiveStatus,
                ss.Price,
                isHeldByMe,
                effectiveStatus == ShowtimeSeatStatus.Held ? ss.HoldExpiresAt : null);
        }).ToArray();

        return new ShowtimeSeatMapDto(
            showtime.Id,
            showtime.MovieId,
            showtime.Movie.Title,
            showtime.Auditorium.Cinema.Name,
            showtime.Auditorium.Name,
            showtime.Auditorium.TotalRows,
            showtime.Auditorium.TotalCols,
            showtime.StartsAt,
            now,
            seatDtos);
    }

    public async Task<HoldSeatsResponse> HoldSeatsAsync(
        Guid showtimeId,
        HoldSeatsRequest request,
        Guid userId,
        SeatLockStrategy? strategyOverride = null,
        CancellationToken cancellationToken = default)
    {
        await _holdValidator.ValidateAndThrowAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var showtime = await _db.Showtimes
            .AsNoTracking()
            .Include(s => s.Movie)
            .Include(s => s.Auditorium)
            .FirstOrDefaultAsync(s => s.Id == showtimeId && s.Status == ShowtimeStatus.Scheduled, cancellationToken);

        if (showtime is null)
            throw new DomainException("SHOWTIME_NOT_FOUND", "Active showtime not found.");

        if (showtime.SalesLocked)
            throw new DomainException("SHOWTIME_SALES_LOCKED", "Suất chiếu này hiện đang tạm khóa mở bán trực tuyến.");

        var orderedSeatIds = request.ShowtimeSeatIds.Distinct().OrderBy(id => id).ToArray();

        var hasBlockedSeat = await _db.SeatBlocks
            .AsNoTracking()
            .AnyAsync(b => b.ShowtimeId == showtimeId && b.IsActive && orderedSeatIds.Contains(b.ShowtimeSeatId), cancellationToken);
        if (hasBlockedSeat)
            throw new DomainException("SEAT_BLOCKED", "Một hoặc nhiều ghế bạn chọn đang tạm khóa bảo trì hoặc dành riêng cho rạp.");

        // Phase 5 configurable booking rules (Section 6.3)
        var settings = await LoadBookingSettingsAsync(cancellationToken);
        var cutoffMinutes = GetIntSetting(settings, "Booking.OnlineSalesCutoffMinutes", 15);
        var maxSeatsPerUser = GetIntSetting(settings, "Booking.MaxSeatsPerUserPerShowtime", 8);
        var enforceAge = GetBoolSetting(settings, "Booking.EnforceAgeRestriction", false);
        var enforceNoOrphan = GetBoolSetting(settings, "Booking.EnforceNoOrphanSeat", false);
        var youthCurfewHour = GetIntSetting(settings, "Booking.YouthCurfewHour", 22);

        BookingRulesEngine.ValidateOnlineSalesCutoff(now, showtime.StartsAt, cutoffMinutes);

        var existingConfirmedSeatCount = await _db.Tickets
            .AsNoTracking()
            .CountAsync(t =>
                t.Booking.ShowtimeId == showtimeId &&
                t.Booking.UserId == userId &&
                t.Booking.Status == BookingStatus.Confirmed &&
                t.Status != TicketStatus.Cancelled,
                cancellationToken);

        var existingOtherHeldCount = await _db.ShowtimeSeats
            .AsNoTracking()
            .CountAsync(ss =>
                ss.ShowtimeId == showtimeId &&
                ss.Status == ShowtimeSeatStatus.Held &&
                ss.HeldByUserId == userId &&
                ss.HoldExpiresAt > now &&
                !orderedSeatIds.Contains(ss.Id),
                cancellationToken);

        BookingRulesEngine.ValidateMaxSeatsPerUserShowtime(
            existingConfirmedSeatCount + existingOtherHeldCount,
            orderedSeatIds.Length,
            maxSeatsPerUser);

        if (enforceAge)
        {
            var userDob = await _db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.DateOfBirth)
                .FirstOrDefaultAsync(cancellationToken);

            var localStart = showtime.StartsAt.ToOffset(TimeSpan.FromHours(7));
            BookingRulesEngine.ValidateAgeRestriction(
                showtime.Movie.RatingLabel,
                userDob,
                localStart,
                enforceAgeRestriction: true,
                youthCurfewHour: youthCurfewHour);
        }

        if (enforceNoOrphan)
        {
            var allShowtimeSeats = await _db.ShowtimeSeats
                .AsNoTracking()
                .Include(ss => ss.Seat)
                .Where(ss => ss.ShowtimeId == showtimeId)
                .ToListAsync(cancellationToken);

            var slots = allShowtimeSeats.Select(ss =>
            {
                var effectiveStatus = ss.GetEffectiveStatus(now);
                var isAvail = effectiveStatus == ShowtimeSeatStatus.Available ||
                              (effectiveStatus == ShowtimeSeatStatus.Held && ss.HeldByUserId == userId);
                return new SeatGridSlot(
                    ss.Id,
                    ss.Seat.RowLabel,
                    ss.Seat.ColNumber,
                    ss.Seat.SeatCode,
                    ss.Seat.SeatType,
                    ss.Seat.IsAccessible,
                    isAvail);
            }).ToArray();

            var aisles = showtime.Auditorium.ParseAisleAfterColumns();
            var orphanCheck = BookingRulesEngine.ValidateNoOrphanSingleSeat(slots, orderedSeatIds, aisles);
            if (!orphanCheck.IsValid)
            {
                throw new DomainException(
                    "ORPHAN_SINGLE_SEAT",
                    orphanCheck.Message ?? "Không thể để trống 1 ghế lẻ giữa các ghế đã chọn.");
            }
        }

        var selectedStrategy = strategyOverride ?? _options.DefaultLockStrategy;

        if (!_strategies.TryGetValue(selectedStrategy, out var strategy))
            throw new DomainException("LOCK_STRATEGY_UNSUPPORTED", $"Lock strategy '{selectedStrategy}' is not registered.");

        var result = await strategy.HoldSeatsAsync(showtimeId, orderedSeatIds, userId, cancellationToken);

        await NotifySeatsSafeAsync(
            showtimeId,
            result.ShowtimeSeatIds.Select(id =>
                new SeatStateChangedEvent(id, ShowtimeSeatStatus.Held, userId, result.HoldExpiresAt, "Held")).ToArray(),
            cancellationToken);

        return result;
    }

    public async Task ReleaseSeatsAsync(
        Guid showtimeId,
        ReleaseSeatsRequest request,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await _releaseValidator.ValidateAndThrowAsync(request, cancellationToken);

        var now = _clock.UtcNow;
        var seatIds = request.ShowtimeSeatIds.Distinct().ToArray();

        var seats = await _db.ShowtimeSeats
            .Where(s => s.ShowtimeId == showtimeId && seatIds.Contains(s.Id))
            .ToListAsync(cancellationToken);

        foreach (var seat in seats)
        {
            seat.Release(userId, now);
        }

        await _db.ActiveSeatHolds
            .Where(h => seatIds.Contains(h.ShowtimeSeatId) && h.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        await _db.SaveChangesAsync(cancellationToken);

        if (seats.Count > 0)
        {
            await NotifySeatsSafeAsync(
                showtimeId,
                seats.Select(s => new SeatStateChangedEvent(s.Id, ShowtimeSeatStatus.Available, null, null, "Released")).ToArray(),
                cancellationToken);
        }
    }

    public async Task<PreviewVoucherResponse> PreviewVoucherAsync(
        PreviewVoucherRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.VoucherCode))
            throw new DomainException("VOUCHER_CODE_REQUIRED", "Vui lòng nhập mã ưu đãi.");

        var normalizedCode = request.VoucherCode.Trim().ToUpperInvariant();
        var voucher = await _db.Vouchers
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Code == normalizedCode, cancellationToken);

        if (voucher is null)
            throw new DomainException("VOUCHER_NOT_FOUND", $"Mã ưu đãi '{normalizedCode}' không tồn tại.");

        var subtotal = Math.Max(0m, request.SubtotalAmount);
        var discount = voucher.CalculateDiscount(subtotal, _clock.UtcNow);
        return new PreviewVoucherResponse(normalizedCode, subtotal, discount, subtotal - discount);
    }

    public async Task<BookingDetailDto> CreateBookingAsync(
        CreateBookingRequest request,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await _createBookingValidator.ValidateAndThrowAsync(request, cancellationToken);

        var orderedSeatIds = request.ShowtimeSeatIds.Distinct().OrderBy(id => id).ToArray();
        var executionStrategy = _db.Database.CreateExecutionStrategy();

        var bookingId = await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var now = _clock.UtcNow;

            var showtime = await _db.Showtimes
                .Include(s => s.Auditorium)
                .FirstOrDefaultAsync(s => s.Id == request.ShowtimeId && s.Status == ShowtimeStatus.Scheduled, cancellationToken);

            if (showtime is null)
                throw new DomainException("SHOWTIME_NOT_FOUND", "Showtime not found or no longer available.");

            var seats = await _db.ShowtimeSeats
                .Include(s => s.Seat)
                .Where(s => s.ShowtimeId == request.ShowtimeId && orderedSeatIds.Contains(s.Id))
                .OrderBy(s => s.Id)
                .ToListAsync(cancellationToken);

            if (seats.Count != orderedSeatIds.Length)
                throw new DomainException("SEAT_NOT_FOUND", "One or more seats do not exist for this showtime.");

            foreach (var seat in seats)
            {
                if (seat.Status != ShowtimeSeatStatus.Held ||
                    seat.HeldByUserId != userId ||
                    !seat.HoldExpiresAt.HasValue ||
                    seat.HoldExpiresAt.Value <= now)
                {
                    throw new DomainException(
                        "SEAT_HOLD_EXPIRED_OR_INVALID",
                        "One or more seats are no longer held by you or the 8-minute hold expired.");
                }
            }

            TicketCategory? ticketCategory = null;
            if (!string.IsNullOrWhiteSpace(request.TicketCategoryCode))
            {
                var catCode = request.TicketCategoryCode.Trim().ToUpperInvariant();
                ticketCategory = await _db.TicketCategories
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Code == catCode && c.IsActive, cancellationToken);

                if (ticketCategory is null)
                    throw new DomainException("TICKET_CATEGORY_NOT_FOUND", $"Loại vé '{catCode}' không tồn tại hoặc đã ngừng áp dụng.");
                if (!ticketCategory.OnlineEnabled)
                    throw new DomainException("TICKET_CATEGORY_POS_ONLY", $"Loại vé '{ticketCategory.Name}' chỉ bán trực tiếp tại quầy và yêu cầu xuất trình giấy tờ.");
            }

            var seatPriceLines = seats.Select(s =>
            {
                var finalSeatPrice = ticketCategory is not null
                    ? ticketCategory.ApplyDiscount(s.Price)
                    : s.Price;
                return new
                {
                    seatCode = s.Seat.SeatCode,
                    seatType = s.Seat.SeatType.ToString(),
                    ticketCategoryCode = ticketCategory?.Code ?? "ADULT",
                    requiresIdCheck = ticketCategory?.RequiresIdCheck ?? false,
                    listPrice = s.Price,
                    categoryDiscount = s.Price - finalSeatPrice,
                    finalPrice = finalSeatPrice
                };
            }).ToArray();

            var seatSubtotal = seatPriceLines.Sum(x => x.finalPrice);
            var orderFoodItems = new List<OrderFoodItem>();
            decimal foodSubtotal = 0m;

            if (request.FoodItems is { Count: > 0 })
            {
                var groupedFood = request.FoodItems
                    .GroupBy(f => f.FoodItemId)
                    .Select(g => new { FoodItemId = g.Key, Quantity = g.Sum(x => x.Quantity) })
                    .ToList();

                var foodIds = groupedFood.Select(x => x.FoodItemId).ToArray();
                var catalogItems = await _db.FoodItems
                    .AsNoTracking()
                    .Where(f => foodIds.Contains(f.Id) && f.IsActive)
                    .ToDictionaryAsync(f => f.Id, cancellationToken);

                if (catalogItems.Count != foodIds.Length)
                    throw new DomainException("FOOD_ITEM_NOT_FOUND", "Một hoặc nhiều món bắp nước không còn phục vụ.");

                foreach (var item in groupedFood)
                {
                    var food = catalogItems[item.FoodItemId];
                    foodSubtotal += food.Price * item.Quantity;
                }
            }

            var subtotal = seatSubtotal + foodSubtotal;
            decimal discount = 0m;
            Voucher? voucher = null;

            if (!string.IsNullOrWhiteSpace(request.VoucherCode))
            {
                var normalizedCode = request.VoucherCode.Trim().ToUpperInvariant();
                voucher = await _db.Vouchers
                    .FirstOrDefaultAsync(v => v.Code == normalizedCode, cancellationToken);

                if (voucher is null)
                    throw new DomainException("VOUCHER_NOT_FOUND", $"Voucher '{normalizedCode}' does not exist.");

                discount = voucher.CalculateDiscount(subtotal, now);
                voucher.Redeem(subtotal, now);
            }

            var expiresAt = seats.Min(s => s.HoldExpiresAt!.Value);
            var bookingCode = GenerateCode("CR");
            var booking = new Booking(bookingCode, userId, showtime.Id, subtotal, discount, expiresAt, voucher?.Id);

            var breakdownPayload = new
            {
                ticketCategoryCode = ticketCategory?.Code ?? "ADULT",
                ticketCategoryName = ticketCategory?.Name ?? "Người lớn",
                requiresIdCheck = ticketCategory?.RequiresIdCheck ?? false,
                seats = seatPriceLines,
                seatSubtotal,
                foodSubtotal,
                voucherCode = voucher?.Code,
                voucherDiscount = discount,
                totalAmount = booking.TotalAmount,
                vatIncluded = true,
                snapshotAtUtc = now
            };
            booking.AttachPriceBreakdown(JsonSerializer.Serialize(breakdownPayload), now);

            _db.Bookings.Add(booking);

            if (request.FoodItems is { Count: > 0 })
            {
                var groupedFood = request.FoodItems
                    .GroupBy(f => f.FoodItemId)
                    .Select(g => new { FoodItemId = g.Key, Quantity = g.Sum(x => x.Quantity) })
                    .ToList();

                var foodIds = groupedFood.Select(x => x.FoodItemId).ToArray();
                var catalogItems = await _db.FoodItems
                    .AsNoTracking()
                    .Where(f => foodIds.Contains(f.Id) && f.IsActive)
                    .ToDictionaryAsync(f => f.Id, cancellationToken);

                var foodPickupCode = GenerateCode("FB");
                var cinemaId = showtime.Auditorium.CinemaId;
                var inventories = await _db.CinemaFoodInventories
                    .Where(inv => inv.CinemaId == cinemaId && foodIds.Contains(inv.FoodItemId))
                    .ToDictionaryAsync(inv => inv.FoodItemId, cancellationToken);

                foreach (var item in groupedFood)
                {
                    var food = catalogItems[item.FoodItemId];
                    if (inventories.TryGetValue(item.FoodItemId, out var inv))
                    {
                        inv.DecrementStock(item.Quantity, now);
                    }
                    orderFoodItems.Add(new OrderFoodItem(booking.Id, food.Id, food.Name, food.Price, item.Quantity, foodPickupCode));
                }

                _db.OrderFoodItems.AddRange(orderFoodItems);
            }
            foreach (var seat in seats)
            {
                seat.AttachToBooking(booking.Id, userId, now);
            }

            var payment = new Payment(booking.Id, "MockGateway", GenerateCode("MOCKTX"), booking.TotalAmount);
            _db.Payments.Add(payment);

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            _logger.LogInformation(
                "Created Pending booking {BookingCode} ({BookingId}) for User {UserId}, Total={TotalAmount}",
                booking.BookingCode, booking.Id, userId, booking.TotalAmount);

            return booking.Id;
        });

        return await LoadBookingDetailAsync(bookingId, cancellationToken);
    }

    public async Task<BookingDetailDto> CompleteMockPaymentAsync(
        CompleteMockPaymentRequest request,
        Guid userId,
        bool processSynchronously = false,
        CancellationToken cancellationToken = default)
    {
        var booking = await _db.Bookings
            .Include(b => b.Payments)
            .FirstOrDefaultAsync(b => b.Id == request.BookingId, cancellationToken);

        if (booking is null)
            throw new DomainException("BOOKING_NOT_FOUND", "Booking not found.");

        if (booking.UserId != userId)
            throw new DomainException("BOOKING_FORBIDDEN", "You do not have permission to pay for this booking.");

        if (booking.Status == BookingStatus.Confirmed)
            return await LoadBookingDetailAsync(booking.Id, cancellationToken);

        var now = _clock.UtcNow;
        var latestPayment = booking.Payments.OrderByDescending(p => p.CreatedAt).FirstOrDefault()
            ?? throw new DomainException("PAYMENT_NOT_FOUND", "No payment record found for this booking.");

        // Phase 6 (6.4 P0): Allow payment retry with another method while seats are still held
        if (latestPayment.Status == PaymentStatus.Failed && booking.Status == BookingStatus.Pending)
        {
            if (booking.ExpiresAt <= now)
                throw new DomainException("BOOKING_EXPIRED", "Phiên giữ ghế đã hết hạn, vui lòng chọn ghế lại.");

            var retryPayment = new Payment(booking.Id, "MockGateway", GenerateCode("MOCKTX"), booking.TotalAmount);
            if (!string.IsNullOrWhiteSpace(request.PaymentMethod))
            {
                retryPayment.UpdatePaymentMethod(retryPayment.Provider, request.PaymentMethod, now);
            }
            _db.Payments.Add(retryPayment);
            await _db.SaveChangesAsync(cancellationToken);
            latestPayment = retryPayment;
        }
        else if (!string.IsNullOrWhiteSpace(request.PaymentMethod))
        {
            latestPayment.UpdatePaymentMethod(latestPayment.Provider, request.PaymentMethod, now);
            await _db.SaveChangesAsync(cancellationToken);
        }

        var statusString = request.Succeed ? "SUCCEEDED" : "FAILED";
        var signature = _signatureService.ComputeSignature(latestPayment.ProviderTxId, statusString, latestPayment.Amount, now);

        return await HandleMockPaymentWebhookAsync(
            new MockPaymentWebhookRequest(latestPayment.ProviderTxId, statusString, latestPayment.Amount, now),
            signature,
            processSynchronously,
            cancellationToken);
    }

    public async Task<BookingDetailDto> HandleMockPaymentWebhookAsync(
        MockPaymentWebhookRequest request,
        string signatureHeader,
        bool processSynchronously = false,
        CancellationToken cancellationToken = default)
    {
        if (!_signatureService.VerifySignature(request.ProviderTxId, request.Status, request.Amount, request.Timestamp, signatureHeader))
        {
            throw new DomainException("PAYMENT_INVALID_SIGNATURE", "Invalid webhook HMAC signature.");
        }

        var executionStrategy = _db.Database.CreateExecutionStrategy();
        var (bookingId, bookingUserId, showtimeId, bookingCode, paidAmount, usedVoucherId, soldSeatIds, confirmedNow) = await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var now = _clock.UtcNow;

            var payment = await _db.Payments
                .Include(p => p.Booking)
                    .ThenInclude(b => b.ShowtimeSeats)
                .Include(p => p.Booking)
                    .ThenInclude(b => b.Tickets)
                .FirstOrDefaultAsync(p => p.ProviderTxId == request.ProviderTxId, cancellationToken);

            if (payment is null)
                throw new DomainException("PAYMENT_NOT_FOUND", "Payment transaction not found.");

            var booking = payment.Booking;

            // Idempotent webhook replay: if already succeeded & confirmed, return cleanly
            if (payment.Status == PaymentStatus.Succeeded && booking.Status == BookingStatus.Confirmed)
            {
                await tx.CommitAsync(cancellationToken);
                return (booking.Id, booking.UserId, booking.ShowtimeId, booking.BookingCode, booking.TotalAmount, booking.VoucherId, Array.Empty<Guid>(), false);
            }

            if (string.Equals(request.Status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
            {
                if (payment.Amount != request.Amount)
                    throw new DomainException("PAYMENT_AMOUNT_MISMATCH", "Webhook payment amount does not match booking total.");

                booking.Confirm(now);
                payment.MarkSucceeded(now);

                var (ticketCategoryCode, requiresIdCheck) = ParseTicketCategoryFromBreakdown(booking.PriceBreakdownJson);
                var seatIds = booking.ShowtimeSeats.Select(s => s.Id).ToArray();
                foreach (var seat in booking.ShowtimeSeats)
                {
                    seat.MarkSold(booking.Id, booking.UserId, now);

                    if (!booking.Tickets.Any(t => t.ShowtimeSeatId == seat.Id))
                    {
                        var ticketCode = GenerateCode("TKT");
                        var qrPayloadHash = ComputeQrHash(booking.Id, seat.Id, ticketCode);
                        _db.Tickets.Add(new Ticket(
                            booking.Id,
                            seat.Id,
                            ticketCode,
                            qrPayloadHash,
                            ticketCategoryCode: ticketCategoryCode,
                            requiresIdCheck: requiresIdCheck));
                    }
                }

                await _db.ActiveSeatHolds
                    .Where(h => seatIds.Contains(h.ShowtimeSeatId))
                    .ExecuteDeleteAsync(cancellationToken);

                await _db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return (booking.Id, booking.UserId, booking.ShowtimeId, booking.BookingCode, booking.TotalAmount, booking.VoucherId, seatIds, true);
            }

            payment.MarkFailed(now);
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return (booking.Id, booking.UserId, booking.ShowtimeId, booking.BookingCode, booking.TotalAmount, booking.VoucherId, Array.Empty<Guid>(), false);
        });

        if (confirmedNow)
        {
            await AwardLoyaltyAndMarkVoucherSafeAsync(bookingUserId, bookingId, paidAmount, bookingCode, usedVoucherId, cancellationToken);
            await NotifySeatsSafeAsync(
                showtimeId,
                soldSeatIds.Select(id => new SeatStateChangedEvent(id, ShowtimeSeatStatus.Sold, null, null, "Sold")).ToArray(),
                cancellationToken);

            await NotifyUserSafeAsync(
                bookingUserId,
                new BookingRealtimeNotification(
                    bookingId,
                    bookingCode,
                    "BookingConfirmed",
                    $"Payment confirmed! Booking {bookingCode} is ready.",
                    _clock.UtcNow),
                cancellationToken);

            await PersistNotificationSafeAsync(
                bookingUserId,
                "BookingConfirmed",
                "Đặt vé thành công",
                $"Đơn đặt vé {bookingCode} đã được xác nhận thành công.",
                $"/Bookings/Confirmation/{bookingId}",
                cancellationToken);

            if (processSynchronously)
            {
                // Synchronous inline path (Benchmark #3 BEFORE baseline)
                await _postConfirmationProcessor.ProcessAsync(
                    new BookingConfirmedMessage(Guid.NewGuid(), bookingId, bookingUserId, _clock.UtcNow),
                    cancellationToken);
            }
            else
            {
                // Async queue path (Default AFTER path — RabbitMQ or in-process Channel fallback)
                await _confirmedPublisher.PublishBookingConfirmedAsync(bookingId, bookingUserId, cancellationToken);
            }
        }

        return await LoadBookingDetailAsync(bookingId, cancellationToken);
    }

    public async Task<BookingDetailDto> CancelBookingAsync(
        Guid bookingId,
        Guid userId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var executionStrategy = _db.Database.CreateExecutionStrategy();
        var minimumNotice = TimeSpan.FromHours(_options.CancellationNoticeHours);

        var (showtimeId, releasedSeatIds, refundAmount, policyLabel) = await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var now = _clock.UtcNow;

            var booking = await _db.Bookings
                .Include(b => b.Showtime).ThenInclude(s => s.Auditorium)
                .Include(b => b.ShowtimeSeats)
                .Include(b => b.FoodItems)
                .Include(b => b.Payments)
                .Include(b => b.Tickets)
                .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

            if (booking is null)
                throw new DomainException("BOOKING_NOT_FOUND", "Booking not found.");

            if (!isAdmin && booking.UserId != userId)
                throw new DomainException("BOOKING_FORBIDDEN", "You do not have permission to cancel this booking.");

            decimal computedRefund = booking.TotalAmount;
            string appliedReason = isAdmin ? "Hủy bởi quản trị viên" : "Khách hàng yêu cầu hủy vé";

            var policyTiers = await _db.CancellationPolicyTiers
                .AsNoTracking()
                .Where(t => t.IsActive)
                .ToListAsync(cancellationToken);

            if (policyTiers.Count > 0)
            {
                var eval = PricingEngine.EvaluateCancellationTier(now, booking.Showtime.StartsAt, booking.TotalAmount, policyTiers);
                if (!eval.Allowed && !isAdmin)
                {
                    throw new DomainException("BOOKING_CANCEL_TOO_LATE", eval.PolicyMessage);
                }

                computedRefund = isAdmin ? booking.TotalAmount : eval.RefundAmount;
                appliedReason = isAdmin ? "Hủy bởi quản trị viên (hoàn 100%)" : eval.TierName;
                booking.CancelWithRefund(now, computedRefund, appliedReason);
            }
            else
            {
                booking.Cancel(now, booking.Showtime.StartsAt, minimumNotice);
            }

            foreach (var payment in booking.Payments.Where(p => p.Status == PaymentStatus.Succeeded))
            {
                payment.MarkRefunded(now);
            }

            foreach (var ticket in booking.Tickets.Where(t => t.Status == TicketStatus.Issued))
            {
                ticket.Cancel(now);
            }

            var seatIds = booking.ShowtimeSeats.Select(s => s.Id).ToArray();
            foreach (var seat in booking.ShowtimeSeats)
            {
                seat.ReleaseFromBooking(now);
            }

            if (booking.FoodItems.Count > 0)
            {
                var foodIds = booking.FoodItems.Select(f => f.FoodItemId).Distinct().ToArray();
                var cinemaId = booking.Showtime.Auditorium.CinemaId;
                var inventories = await _db.CinemaFoodInventories
                    .Where(inv => inv.CinemaId == cinemaId && foodIds.Contains(inv.FoodItemId))
                    .ToDictionaryAsync(inv => inv.FoodItemId, cancellationToken);

                foreach (var fi in booking.FoodItems)
                {
                    if (inventories.TryGetValue(fi.FoodItemId, out var inv))
                    {
                        inv.RestoreStock(fi.Quantity, now);
                    }
                }
            }

            if (seatIds.Length > 0)
            {
                await _db.ActiveSeatHolds
                    .Where(h => seatIds.Contains(h.ShowtimeSeatId))
                    .ExecuteDeleteAsync(cancellationToken);
            }

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return (booking.ShowtimeId, seatIds, computedRefund, appliedReason);
        });

        if (releasedSeatIds.Length > 0)
        {
            await NotifySeatsSafeAsync(
                showtimeId,
                releasedSeatIds.Select(id => new SeatStateChangedEvent(id, ShowtimeSeatStatus.Available, null, null, "BookingCancelled")).ToArray(),
                cancellationToken);
        }

        await PersistNotificationSafeAsync(
            userId,
            "BookingCancelled",
            "Đơn đặt vé đã được hủy",
            $"Đơn vé của bạn đã được hủy ({policyLabel}). Số tiền hoàn dự kiến: {refundAmount:N0} đ.",
            "/Bookings/MyBookings",
            cancellationToken);

        return await LoadBookingDetailAsync(bookingId, cancellationToken);
    }

    public async Task<BookingDetailDto> GetBookingByIdAsync(
        Guid bookingId,
        Guid userId,
        bool isStaffOrAdmin,
        CancellationToken cancellationToken = default)
    {
        var dto = await LoadBookingDetailAsync(bookingId, cancellationToken);

        if (!isStaffOrAdmin)
        {
            var ownerId = await _db.Bookings
                .AsNoTracking()
                .Where(b => b.Id == bookingId)
                .Select(b => b.UserId)
                .FirstOrDefaultAsync(cancellationToken);

            if (ownerId != userId)
                throw new DomainException("BOOKING_FORBIDDEN", "You do not have permission to view this booking.");
        }

        return dto;
    }

    public async Task<IReadOnlyCollection<BookingDetailDto>> GetUserBookingsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var bookings = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.ShowtimeSeats).ThenInclude(ss => ss.Seat)
            .Include(b => b.FoodItems)
            .Include(b => b.Payments)
            .Include(b => b.Tickets).ThenInclude(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);

        return bookings.Select(MapBooking).ToArray();
    }

    public async Task ResendTicketEmailAsync(
        Guid bookingId,
        Guid userId,
        bool isStaffOrAdmin,
        CancellationToken cancellationToken = default)
    {
        var booking = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.Tickets).ThenInclude(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

        if (booking is null)
            throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy đơn đặt vé.");

        if (!isStaffOrAdmin && booking.UserId != userId)
            throw new DomainException("BOOKING_FORBIDDEN", "Bạn không có quyền gửi lại email cho đơn này.");

        if (booking.Status != BookingStatus.Confirmed)
            throw new DomainException("BOOKING_NOT_CONFIRMED", "Chỉ có thể gửi lại vé cho đơn hàng đã xác nhận.");

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == booking.UserId, cancellationToken);
        if (user is null || string.IsNullOrWhiteSpace(user.Email))
            throw new DomainException("USER_EMAIL_MISSING", "Không tìm thấy địa chỉ email nhận vé.");

        var seatCodes = booking.Tickets
            .Select(t => t.ShowtimeSeat?.Seat?.SeatCode ?? string.Empty)
            .Where(c => !string.IsNullOrEmpty(c))
            .OrderBy(c => c)
            .ToArray();

        var ticketCodes = booking.Tickets.Select(t => t.TicketCode).ToArray();

        await _emailService.SendBookingConfirmationAsync(
            new BookingConfirmationEmail(
                user.Email,
                user.FullName,
                booking.BookingCode,
                booking.Showtime.Movie.Title,
                booking.Showtime.Auditorium.Cinema.Name,
                booking.Showtime.Auditorium.Name,
                booking.Showtime.StartsAt,
                booking.TotalAmount,
                seatCodes,
                ticketCodes),
            cancellationToken);
    }

    private async Task<BookingDetailDto> LoadBookingDetailAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.ShowtimeSeats).ThenInclude(ss => ss.Seat)
            .Include(b => b.FoodItems)
            .Include(b => b.Payments)
            .Include(b => b.Tickets).ThenInclude(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

        if (booking is null)
            throw new DomainException("BOOKING_NOT_FOUND", "Booking not found.");

        return MapBooking(booking);
    }

    private static BookingDetailDto MapBooking(Booking booking)
    {
        var latestPayment = booking.Payments
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new BookingPaymentDto(
                p.Id, p.Provider, p.ProviderTxId, p.Status, p.Amount, p.PaidAt, p.RefundedAt, p.PaymentMethod))
            .FirstOrDefault();

        var seatCodes = booking.ShowtimeSeats
            .OrderBy(ss => ss.Seat.RowLabel)
            .ThenBy(ss => ss.Seat.ColNumber)
            .Select(ss => ss.Seat.SeatCode)
            .ToArray();

        var tickets = booking.Tickets
            .Select(t => new BookingTicketDto(
                t.Id,
                t.TicketCode,
                t.ShowtimeSeat?.Seat?.SeatCode ?? string.Empty,
                t.Status,
                t.QrImageUrl))
            .ToArray();

        var foodItems = booking.FoodItems
            .Select(f => new BookingFoodItemDto(
                f.FoodItemId,
                f.ItemNameSnapshot,
                f.UnitPrice,
                f.Quantity,
                f.LineTotal,
                f.PickupCode))
            .ToArray();

        return new BookingDetailDto(
            booking.Id,
            booking.BookingCode,
            booking.ShowtimeId,
            booking.Showtime.Movie.Title,
            booking.Showtime.Auditorium.Cinema.Name,
            booking.Showtime.Auditorium.Name,
            booking.Showtime.StartsAt,
            booking.Status,
            booking.SubtotalAmount,
            booking.DiscountAmount,
            booking.TotalAmount,
            booking.ExpiresAt,
            booking.ConfirmedAt,
            booking.CancelledAt,
            seatCodes,
            latestPayment,
            tickets,
            foodItems,
            booking.PriceBreakdownJson,
            booking.RefundAmount,
            booking.CancellationReason);
    }

    public async Task<ExtendHoldResponse> ExtendHoldOnceAsync(
        Guid showtimeId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var settings = await LoadBookingSettingsAsync(cancellationToken);
        var extendMinutes = Math.Clamp(GetIntSetting(settings, "Booking.HoldExtendMinutes", 5), 1, 15);
        var extra = TimeSpan.FromMinutes(extendMinutes);

        var heldSeats = await _db.ShowtimeSeats
            .Where(ss =>
                ss.ShowtimeId == showtimeId &&
                ss.Status == ShowtimeSeatStatus.Held &&
                ss.HeldByUserId == userId &&
                ss.HoldExpiresAt > now)
            .ToListAsync(cancellationToken);

        if (heldSeats.Count == 0)
            throw new DomainException("SEAT_HOLD_EXPIRED_OR_INVALID", "Bạn không có ghế nào đang giữ cho suất chiếu này.");

        foreach (var seat in heldSeats)
        {
            seat.ExtendHoldOnce(userId, now, extra);
        }

        var seatIds = heldSeats.Select(s => s.Id).ToArray();
        var newExpiresAt = heldSeats.Min(s => s.HoldExpiresAt!.Value);

        var activeHolds = await _db.ActiveSeatHolds
            .Where(h => seatIds.Contains(h.ShowtimeSeatId) && h.UserId == userId)
            .ToListAsync(cancellationToken);
        foreach (var h in activeHolds)
        {
            h.ExtendExpiration(newExpiresAt);
        }

        await _db.SaveChangesAsync(cancellationToken);

        await NotifySeatsSafeAsync(
            showtimeId,
            seatIds.Select(id => new SeatStateChangedEvent(id, ShowtimeSeatStatus.Held, userId, newExpiresAt, "HoldExtended")).ToArray(),
            cancellationToken);

        return new ExtendHoldResponse(showtimeId, seatIds, newExpiresAt, extendMinutes);
    }

    public async Task<ShowtimeOverlapWarningDto> CheckOverlappingShowtimesAsync(
        Guid showtimeId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var target = await _db.Showtimes
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == showtimeId, cancellationToken);

        if (target is null)
            return new ShowtimeOverlapWarningDto(false, null, null, null, null);

        var existingBookings = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Where(b =>
                b.UserId == userId &&
                b.Status == BookingStatus.Confirmed &&
                b.ShowtimeId != showtimeId &&
                b.Showtime.Status == ShowtimeStatus.Scheduled &&
                b.Showtime.EndsAt > target.StartsAt &&
                b.Showtime.StartsAt < target.EndsAt)
            .OrderBy(b => b.Showtime.StartsAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingBookings is null)
            return new ShowtimeOverlapWarningDto(false, null, null, null, null);

        var localStart = existingBookings.Showtime.StartsAt.ToOffset(TimeSpan.FromHours(7));
        return new ShowtimeOverlapWarningDto(
            true,
            existingBookings.Showtime.Movie.Title,
            existingBookings.Showtime.StartsAt,
            existingBookings.BookingCode,
            $"Lưu ý: Suất chiếu này trùng giờ với vé \"{existingBookings.Showtime.Movie.Title}\" ({localStart:HH:mm dd/MM}) trong đơn {existingBookings.BookingCode} của bạn.");
    }

    public async Task<IReadOnlyCollection<TicketCategoryDto>> GetTicketCategoriesAsync(
        bool onlineOnly = false,
        CancellationToken cancellationToken = default)
    {
        var query = _db.TicketCategories.AsNoTracking().Where(c => c.IsActive);
        if (onlineOnly)
            query = query.Where(c => c.OnlineEnabled);

        return await query
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new TicketCategoryDto(
                c.Id,
                c.Code,
                c.Name,
                c.Description,
                c.DiscountType.ToString(),
                c.DiscountValue,
                c.OnlineEnabled,
                c.PosEnabled,
                c.RequiresIdCheck,
                c.MinAge,
                c.MaxAge))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<CancellationPolicyTierDto>> GetCancellationPolicyTiersAsync(
        CancellationToken cancellationToken = default)
    {
        return await _db.CancellationPolicyTiers
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderByDescending(t => t.MinHoursBeforeShowtime)
            .Select(t => new CancellationPolicyTierDto(
                t.Id,
                t.Name,
                t.MinHoursBeforeShowtime,
                t.RefundPercentage,
                t.AllowCancellation,
                t.Description))
            .ToListAsync(cancellationToken);
    }

    public async Task<PaymentStatusDto> GetPaymentStatusAsync(
        Guid bookingId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var booking = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Payments)
            .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken)
            ?? throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy đơn đặt vé.");

        if (booking.UserId != userId)
            throw new DomainException("BOOKING_FORBIDDEN", "Bạn không có quyền xem trạng thái thanh toán đơn này.");

        var latestPayment = booking.Payments.OrderByDescending(p => p.CreatedAt).FirstOrDefault();
        var remainingSec = Math.Max(0, (int)(booking.ExpiresAt - now).TotalSeconds);
        var isExpired = booking.Status == BookingStatus.Expired || (booking.Status == BookingStatus.Pending && remainingSec <= 0);
        var paymentState = booking.Status == BookingStatus.Confirmed
            ? "Succeeded"
            : isExpired
                ? "Expired"
                : latestPayment?.Status == PaymentStatus.Failed
                    ? "Failed"
                    : "Processing";

        var canRetry = booking.Status == BookingStatus.Pending && remainingSec > 0;

        return new PaymentStatusDto(
            booking.Id,
            booking.BookingCode,
            booking.Status.ToString(),
            paymentState,
            latestPayment?.PaymentMethod ?? "VietQR",
            canRetry,
            remainingSec);
    }

    public async Task<SuggestVouchersResponse> SuggestBestVouchersAsync(
        SuggestVouchersRequest request,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var showtime = await _db.Showtimes
            .AsNoTracking()
            .Include(s => s.Auditorium)
            .FirstOrDefaultAsync(s => s.Id == request.ShowtimeId, cancellationToken)
            ?? throw new DomainException("SHOWTIME_NOT_FOUND", "Không tìm thấy suất chiếu.");

        var activeVouchers = await _db.Vouchers
            .AsNoTracking()
            .Where(v => v.IsActive)
            .ToListAsync(cancellationToken);

        var usedCountsByVoucher = await _db.Bookings
            .AsNoTracking()
            .Where(b => b.UserId == userId && b.VoucherId != null && b.Status == BookingStatus.Confirmed)
            .GroupBy(b => b.VoucherId!.Value)
            .Select(g => new { VoucherId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.VoucherId, x => x.Count, cancellationToken);

        var suggestions = activeVouchers.Select(v =>
        {
            var userUsed = usedCountsByVoucher.GetValueOrDefault(v.Id, 0);
            var (eligible, discount, reason) = v.EvaluateEligibility(
                request.SubtotalAmount,
                now,
                showtime.MovieId,
                showtime.Auditorium.CinemaId,
                showtime.Auditorium.Experience,
                request.TicketCategoryCode,
                userUsed);

            return new VoucherSuggestionItemDto(
                v.Code,
                v.DiscountType.ToString(),
                v.DiscountValue,
                eligible,
                discount,
                reason);
        })
        .OrderByDescending(x => x.IsEligible)
        .ThenByDescending(x => x.DiscountAmount)
        .ToArray();

        var best = suggestions.FirstOrDefault(s => s.IsEligible && s.DiscountAmount > 0);
        return new SuggestVouchersResponse(best?.Code, best?.DiscountAmount ?? 0m, suggestions);
    }

    private async Task<Dictionary<string, string>> LoadBookingSettingsAsync(CancellationToken cancellationToken)
    {
        var keys = new[]
        {
            "Booking.OnlineSalesCutoffMinutes",
            "Booking.MaxSeatsPerUserPerShowtime",
            "Booking.HoldExtendMinutes",
            "Booking.EnforceAgeRestriction",
            "Booking.EnforceNoOrphanSeat",
            "Booking.YouthCurfewHour"
        };

        return await _db.SystemSettings
            .AsNoTracking()
            .Where(s => keys.Contains(s.Key))
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase, cancellationToken);
    }

    private static int GetIntSetting(IReadOnlyDictionary<string, string> settings, string key, int fallback) =>
        settings.TryGetValue(key, out var raw) && int.TryParse(raw, out var parsed) ? parsed : fallback;

    private static bool GetBoolSetting(IReadOnlyDictionary<string, string> settings, string key, bool fallback) =>
        settings.TryGetValue(key, out var raw) && bool.TryParse(raw, out var parsed) ? parsed : fallback;

    private static (string Code, bool RequiresIdCheck) ParseTicketCategoryFromBreakdown(string? breakdownJson)
    {
        if (string.IsNullOrWhiteSpace(breakdownJson))
            return ("ADULT", false);

        try
        {
            using var doc = JsonDocument.Parse(breakdownJson);
            var root = doc.RootElement;
            var code = root.TryGetProperty("ticketCategoryCode", out var codeEl) ? codeEl.GetString() ?? "ADULT" : "ADULT";
            var reqId = root.TryGetProperty("requiresIdCheck", out var idEl) && idEl.GetBoolean();
            return (code, reqId);
        }
        catch
        {
            return ("ADULT", false);
        }
    }

    private async Task NotifySeatsSafeAsync(
        Guid showtimeId,
        IReadOnlyCollection<SeatStateChangedEvent> changes,
        CancellationToken cancellationToken)
    {
        try
        {
            await _realtimeNotifier.NotifySeatsChangedAsync(showtimeId, changes, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Realtime seat broadcast failed for ShowtimeId={ShowtimeId}", showtimeId);
        }
    }

    private async Task NotifyUserSafeAsync(
        Guid userId,
        BookingRealtimeNotification notification,
        CancellationToken cancellationToken)
    {
        try
        {
            await _realtimeNotifier.NotifyUserBookingAsync(userId, notification, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Realtime user notification failed for UserId={UserId}", userId);
        }
    }

    private async Task PersistNotificationSafeAsync(
        Guid userId,
        string type,
        string title,
        string message,
        string? linkUrl,
        CancellationToken cancellationToken)
    {
        try
        {
            await _notificationService.CreateAsync(userId, type, title, message, linkUrl, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist notification for UserId={UserId}", userId);
        }
    }

    private async Task AwardLoyaltyAndMarkVoucherSafeAsync(
        Guid userId,
        Guid bookingId,
        decimal paidAmount,
        string bookingCode,
        Guid? usedVoucherId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _loyaltyService.AwardBookingPointsAsync(userId, bookingId, paidAmount, bookingCode, cancellationToken);
            if (usedVoucherId.HasValue)
            {
                await _loyaltyService.MarkUserVoucherRedeemedIfOwnedAsync(userId, usedVoucherId.Value, bookingId, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to award loyalty points or mark user voucher redeemed for BookingId={BookingId}", bookingId);
        }
    }

    private static string GenerateCode(string prefix)
    {
        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
        return $"{prefix}-{DateTime.UtcNow:yyyyMMdd}-{suffix}";
    }

    private static string ComputeQrHash(Guid bookingId, Guid showtimeSeatId, string ticketCode)
    {
        var raw = $"{bookingId:N}:{showtimeSeatId:N}:{ticketCode}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
    }
}
