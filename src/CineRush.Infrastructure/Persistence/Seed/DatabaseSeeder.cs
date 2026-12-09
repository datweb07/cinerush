using CineRush.Domain.Constants;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.Persistence.Seed;

public sealed class DatabaseSeeder
{
    private readonly CineRushDbContext _db;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        CineRushDbContext db,
        RoleManager<IdentityRole<Guid>> roleManager,
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration,
        ILogger<DatabaseSeeder> logger)
    {
        _db = db;
        _roleManager = roleManager;
        _userManager = userManager;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync();
        await SeedMembershipTiersAsync(cancellationToken);
        await SeedUsersAsync();
        await SeedCatalogAndShowtimesAsync(cancellationToken);
        await SeedRichCatalogIfEnabledAsync(cancellationToken);
        await SeedVouchersAsync(cancellationToken);
        await SeedFoodItemsAsync(cancellationToken);
        await SeedCinemaFoodInventoriesAsync(cancellationToken);
        await SeedPricingAndPoliciesAsync(cancellationToken);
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

        var now = DateTimeOffset.UtcNow;
        var hall1Imax = new Auditorium(cinema1.Id, "Hall 1 - IMAX", 6, 8);
        hall1Imax.UpdateGeometry("IMAX", 14.5, 7.6, 0.18, 4.2, 1.15, 0.62, 0.42, [2, 6], now);
        var hall2Std = new Auditorium(cinema1.Id, "Hall 2 - Standard", 6, 8);
        hall2Std.UpdateGeometry("Standard", 9.5, 4.2, 0.0, 3.6, 1.00, 0.58, 0.26, [4], now);
        var hall1Dolby = new Auditorium(cinema2.Id, "Hall 1 - Dolby", 6, 8);
        hall1Dolby.UpdateGeometry("Dolby", 12.0, 5.2, 0.08, 3.8, 1.10, 0.62, 0.34, [2, 6], now);

        var auditoriums = new[] { hall1Imax, hall2Std, hall1Dolby };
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
                    var isAccessible = r == 0 && (c == 1 || c == auditorium.TotalCols) && auditorium.Experience == "Standard";
                    seats.Add(new Seat(auditorium.Id, rowLabels[r], c, seatType, isActive: true, isAccessible: isAccessible));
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
        var desiredCmsPages = new[]
        {
            new CmsPage("gioi-thieu", "Giới thiệu CineRush",
                "CineRush là hệ thống rạp chiếu phim hiện đại mang đến trải nghiệm điện ảnh chuẩn quốc tế với phòng chiếu IMAX, Dolby Atmos cùng dịch vụ đặt vé trực tuyến nhanh chóng và tiện lợi."),
            new CmsPage("dieu-khoan", "Điều khoản sử dụng",
                "Khách hàng vui lòng xuất trình mã QR vé điện tử tại cửa soát vé trước giờ chiếu ít nhất 15 phút. Vé đã qua giờ chiếu không hỗ trợ hoàn/đổi."),
            new CmsPage("bao-mat", "Chính sách bảo mật",
                "CineRush cam kết bảo vệ thông tin cá nhân của khách hàng, chỉ sử dụng cho mục đích xác nhận vé, tích điểm thành viên và hỗ trợ chăm sóc khách hàng."),
            new CmsPage("chinh-sach-huy-ve", "Chính sách hủy & hoàn vé",
                "Hỗ trợ hủy và hoàn theo bậc thời gian cấu hình (mặc định trước 24 giờ hoàn 100%, từ 2–24 giờ hoàn 50%, trong vòng 2 giờ trước giờ chiếu không hỗ trợ hoàn)."),
            new CmsPage("quy-dinh-do-tuoi", "Quy định phân loại độ tuổi phim",
                "Phim được phân loại theo quy định của Cục Điện ảnh Việt Nam: P (Mọi lứa tuổi), K (Dưới 13 tuổi cần người bảo hộ đi cùng), T13 (Từ 13 tuổi), T16 (Từ 16 tuổi), T18 (Từ 18 tuổi). Khách hàng xem phim T16/T18 vui lòng mang theo giấy tờ tùy thân có ảnh để nhân viên kiểm tra tại cửa soát vé."),
            new CmsPage("quy-dinh-do-an-mang-vao", "Quy định đồ ăn & thức uống mang vào rạp",
                "Để giữ vệ sinh phòng chiếu và đảm bảo trải nghiệm chung, CineRush không cho phép mang thức ăn nặng mùi, đồ uống có cồn hoặc vật sắc nhọn từ bên ngoài vào phòng chiếu. Nước suối đóng chai cá nhân được phép mang theo."),
            new CmsPage("bao-ve-du-lieu-ca-nhan", "Bảo vệ dữ liệu cá nhân (NĐ 13/2023/NĐ-CP)",
                "Tuân thủ Nghị định 13/2023/NĐ-CP về bảo vệ dữ liệu cá nhân, khách hàng có quyền xem, xuất toàn bộ dữ liệu cá nhân, rút lại sự đồng ý tiếp thị/cookie hoặc yêu cầu ẩn danh tài khoản bất cứ lúc nào tại mục Hồ sơ cá nhân. Chứng từ giao dịch tài chính vẫn được lưu trữ theo quy định pháp luật kế toán."),
            new CmsPage("khuyen-mai", "Chương trình khuyến mãi & Ưu đãi",
                "Cập nhật các chương trình đồng giá trong tuần, ưu đãi thành viên theo hạng 12 tháng, quà tặng tháng sinh nhật và ưu đãi combo bắp nước tại toàn hệ thống rạp CineRush.")
        };

        var existingSlugs = (await _db.CmsPages.AsNoTracking().Select(p => p.Slug).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var page in desiredCmsPages)
        {
            if (!existingSlugs.Contains(page.Slug))
            {
                await _db.CmsPages.AddAsync(page, cancellationToken);
            }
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

        var desiredSettings = new[]
        {
            new SystemSetting("Booking.SeatHoldMinutes", "8", "Booking", "Thời gian giữ ghế tạm thời (phút)"),
            new SystemSetting("Booking.CancellationNoticeHours", "2", "Booking", "Hạn hủy vé trước giờ chiếu (giờ)"),
            new SystemSetting("Booking.OnlineSalesCutoffMinutes", "15", "Booking", "Đóng bán vé trực tuyến trước giờ chiếu (phút)"),
            new SystemSetting("Booking.MaxSeatsPerOrder", "8", "Booking", "Số ghế tối đa mỗi đơn đặt vé"),
            new SystemSetting("Booking.MaxSeatsPerUserPerShowtime", "8", "Booking", "Số ghế tối đa mỗi khách cho một suất chiếu"),
            new SystemSetting("Booking.HoldExtendMinutes", "5", "Booking", "Số phút gia hạn giữ ghế (tối đa 1 lần)"),
            new SystemSetting("Booking.EnforceAgeRestriction", "false", "Booking", "Bắt buộc kiểm tra độ tuổi T16/T18 theo ngày sinh khi giữ ghế"),
            new SystemSetting("Booking.EnforceNoOrphanSeat", "false", "Booking", "Chặn để lại 1 ghế trống lẻ giữa ghế đã chọn và ghế đã bán/lối đi"),
            new SystemSetting("Booking.YouthCurfewHour", "22", "Booking", "Khung giờ muộn hạn chế khách dưới 16 tuổi (giờ địa phương)"),
            new SystemSetting("Invoice.RequestWindowDays", "7", "Invoice", "Số ngày tối đa sau khi mua vé cho phép yêu cầu xuất hóa đơn VAT"),
            new SystemSetting("GiftCard.DefaultValidityDays", "365", "GiftCard", "Thời hạn sử dụng mặc định của thẻ quà tặng (ngày)"),
            new SystemSetting("Loyalty.BirthdayDiscountPercent", "30", "Loyalty", "Phần trăm giảm giá voucher quà sinh nhật thành viên"),
            new SystemSetting("Showtime.AdsMinutes", "15", "Showtime", "Thời lượng quảng cáo / trailer mặc định trước phim (phút)"),
            new SystemSetting("Showtime.CleaningMinutes", "15", "Showtime", "Thời gian dọn phòng mặc định sau mỗi suất chiếu (phút)"),
            new SystemSetting("Feature.EnableLoyalty", "true", "FeatureFlags", "Bật chương trình tích & đổi điểm thành viên"),
            new SystemSetting("Feature.EnableFoodOrdering", "true", "FeatureFlags", "Cho phép đặt bắp nước/combo cùng vé"),
            new SystemSetting("feature.seat3d.enabled", "true", "FeatureFlags", "Bật chế độ xem phòng chiếu 3D và xem thử từ ghế"),
            new SystemSetting("Reviews.RequireConfirmedBooking", "false", "Reviews", "Chỉ cho phép khách đã mua vé gửi đánh giá"),
            new SystemSetting("Brand.Hotline", "1900 6868", "Brand", "Số hotline chăm sóc khách hàng"),
            new SystemSetting("Brand.WorkingHours", "08:00 – 22:00 (Thứ 2 – Chủ nhật)", "Brand", "Giờ làm việc tổng đài chăm sóc khách hàng"),
            new SystemSetting("Brand.SupportEmail", "hotro@cinerush.vn", "Brand", "Email hỗ trợ khách hàng")
        };

        var existingKeys = (await _db.SystemSettings.AsNoTracking().Select(s => s.Key).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var setting in desiredSettings)
        {
            if (!existingKeys.Contains(setting.Key))
            {
                await _db.SystemSettings.AddAsync(setting, cancellationToken);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedCinemaFoodInventoriesAsync(CancellationToken cancellationToken)
    {
        if (await _db.CinemaFoodInventories.AnyAsync(cancellationToken))
            return;

        var cinemaIds = await _db.Cinemas.AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken);
        var foodIds = await _db.FoodItems.AsNoTracking().Select(f => f.Id).ToListAsync(cancellationToken);
        if (cinemaIds.Count == 0 || foodIds.Count == 0)
            return;

        var rows = new List<CinemaFoodInventory>();
        foreach (var cId in cinemaIds)
        {
            foreach (var fId in foodIds)
            {
                rows.Add(new CinemaFoodInventory(cId, fId, stockQuantity: 200, isAvailable: true));
            }
        }

        await _db.CinemaFoodInventories.AddRangeAsync(rows, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedPricingAndPoliciesAsync(CancellationToken cancellationToken)
    {
        if (!await _db.TicketCategories.AnyAsync(cancellationToken))
        {
            await _db.TicketCategories.AddRangeAsync(
            [
                new TicketCategory("ADULT", "Người lớn", "Giá vé tiêu chuẩn áp dụng cho mọi khách hàng.", DiscountType.Percentage, 0m, onlineEnabled: true, posEnabled: true, requiresIdCheck: false, sortOrder: 1),
                new TicketCategory("STUDENT", "Học sinh - Sinh viên / U22", "Áp dụng tại quầy khi xuất trình thẻ HSSV hoặc CCCD dưới 22 tuổi.", DiscountType.Percentage, 20m, onlineEnabled: false, posEnabled: true, requiresIdCheck: true, minAge: 12, maxAge: 22, sortOrder: 2),
                new TicketCategory("CHILD", "Trẻ em", "Áp dụng tại quầy cho trẻ em dưới 1,3m hoặc dưới 12 tuổi.", DiscountType.Percentage, 30m, onlineEnabled: false, posEnabled: true, requiresIdCheck: true, minAge: 3, maxAge: 12, sortOrder: 3),
                new TicketCategory("SENIOR", "Người cao tuổi", "Áp dụng tại quầy cho khách hàng từ 55 tuổi trở lên (xuất trình CCCD).", DiscountType.Percentage, 25m, onlineEnabled: false, posEnabled: true, requiresIdCheck: true, minAge: 55, maxAge: null, sortOrder: 4),
                new TicketCategory("MEMBER", "Thành viên CineRush", "Ưu đãi thành viên đã đăng nhập tài khoản CineRush.", DiscountType.Percentage, 5m, onlineEnabled: true, posEnabled: true, requiresIdCheck: false, sortOrder: 5)
            ], cancellationToken);
        }

        if (!await _db.SeatSurchargeRules.AnyAsync(cancellationToken))
        {
            // Defaults reproduce exact Showtime.CalculateSeatPrice multipliers (Standard 1.0, VIP 1.25, Couple 2.10)
            await _db.SeatSurchargeRules.AddRangeAsync(
            [
                new SeatSurchargeRule("Phụ thu ghế VIP", SeatType.Vip, null, 1.25m, 0m, 10),
                new SeatSurchargeRule("Phụ thu ghế đôi (Couple)", SeatType.Couple, null, 2.10m, 0m, 10),
                new SeatSurchargeRule("Ghế tiêu chuẩn", SeatType.Standard, null, 1.00m, 0m, 1)
            ], cancellationToken);
        }

        if (!await _db.CancellationPolicyTiers.AnyAsync(cancellationToken))
        {
            await _db.CancellationPolicyTiers.AddRangeAsync(
            [
                new CancellationPolicyTier("Hủy trước từ 24 giờ", 24, 100m, true, "Hoàn 100% giá trị đơn hàng khi hủy trước giờ chiếu ít nhất 24 giờ."),
                new CancellationPolicyTier("Hủy trước từ 2 đến dưới 24 giờ", 2, 50m, true, "Hoàn 50% giá trị đơn hàng khi hủy trước giờ chiếu từ 2 đến dưới 24 giờ."),
                new CancellationPolicyTier("Hủy trong vòng 2 giờ trước giờ chiếu", 0, 0m, false, "Không hỗ trợ hủy hoặc hoàn tiền trong vòng 2 giờ trước giờ chiếu.")
            ], cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Config-gated rich catalog seeder (>= 30 movies) enabled via Database:SeedRichCatalog=true.
    /// Kept false by default so existing unit/integration tests expecting 5 seeded movies remain green.
    /// </summary>
    private async Task SeedRichCatalogIfEnabledAsync(CancellationToken cancellationToken)
    {
        if (!_configuration.GetValue<bool>("Database:SeedRichCatalog"))
            return;

        var existingCount = await _db.Movies.CountAsync(cancellationToken);
        if (existingCount >= 30)
            return;

        var genres = await _db.Genres.ToListAsync(cancellationToken);
        if (genres.Count == 0)
            return;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var specs = new (string Title, string Slug, string Director, int Duration, string Rating, MovieStatus Status, int DayOffset, string Language, string Format)[]
        {
            ("Địa Đạo: Mặt Trời Trong Bóng Tối", "dia-dao-mat-troi-trong-bong-toi", "Bùi Thạc Chuyên", 128, "T16", MovieStatus.NowShowing, -10, "Tiếng Việt - Phụ đề Anh", "2D"),
            ("Lật Mặt 8: Vòng Tay Nắng", "lat-mat-8-vong-tay-nang", "Lý Hải", 135, "T13", MovieStatus.NowShowing, -5, "Tiếng Việt", "2D"),
            ("Thám Tử Kiên: Kỳ Án Không Đầu", "tham-tu-kien-ky-an-khong-dau", "Victor Vũ", 131, "T16", MovieStatus.NowShowing, -7, "Tiếng Việt", "2D"),
            ("Bố Già Trở Lại", "bo-gia-tro-lai", "Trấn Thành", 126, "T13", MovieStatus.NowShowing, -14, "Tiếng Việt", "2D"),
            ("Dune: Messiah", "dune-messiah", "Denis Villeneuve", 162, "T13", MovieStatus.NowShowing, -3, "Tiếng Anh - Phụ đề Việt", "IMAX"),
            ("Mission: Impossible - Final Reckoning", "mission-impossible-final-reckoning", "Christopher McQuarrie", 158, "T16", MovieStatus.NowShowing, -6, "Tiếng Anh - Phụ đề Việt", "IMAX"),
            ("Avatar: Fire and Ash", "avatar-fire-and-ash", "James Cameron", 185, "T13", MovieStatus.ComingSoon, 15, "Tiếng Anh - Phụ đề Việt", "IMAX 3D"),
            ("Spider-Man: Brand New Day", "spider-man-brand-new-day", "Destin Daniel Cretton", 142, "T13", MovieStatus.ComingSoon, 20, "Tiếng Anh - Phụ đề Việt", "IMAX"),
            ("Zootopia 2", "zootopia-2", "Jared Bush", 108, "P", MovieStatus.NowShowing, -4, "Lồng tiếng Việt", "2D"),
            ("Inside Out 3", "inside-out-3", "Kelsey Mann", 102, "P", MovieStatus.ComingSoon, 25, "Lồng tiếng Việt", "2D"),
            ("Conan: Dư Ảnh Của Độc Nhãn", "conan-du-anh-cua-doc-nhan", "Katsuya Shigehara", 110, "K", MovieStatus.NowShowing, -8, "Tiếng Nhật - Phụ đề Việt", "2D"),
            ("Doraemon: Nobita Và Vương Quốc Tranh", "doraemon-vuong-quoc-tranh", "Yukiyo Teramoto", 105, "P", MovieStatus.NowShowing, -12, "Lồng tiếng Việt", "2D"),
            ("Ghibli: Lâu Đài Bay Của Howl (Remaster)", "lau-dai-bay-cua-howl", "Hayao Miyazaki", 119, "P", MovieStatus.NowShowing, -9, "Tiếng Nhật - Phụ đề Việt", "2D"),
            ("Exhuma 2: Hồi Chuông Cổ Mộ", "exhuma-2-hoi-chuong-co-mo", "Jang Jae-hyun", 134, "T18", MovieStatus.NowShowing, -2, "Tiếng Hàn - Phụ đề Việt", "2D"),
            ("Train to Busan: Peninsula Zero", "train-to-busan-zero", "Yeon Sang-ho", 118, "T18", MovieStatus.ComingSoon, 18, "Tiếng Hàn - Phụ đề Việt", "4DX"),
            ("The Batman: Part II", "the-batman-part-ii", "Matt Reeves", 165, "T16", MovieStatus.ComingSoon, 30, "Tiếng Anh - Phụ đề Việt", "IMAX"),
            ("Interstellar (IMAX Re-release)", "interstellar-imax", "Christopher Nolan", 169, "T13", MovieStatus.NowShowing, -1, "Tiếng Anh - Phụ đề Việt", "IMAX"),
            ("F1: Apex Velocity", "f1-apex-velocity", "Joseph Kosinski", 145, "T13", MovieStatus.NowShowing, -11, "Tiếng Anh - Phụ đề Việt", "4DX"),
            ("Jurassic World: Rebirth", "jurassic-world-rebirth", "Gareth Edwards", 136, "T13", MovieStatus.NowShowing, -13, "Tiếng Anh - Phụ đề Việt", "IMAX"),
            ("Superman: Legacy", "superman-legacy", "James Gunn", 138, "T13", MovieStatus.NowShowing, -15, "Tiếng Anh - Phụ đề Việt", "IMAX"),
            ("Fantastic Four: First Steps", "fantastic-four-first-steps", "Matt Shakman", 129, "T13", MovieStatus.NowShowing, -16, "Tiếng Anh - Phụ đề Việt", "2D"),
            ("Quỷ Nhập Tràng", "quy-nhap-trang", "Pom Nguyễn", 122, "T18", MovieStatus.NowShowing, -17, "Tiếng Việt", "2D"),
            ("Nhà Gia Tiên", "nha-gia-tien", "Huỳnh Lập", 117, "T18", MovieStatus.NowShowing, -18, "Tiếng Việt", "2D"),
            ("Cám: Ngoại Truyện", "cam-ngoai-truyen", "Trần Hữu Tấn", 121, "T18", MovieStatus.ComingSoon, 12, "Tiếng Việt", "2D"),
            ("Mai - Phiên Bản Đạo Diễn", "mai-phien-ban-dao-dien", "Trấn Thành", 136, "T18", MovieStatus.NowShowing, -20, "Tiếng Việt", "2D"),
            ("Kung Fu Panda 5", "kung-fu-panda-5", "Mike Mitchell", 98, "P", MovieStatus.ComingSoon, 28, "Lồng tiếng Việt", "2D"),
            ("Wicked: For Good", "wicked-for-good", "Jon M. Chu", 148, "P", MovieStatus.ComingSoon, 22, "Tiếng Anh - Phụ đề Việt", "2D")
        };

        var existingSlugs = (await _db.Movies.AsNoTracking().Select(m => m.Slug).ToListAsync(cancellationToken)).ToHashSet();
        var added = new List<Movie>();
        var idx = 0;

        foreach (var s in specs)
        {
            if (existingSlugs.Contains(s.Slug))
                continue;

            var m = new Movie(
                s.Title,
                s.Slug,
                $"Tác phẩm điện ảnh đặc sắc do {s.Director} thực hiện, mang đến trải nghiệm hình ảnh và âm thanh sống động tại hệ thống rạp CineRush.",
                s.Director,
                "Dàn diễn viên thực lực hàng đầu",
                s.Duration,
                today.AddDays(s.DayOffset),
                s.Status,
                s.Rating,
                language: s.Language,
                format: s.Format,
                isFeatured: idx < 3);

            m.MovieGenres.Add(new MovieGenre(m.Id, genres[idx % genres.Count].Id));
            added.Add(m);
            idx++;
        }

        if (added.Count > 0)
        {
            await _db.Movies.AddRangeAsync(added, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded {Count} additional rich-catalog movies (total now >= 30).", added.Count);
        }
    }
}
