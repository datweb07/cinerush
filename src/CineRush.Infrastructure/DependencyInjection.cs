using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CineRush.Application.Admin;
using CineRush.Application.Auth.Interfaces;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Cinemas;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Loyalty;
using CineRush.Application.Movies.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Application.Watchlist;
using CineRush.Infrastructure.Loyalty;
using CineRush.Infrastructure.Watchlist;
using CineRush.Application.Reviews;
using CineRush.Application.Staff;
using CineRush.Domain.Constants;
using CineRush.Infrastructure.Admin;
using CineRush.Infrastructure.BackgroundJobs;
using CineRush.Infrastructure.Bookings;
using CineRush.Infrastructure.Observability;
using CineRush.Infrastructure.Bookings.Strategies;
using CineRush.Infrastructure.Caching;
using CineRush.Infrastructure.Cinemas;
using CineRush.Infrastructure.Email;
using CineRush.Infrastructure.Identity;
using CineRush.Infrastructure.Messaging;
using CineRush.Infrastructure.Movies;
using CineRush.Infrastructure.Notifications;
using CineRush.Infrastructure.Persistence;
using CineRush.Infrastructure.Persistence.Seed;
using CineRush.Infrastructure.Reviews;
using CineRush.Infrastructure.Services;
using CineRush.Infrastructure.Staff;
using CineRush.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

