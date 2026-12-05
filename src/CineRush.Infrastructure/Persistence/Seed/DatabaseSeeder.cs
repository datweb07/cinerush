using CineRush.Domain.Constants;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.Persistence.Seed;

public sealed class DatabaseSeeder
{
    private readonly CineRushDbContext _db;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        CineRushDbContext db,
        RoleManager<IdentityRole<Guid>> roleManager,
        UserManager<ApplicationUser> userManager,
        ILogger<DatabaseSeeder> logger)
    {
        _db = db;
        _roleManager = roleManager;
        _userManager = userManager;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync();
        await SeedMembershipTiersAsync(cancellationToken);
        await SeedUsersAsync();
        await SeedCatalogAndShowtimesAsync(cancellationToken);
        await SeedVouchersAsync(cancellationToken);
        await SeedFoodItemsAsync(cancellationToken);
        await SeedCmsAndSettingsAsync(cancellationToken);
    }

    private async Task SeedRolesAsync()
    {
        foreach (var roleName in AppRoles.All)
        {
            if (!await _roleManager.RoleExistsAsync(roleName))
            {
                await _roleManager.CreateAsync(new IdentityRole<Guid>(roleName));
            }
        }
    }

    private async Task SeedUsersAsync()
    {
        await EnsureUserAsync("admin@cinerush.local", "CineRush Admin", "Admin@123456", AppRoles.Admin);
        await EnsureUserAsync("staff@cinerush.local", "CineRush Ticket Staff", "Staff@123456", AppRoles.Staff);
        await EnsureUserAsync("customer@cinerush.local", "Nguyen Van Demo", "Customer@123456", AppRoles.Customer);
    }

    private async Task EnsureUserAsync(string email, string fullName, string password, string role)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is not null)
            return;

        user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            CreatedAt = DateTimeOffset.UtcNow
        };

        var result = await _userManager.CreateAsync(user, password);
        if (result.Succeeded)
        {
            await _userManager.AddToRoleAsync(user, role);
            _logger.LogInformation("Seeded default {Role} user: {Email}", role, email);
        }
        else
        {
            _logger.LogWarning("Failed to seed user {Email}: {Errors}", email, string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }

    private async Task SeedCatalogAndShowtimesAsync(CancellationToken cancellationToken)
    {
        if (await _db.Movies.AnyAsync(cancellationToken))
            return;

        var genres = new[]
        {
            new Genre("Action", "action"),
            new Genre("Sci-Fi", "sci-fi"),
            new Genre("Drama", "drama"),
            new Genre("Thriller", "thriller"),
            new Genre("Animation", "animation"),
            new Genre("Comedy", "comedy")
        };
        await _db.Genres.AddRangeAsync(genres, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var movies = new[]
        {
            new Movie(
                "Interstellar Horizon",
                "interstellar-horizon",
                "A deep-space crew races across a collapsing wormhole to secure humanity's last habitable colony.",
                "Christopher Vance",
                "Elena Morales, Kenji Sato, Liam O'Connor",
                148,
                today.AddDays(-14),
                MovieStatus.NowShowing,
                "T13",
                trailerUrl: "https://www.youtube.com/watch?v=zSWdZVtXT7E",
                language: "Tiếng Anh - Phụ đề Việt",
                format: "IMAX",
                isFeatured: true),
            new Movie(
                "Saigon Midnight Drift",
                "saigon-midnight-drift",
                "An undercover mechanic infiltrates an underground street-racing syndicate across Ho Chi Minh City.",
                "Minh Khoa Tran",
                "Quoc Anh, Thanh Truc, Hoang Nam",
                118,
                today.AddDays(-7),
                MovieStatus.NowShowing,
                "T16",
                trailerUrl: "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
                language: "Tiếng Việt - Phụ đề Anh",
                format: "2D",
                isFeatured: true),
            new Movie(
                "Echoes of the Glass City",
                "echoes-of-the-glass-city",
                "A forensic sound engineer uncovers a hidden message buried inside a city-wide broadcast.",
                "Hana Park",
                "Min-ji Seo, Daniel Brooks",
                126,
                today.AddDays(-3),
                MovieStatus.NowShowing,
                "T16",
                trailerUrl: "https://www.youtube.com/watch?v=EXeTwQWrcwY",
                language: "Tiếng Hàn - Phụ đề Việt",
                format: "Dolby",
                isFeatured: true),
            new Movie(
                "Cloud Whiskers: Sky Express",
                "cloud-whiskers-sky-express",
                "A curious apprentice conductor boards a floating train to return a lost star before sunrise.",
                "Aoi Takahashi",
                "Yuki Arai, Noah Reed",
                98,
                today.AddDays(-10),
                MovieStatus.NowShowing,
                "P",
                trailerUrl: "https://www.youtube.com/watch?v=ByXuk9QqQkk",
                language: "Tiếng Nhật - Lồng tiếng Việt",
                format: "3D",
                isFeatured: false),
            new Movie(
                "Quantum Heist 2099",
                "quantum-heist-2099",
                "Four hackers synchronize a heist across three parallel timelines inside an orbital vault.",
                "David Lindqvist",
                "Maya Lin, Carlos Mendez, Chloe Hart",
                134,
                today.AddDays(21),
                MovieStatus.ComingSoon,
                "T13",
                trailerUrl: "https://www.youtube.com/watch?v=YoHD9XEInc0",
                language: "Tiếng Anh - Phụ đề Việt",
                format: "IMAX",
                isFeatured: false)
        };

        await _db.Movies.AddRangeAsync(movies, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        var movieGenres = new[]
        {
            new MovieGenre(movies[0].Id, genres[1].Id),
            new MovieGenre(movies[0].Id, genres[2].Id),
            new MovieGenre(movies[1].Id, genres[0].Id),
            new MovieGenre(movies[1].Id, genres[3].Id),
            new MovieGenre(movies[2].Id, genres[3].Id),
            new MovieGenre(movies[2].Id, genres[2].Id),
            new MovieGenre(movies[3].Id, genres[4].Id),
            new MovieGenre(movies[3].Id, genres[5].Id),
            new MovieGenre(movies[4].Id, genres[0].Id),
            new MovieGenre(movies[4].Id, genres[1].Id)
        };
        await _db.MovieGenres.AddRangeAsync(movieGenres, cancellationToken);

        var cinema1 = new Cinema(
            "CineRush District 1",
            "TP. Hồ Chí Minh",
            "123 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh",
            phone: "1900 6868 (nhánh 1)",
            latitude: 10.7745,
            longitude: 106.7037,
            openingHours: "08:00 - 23:30");
        var cinema2 = new Cinema(
            "CineRush Thủ Đức",
            "TP. Hồ Chí Minh",
            "240 Võ Văn Ngân, TP. Thủ Đức, TP. Hồ Chí Minh",
            phone: "1900 6868 (nhánh 2)",
            latitude: 10.8505,
            longitude: 106.7627,
            openingHours: "08:30 - 23:30");
        await _db.Cinemas.AddRangeAsync([cinema1, cinema2], cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        var auditoriums = new[]
        {
            new Auditorium(cinema1.Id, "Hall 1 - IMAX", 6, 8),
            new Auditorium(cinema1.Id, "Hall 2 - Standard", 6, 8),
            new Auditorium(cinema2.Id, "Hall 1 - Dolby", 6, 8)
        };
        await _db.Auditoriums.AddRangeAsync(auditoriums, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        var seatsByAuditorium = new Dictionary<Guid, List<Seat>>();
        var rowLabels = new[] { "A", "B", "C", "D", "E", "F" };

        foreach (var auditorium in auditoriums)
        {
            var seats = new List<Seat>();
            for (var r = 0; r < auditorium.TotalRows; r++)
            {
                var seatType = r switch
                {
                    <= 2 => SeatType.Standard,
                    <= 4 => SeatType.Vip,
                    _ => SeatType.Couple
                };

                for (var c = 1; c <= auditorium.TotalCols; c++)
                {
                    seats.Add(new Seat(auditorium.Id, rowLabels[r], c, seatType));
                }
            }

            seatsByAuditorium[auditorium.Id] = seats;
            await _db.Seats.AddRangeAsync(seats, cancellationToken);
        }
        await _db.SaveChangesAsync(cancellationToken);

        // Seed showtimes for the next 3 days (NowShowing movies only)
        var baseUtcDay = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        var slots = new[] { 9, 13, 17, 20 };
        var showtimes = new List<Showtime>();
        var showtimeSeats = new List<ShowtimeSeat>();

        for (var dayOffset = 0; dayOffset < 3; dayOffset++)
        {
            for (var i = 0; i < 4; i++)
            {
                var movie = movies[i];
                var auditorium = auditoriums[i % auditoriums.Length];
                var startsAt = baseUtcDay.AddDays(dayOffset).AddHours(slots[i]);
                var endsAt = startsAt.AddMinutes(movie.DurationMinutes + 15);
                var basePrice = auditorium.Name.Contains("IMAX", StringComparison.OrdinalIgnoreCase) ? 120_000m : 85_000m;

                var showtime = new Showtime(movie.Id, auditorium.Id, startsAt, endsAt, basePrice);
                showtimes.Add(showtime);

                foreach (var seat in seatsByAuditorium[auditorium.Id])
                {
                    showtimeSeats.Add(new ShowtimeSeat(showtime.Id, seat.Id, showtime.CalculateSeatPrice(seat.SeatType)));
                }
            }
        }

        await _db.Showtimes.AddRangeAsync(showtimes, cancellationToken);
        await _db.ShowtimeSeats.AddRangeAsync(showtimeSeats, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Seeded {Movies} movies, {Cinemas} cinemas, {Auditoriums} auditoriums, {Showtimes} showtimes, and {Seats} showtime seats.",
            movies.Length, 2, auditoriums.Length, showtimes.Count, showtimeSeats.Count);
    }

    private async Task SeedVouchersAsync(CancellationToken cancellationToken)
    {
        if (await _db.Vouchers.AnyAsync(cancellationToken))
            return;

        var now = DateTimeOffset.UtcNow;
        var vouchers = new[]
        {
            new Voucher("WELCOME20", DiscountType.Percentage, 20m, 100_000m, 50_000m, 500, now.AddDays(-1), now.AddMonths(3)),
            new Voucher("FLAT30K", DiscountType.FixedAmount, 30_000m, 150_000m, null, 200, now.AddDays(-1), now.AddMonths(3))
        };

        await _db.Vouchers.AddRangeAsync(vouchers, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded {Count} sample vouchers.", vouchers.Length);
    }

    private async Task SeedFoodItemsAsync(CancellationToken cancellationToken)
    {
        if (await _db.FoodItems.AnyAsync(cancellationToken))
            return;

        var items = new[]
        {
            new FoodItem("Combo Solo", "1 Bắp ngọt cỡ lớn + 1 Nước ngọt tươi cỡ lớn", "Combo", 89_000m, sortOrder: 1),
            new FoodItem("Combo Couple", "1 Bắp phô mai/caramel lớn + 2 Nước ngọt tươi cỡ lớn", "Combo", 139_000m, sortOrder: 2),
            new FoodItem("Combo Gia Đình", "2 Bắp lớn + 4 Nước ngọt lớn + 1 Snack khoai tây", "Combo", 249_000m, sortOrder: 3),
            new FoodItem("Bắp Rang Bơ Caramel (Lớn)", "Bắp rang nóng giòn phủ sốt caramel thơm béo", "Bắp rang", 55_000m, sortOrder: 4),
            new FoodItem("Nước Ngọt Tươi (Lớn)", "Coca-Cola / Sprite / Fanta mát lạnh ly lớn", "Nước uống", 35_000m, sortOrder: 5),
            new FoodItem("Nước Suối Tinh Khiết", "Chai 500ml ướp lạnh", "Nước uống", 20_000m, sortOrder: 6)
        };

        await _db.FoodItems.AddRangeAsync(items, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded {Count} F&B food/combo items.", items.Length);
    }

    private async Task SeedMembershipTiersAsync(CancellationToken cancellationToken)
    {
        if (await _db.MembershipTiers.AnyAsync(cancellationToken))
            return;

        var tiers = new[]
        {
            new MembershipTier("MEMBER", "Thành viên", 0, 1.0m, 0m, "#6c757d", 1),
            new MembershipTier("SILVER", "Hạng Bạc", 500, 1.25m, 3m, "#94a3b8", 2),
            new MembershipTier("GOLD", "Hạng Vàng", 2000, 1.5m, 5m, "#eab308", 3),
            new MembershipTier("PLATINUM", "Bạch Kim", 5000, 2.0m, 10m, "#38bdf8", 4)
        };

        await _db.MembershipTiers.AddRangeAsync(tiers, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded {Count} membership tiers.", tiers.Length);
    }

    private async Task SeedCmsAndSettingsAsync(CancellationToken cancellationToken)
    {
        if (!await _db.CmsPages.AnyAsync(cancellationToken))
        {
            await _db.CmsPages.AddRangeAsync(
            [
                new CmsPage("gioi-thieu", "Giới thiệu CineRush",
                    "CineRush là hệ thống rạp chiếu phim hiện đại mang đến trải nghiệm điện ảnh chuẩn quốc tế với phòng chiếu IMAX, Dolby Atmos cùng dịch vụ đặt vé trực tuyến nhanh chóng và tiện lợi."),
                new CmsPage("dieu-khoan", "Điều khoản sử dụng",
                    "Khách hàng vui lòng xuất trình mã QR vé điện tử tại cửa soát vé trước giờ chiếu ít nhất 15 phút. Vé đã qua giờ chiếu không hỗ trợ hoàn/đổi."),
                new CmsPage("bao-mat", "Chính sách bảo mật",
                    "CineRush cam kết bảo vệ thông tin cá nhân của khách hàng, chỉ sử dụng cho mục đích xác nhận vé, tích điểm thành viên và hỗ trợ chăm sóc khách hàng."),
                new CmsPage("chinh-sach-huy-ve", "Chính sách hủy & hoàn vé",
                    "Hỗ trợ hủy và hoàn 100% giá trị đơn vé trực tuyến trước giờ chiếu ít nhất 2 giờ. Sau thời điểm này, vé không thể hủy trực tuyến.")
            ], cancellationToken);
        }

        if (!await _db.Faqs.AnyAsync(cancellationToken))
        {
            await _db.Faqs.AddRangeAsync(
            [
                new FaqItem("Đặt vé", "Tôi có thể giữ ghế trong bao lâu trước khi thanh toán?",
                    "Hệ thống giữ ghế tối đa 8 phút để bạn hoàn tất chọn bắp nước và thanh toán. Sau thời gian này, ghế sẽ tự động mở lại.", 1),
                new FaqItem("Hủy & Hoàn vé", "Chính sách hủy vé và hoàn tiền như thế nào?",
                    "Bạn có thể hủy vé trực tiếp tại mục 'Vé của tôi' trước giờ chiếu tối thiểu 2 giờ để được hoàn 100% giá trị đơn.", 2),
                new FaqItem("Thành viên", "Điểm thưởng thành viên được tính ra sao?",
                    "Mỗi 10.000đ chi tiêu được tích 1 điểm nhân với hệ số hạng thành viên (từ x1.0 đến x2.0). Điểm có thể đổi lấy voucher giảm giá trực tiếp.", 3),
                new FaqItem("Tại rạp", "Tôi có cần in vé giấy khi đến rạp không?",
                    "Không cần. Bạn chỉ cần xuất trình mã QR vé điện tử trong mục 'Vé của tôi' hoặc email xác nhận tại cổng soát vé.", 4)
            ], cancellationToken);
        }

        if (!await _db.SystemSettings.AnyAsync(cancellationToken))
        {
            await _db.SystemSettings.AddRangeAsync(
            [
                new SystemSetting("Booking.SeatHoldMinutes", "8", "Booking", "Thời gian giữ ghế tạm thời (phút)"),
                new SystemSetting("Booking.CancellationNoticeHours", "2", "Booking", "Hạn hủy vé trước giờ chiếu (giờ)"),
                new SystemSetting("Feature.EnableLoyalty", "true", "FeatureFlags", "Bật chương trình tích & đổi điểm thành viên"),
                new SystemSetting("Feature.EnableFoodOrdering", "true", "FeatureFlags", "Cho phép đặt bắp nước/combo cùng vé"),
                new SystemSetting("Reviews.RequireConfirmedBooking", "false", "Reviews", "Chỉ cho phép khách đã mua vé gửi đánh giá"),
                new SystemSetting("Brand.Hotline", "1900 6868", "Brand", "Số hotline chăm sóc khách hàng"),
                new SystemSetting("Brand.SupportEmail", "hotro@cinerush.vn", "Brand", "Email hỗ trợ khách hàng")
            ], cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
