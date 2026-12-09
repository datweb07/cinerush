using CineRush.Domain.Entities;
using CineRush.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Persistence;

public class CineRushDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public CineRushDbContext(DbContextOptions<CineRushDbContext> options) : base(options)
    {
    }

    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<MovieGenre> MovieGenres => Set<MovieGenre>();
    public DbSet<MovieReview> MovieReviews => Set<MovieReview>();
    public DbSet<Cinema> Cinemas => Set<Cinema>();
    public DbSet<Auditorium> Auditoriums => Set<Auditorium>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<Showtime> Showtimes => Set<Showtime>();
    public DbSet<ShowtimeSeat> ShowtimeSeats => Set<ShowtimeSeat>();
    public DbSet<ActiveSeatHold> ActiveSeatHolds => Set<ActiveSeatHold>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<FoodItem> FoodItems => Set<FoodItem>();
    public DbSet<OrderFoodItem> OrderFoodItems => Set<OrderFoodItem>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<UserFavorite> UserFavorites => Set<UserFavorite>();
    public DbSet<MembershipTier> MembershipTiers => Set<MembershipTier>();
    public DbSet<LoyaltyTransaction> LoyaltyTransactions => Set<LoyaltyTransaction>();
    public DbSet<UserVoucher> UserVouchers => Set<UserVoucher>();
    public DbSet<ReviewReport> ReviewReports => Set<ReviewReport>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<PricingRule> PricingRules => Set<PricingRule>();
    public DbSet<TicketCategory> TicketCategories => Set<TicketCategory>();
    public DbSet<SeatSurchargeRule> SeatSurchargeRules => Set<SeatSurchargeRule>();
    public DbSet<CancellationPolicyTier> CancellationPolicyTiers => Set<CancellationPolicyTier>();
    public DbSet<WalletAccount> WalletAccounts => Set<WalletAccount>();
    public DbSet<WalletLedgerEntry> WalletLedgerEntries => Set<WalletLedgerEntry>();
    public DbSet<GiftCard> GiftCards => Set<GiftCard>();
    public DbSet<InvoiceRequest> InvoiceRequests => Set<InvoiceRequest>();
    public DbSet<CinemaFoodInventory> CinemaFoodInventories => Set<CinemaFoodInventory>();
    public DbSet<BirthdayReward> BirthdayRewards => Set<BirthdayReward>();
    public DbSet<SeatBlock> SeatBlocks => Set<SeatBlock>();
    public DbSet<CashShift> CashShifts => Set<CashShift>();
    public DbSet<CinemaStaffAssignment> CinemaStaffAssignments => Set<CinemaStaffAssignment>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<Banner> Banners => Set<Banner>();
    public DbSet<CmsPage> CmsPages => Set<CmsPage>();
    public DbSet<FaqItem> Faqs => Set<FaqItem>();
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<TicketCheckIn> TicketCheckIns => Set<TicketCheckIn>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasPostgresExtension("pg_trgm");

        builder.Entity<ApplicationUser>(b =>
        {
            b.ToTable("users");
            b.Property(u => u.FullName).HasMaxLength(150).IsRequired();
            b.Property(u => u.AvatarUrl).HasMaxLength(500);
            b.Property(u => u.AvatarPublicId).HasMaxLength(255);
        });
        builder.Entity<IdentityRole<Guid>>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        builder.ApplyConfigurationsFromAssembly(typeof(CineRushDbContext).Assembly);
        builder.UseSnakeCaseNaming();
    }
}