namespace CineRush.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<CineRushDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(CineRushDbContext).Assembly.FullName);
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelay: TimeSpan.FromSeconds(5),
                    errorCodesToAdd: null);
            });
        });

        services
            .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequiredLength = 8;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<CineRushDbContext>()
            .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>()
            .AddDefaultTokenProviders();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "CineRush.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromHours(12);
            options.SlidingExpiration = true;
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/AccessDenied";

            // Return RFC 7807 ProblemDetails JSON for /api/* instead of HTML redirects
            options.Events.OnRedirectToLogin = async context =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    await WriteProblemAsync(
                        context.HttpContext,
                        StatusCodes.Status401Unauthorized,
                        "Unauthorized",
                        "Authentication is required to access this resource.",
                        "AUTH_UNAUTHORIZED");
                    return;
                }

                context.Response.Redirect(context.RedirectUri);
            };

            options.Events.OnRedirectToAccessDenied = async context =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    await WriteProblemAsync(
                        context.HttpContext,
                        StatusCodes.Status403Forbidden,
                        "Forbidden",
                        "You do not have permission to access this resource.",
                        "AUTH_FORBIDDEN");
                    return;
                }

                context.Response.Redirect(context.RedirectUri);
            };
        });

        var jwtSection = configuration.GetSection(JwtSettings.SectionName);
        services.Configure<JwtSettings>(jwtSection);
        var jwtSettings = jwtSection.Get<JwtSettings>() ?? new JwtSettings();

        var authBuilder = services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = AuthSchemes.Smart;
                options.DefaultAuthenticateScheme = AuthSchemes.Smart;
                options.DefaultChallengeScheme = AuthSchemes.Smart;
            })
            .AddPolicyScheme(AuthSchemes.Smart, "JWT Bearer or Identity Cookie", options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
                    if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        return JwtBearerDefaults.AuthenticationScheme;
                    }

                    // SignalR WebSocket/SSE clients send JWT via query string '?access_token=...'
                    if (context.Request.Path.StartsWithSegments("/hubs") &&
                        context.Request.Query.ContainsKey("access_token"))
                    {
                        return JwtBearerDefaults.AuthenticationScheme;
                    }

                    return IdentityConstants.ApplicationScheme;
                };
            })
            .AddJwtBearer(options =>
            {
                options.SaveToken = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
                        string.IsNullOrWhiteSpace(jwtSettings.SecretKey)
                            ? "DEVELOPMENT_FALLBACK_ONLY_DO_NOT_USE_IN_PRODUCTION_32B"
                            : jwtSettings.SecretKey)),
                    ClockSkew = TimeSpan.FromSeconds(30)
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                        {
                            context.Token = accessToken;
                        }
                        return Task.CompletedTask;
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        await WriteProblemAsync(
                            context.HttpContext,
                            StatusCodes.Status401Unauthorized,
                            "Unauthorized",
                            string.IsNullOrWhiteSpace(context.ErrorDescription)
                                ? "Invalid or expired bearer token."
                                : context.ErrorDescription,
                            "AUTH_INVALID_TOKEN");
                    },
                    OnForbidden = async context =>
                    {
                        await WriteProblemAsync(
                            context.HttpContext,
                            StatusCodes.Status403Forbidden,
                            "Forbidden",
                            "You do not have permission to access this resource.",
                            "AUTH_FORBIDDEN");
                    }
                };
            });

        var googleClientId = configuration["Authentication:Google:ClientId"];
        var googleClientSecret = configuration["Authentication:Google:ClientSecret"];
        if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
        {
            authBuilder.AddOAuth("Google", "Google", options =>
            {
                options.ClientId = googleClientId;
                options.ClientSecret = googleClientSecret;
                options.CallbackPath = "/signin-google";
                options.SignInScheme = IdentityConstants.ExternalScheme;
                options.AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
                options.TokenEndpoint = "https://oauth2.googleapis.com/token";
                options.UserInformationEndpoint = "https://www.googleapis.com/oauth2/v2/userinfo";
                options.Scope.Add("openid");
                options.Scope.Add("profile");
                options.Scope.Add("email");
                options.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "id");
                options.ClaimActions.MapJsonKey(ClaimTypes.Name, "name");
                options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
                options.ClaimActions.MapJsonKey("picture", "picture");
                options.Events = new OAuthEvents
                {
                    OnCreatingTicket = async ctx =>
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Get, ctx.Options.UserInformationEndpoint);
                        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ctx.AccessToken);
                        using var response = await ctx.Backchannel.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ctx.HttpContext.RequestAborted);
                        response.EnsureSuccessStatusCode();
                        using var userDoc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ctx.HttpContext.RequestAborted));
                        ctx.RunClaimActions(userDoc.RootElement);
                    }
                };
            });
        }

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AuthPolicies.RequireAdmin, policy => policy.RequireRole(AppRoles.Admin));
            options.AddPolicy(AuthPolicies.RequireStaffOrAdmin, policy => policy.RequireRole(AppRoles.Admin, AppRoles.Staff));
            options.AddPolicy(AuthPolicies.RequireAuthenticated, policy => policy.RequireAuthenticatedUser());
        });

        services.Configure<BookingOptions>(configuration.GetSection(BookingOptions.SectionName));
        services.Configure<VnPayOptions>(configuration.GetSection(VnPayOptions.SectionName));
        services.Configure<CloudinaryOptions>(configuration.GetSection(CloudinaryOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));

        services.AddHttpClient("EmailHttpApi", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ =>
            {
                var config = ConfigurationOptions.Parse(redisConnectionString);
                config.AbortOnConnectFail = false;
                config.ConnectRetry = 2;
                config.ConnectTimeout = 3000;
                return ConnectionMultiplexer.Connect(config);
            });
        }

        services.AddHttpContextAccessor();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();

        services.AddSingleton<ICacheMetricsTracker, CacheMetricsTracker>();
        services.AddSingleton<CineRushBusinessMetrics>();
        services.AddSingleton<ICacheService, RedisCacheAsideService>();

        services.AddSingleton<IQrCodeGenerator, PngQrCodeGenerator>();
        services.AddSingleton<IImageStorageService, CloudinaryImageStorageService>();
        services.AddScoped<IEmailService, HttpEmailService>();

        services.AddSingleton<IQueueMetricsTracker, QueueMetricsTracker>();
        services.AddSingleton<InProcessBookingChannel>();
        services.AddSingleton<RabbitMqBookingConfirmedPublisher>();
        services.AddSingleton<IBookingConfirmedPublisher>(sp => sp.GetRequiredService<RabbitMqBookingConfirmedPublisher>());
        services.AddSingleton<IRabbitMqMessagePublisher>(sp => sp.GetRequiredService<RabbitMqBookingConfirmedPublisher>());
        services.AddScoped<IBookingPostConfirmationProcessor, BookingPostConfirmationProcessor>();
        services.AddHostedService<BookingConfirmedConsumerHostedService>();

        services.AddSingleton<InProcessShowtimeCancellationChannel>();
        services.AddSingleton<IShowtimeCancelledPublisher, RabbitMqShowtimeCancelledPublisher>();
        services.AddScoped<IShowtimeCancellationProcessor, ShowtimeCancellationProcessor>();
        services.AddHostedService<ShowtimeCancelledConsumerHostedService>();

        services.AddScoped<IMovieCatalogService, MovieCatalogService>();
        services.AddScoped<IMovieRecommendationService, MovieRecommendationService>();
        services.AddScoped<ICinemaCatalogService, CinemaCatalogService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<ILoyaltyService, LoyaltyService>();
        services.AddScoped<CineRush.Application.Wallet.IWalletService, CineRush.Infrastructure.Wallet.WalletService>();
        services.AddScoped<CineRush.Application.Wallet.IGiftCardService, CineRush.Infrastructure.Wallet.GiftCardService>();
        services.AddScoped<CineRush.Application.Wallet.IInvoiceService, CineRush.Infrastructure.Invoices.InvoiceService>();
        services.AddScoped<CineRush.Application.Wallet.IBirthdayRewardService, BirthdayRewardService>();
        services.AddHostedService<BirthdayRewardBackgroundService>();
        services.AddScoped<IWatchlistService, WatchlistService>();
        services.AddSingleton<IPaymentSignatureService, HmacPaymentSignatureService>();
        services.TryAddScoped<IRealtimeSeatNotifier, NullRealtimeSeatNotifier>();
        services.AddScoped<ISeatHoldStrategy, OptimisticSeatHoldStrategy>();
        services.AddScoped<ISeatHoldStrategy, PessimisticSeatHoldStrategy>();
        services.AddScoped<ISeatHoldStrategy, UniqueConstraintSeatHoldStrategy>();
        services.AddScoped<ISeatHoldStrategy, RedisLockSeatHoldStrategy>();
        services.AddScoped<IFoodCatalogService, FoodCatalogService>();
        services.AddScoped<IPaymentGateway, MockPaymentGateway>();
        services.AddScoped<IPaymentGateway, VnPaySandboxPaymentGateway>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<CineRush.Application.Bookings.DTOs.IRoomLayoutService, RoomLayoutService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<ITicketCheckInService, TicketCheckInService>();
        services.AddScoped<IAdminManagementService, AdminManagementService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<CineRush.Application.Account.IAccountPrivacyAndSupportService, CineRush.Infrastructure.Privacy.AccountPrivacyAndSupportService>();
        services.AddScoped<IAdminOperationsService, AdminOperationsService>();
        services.AddScoped<IShowtimeAndShiftOperationsService, ShowtimeAndShiftOperationsService>();
        services.AddScoped<ICmsAndSettingsService, CmsAndSettingsService>();
        services.AddScoped<IDlqManagementService, DlqManagementService>();
        services.AddScoped<IStaffOperationsService, StaffOperationsService>();
        services.AddScoped<ISeatHoldSweeper, SeatHoldSweeper>();
        services.AddHostedService<SeatHoldSweeperHostedService>();
        services.AddHostedService<CinemaMaintenanceHostedService>();

        services.AddScoped<DatabaseSeeder>();

        services.AddHealthChecks()
            .AddDbContextCheck<CineRushDbContext>("postgres", tags: ["ready"]);

        return services;
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string title,
        string detail,
        string errorCode)
    {
        if (context.Response.HasStarted)
            return;

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
