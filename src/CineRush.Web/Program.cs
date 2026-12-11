using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.Extensions.WebEncoders;
using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using CineRush.Application;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Common.Localization;
using CineRush.Infrastructure;
using Microsoft.AspNetCore.Localization;
using CineRush.Infrastructure.Persistence;
using CineRush.Infrastructure.Persistence.Seed;
using CineRush.Web.Hubs;
using CineRush.Web.Infrastructure;
using CineRush.Web.Models;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using StackExchange.Redis;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace CineRush.Web;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.Host.UseSerilog((context, services, loggerConfig) =>
        {
            loggerConfig
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "CineRush")
                .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] [{CorrelationId}] {SourceContext}: {Message:lj}{NewLine}{Exception}");
        });

        // Support dynamic PORT env var injected by Render / Cloud Run / Container Apps
        var envPort = Environment.GetEnvironmentVariable("PORT");
        if (!string.IsNullOrWhiteSpace(envPort) &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
        {
            builder.WebHost.UseUrls($"http://+:{envPort}");
        }

        if (!builder.Environment.IsDevelopment())
        {
            var jwtKey = builder.Configuration["Jwt:SecretKey"];
            if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
            {
                throw new InvalidOperationException("Jwt:SecretKey must be provided via environment variable (Jwt__SecretKey) with at least 32 bytes in non-development environments.");
            }
        }

        builder.Services.AddControllersWithViews();
        builder.Services.Configure<WebEncoderOptions>(options =>
        {
            options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All);
        });
        builder.Services.Configure<CinemaBrandOptions>(builder.Configuration.GetSection(CinemaBrandOptions.SectionName));
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddCineRushRateLimiting(builder.Configuration);

        builder.Services.AddSingleton<ISignalRConnectionTracker, SignalRConnectionTracker>();
        builder.Services.AddScoped<IRealtimeSeatNotifier, SignalRSeatNotifier>();
        builder.Services.AddSingleton<CineRushMetrics>();
        builder.Services.AddSingleton<IMessageLocalizer>(sp =>
        {
            var env = sp.GetRequiredService<IWebHostEnvironment>();
            var contentPath = Path.Combine(env.ContentRootPath, "messages");
            var resolvedPath = Directory.Exists(contentPath)
                ? contentPath
                : Path.Combine(AppContext.BaseDirectory, "messages");
            return new JsonMessageLocalizer(resolvedPath);
        });
        builder.Services.AddHttpClient("ElasticsearchLocal", client => client.Timeout = TimeSpan.FromSeconds(15));

        var otlpEndpoint = builder.Configuration["Observability:OtlpEndpoint"];
        var otelBuilder = builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName: "CineRush.Web", serviceVersion: "1.0.0"))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(opt =>
                    {
                        opt.Filter = ctx =>
                            !ctx.Request.Path.StartsWithSegments("/health") &&
                            !ctx.Request.Path.StartsWithSegments("/metrics");
                    })
                    .AddHttpClientInstrumentation();

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    tracing.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(CineRushMetrics.MeterName)
                    .AddMeter(CineRush.Infrastructure.Observability.CineRushBusinessMetrics.MeterName)
                    .AddPrometheusExporter();

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    metrics.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
                }
            });

        var signalRBuilder = builder.Services.AddSignalR(options =>
        {
            options.EnableDetailedErrors = builder.Environment.IsDevelopment();
            options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        });

        var redisConnectionString = builder.Configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            signalRBuilder.AddStackExchangeRedis(redisConnectionString, options =>
            {
                options.Configuration.ChannelPrefix = RedisChannel.Literal("CineRush");
                options.Configuration.AbortOnConnectFail = false;
            });
        }

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });

        builder.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
            options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
                ["application/json", "application/problem+json", "image/svg+xml"]);
        });
        builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

        builder.Services.AddOutputCache(options =>
        {
            options.AddPolicy(OutputCachePolicyNames.MoviesCatalog, new BypassableOutputCachePolicy(TimeSpan.FromSeconds(30), "movies"));
            options.AddPolicy(OutputCachePolicyNames.MovieDetail, new BypassableOutputCachePolicy(TimeSpan.FromSeconds(30), "movies"));
        });

        builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

        builder.Services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = ctx =>
            {
                ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
            };
        });
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

        builder.Services
            .AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(1, 0);
                options.AssumeDefaultVersionWhenUnspecified = true;
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddMvc()
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            });

        builder.Services.AddTransient<IConfigureOptions<SwaggerGenOptions>, ConfigureSwaggerOptions>();
        builder.Services.AddSwaggerGen();

        var app = builder.Build();

        // Force registration of custom OpenTelemetry observable gauges & business meters at startup
        _ = app.Services.GetRequiredService<CineRushMetrics>();
        _ = app.Services.GetRequiredService<CineRush.Infrastructure.Observability.CineRushBusinessMetrics>();

        var supportedCultures = new[] { "vi-VN", "vi", "en-US", "en" };
        var localizationOptions = new RequestLocalizationOptions()
            .SetDefaultCulture("vi-VN")
            .AddSupportedCultures(supportedCultures)
            .AddSupportedUICultures(supportedCultures);
        localizationOptions.RequestCultureProviders = new List<IRequestCultureProvider>
        {
            new QueryStringRequestCultureProvider(),
            new CookieRequestCultureProvider()
        };
        app.UseRequestLocalization(localizationOptions);

        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            context.Response.Headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=(self)";
            if (!context.Request.Path.StartsWithSegments("/swagger"))
            {
                context.Response.Headers["Content-Security-Policy"] =
                    "default-src 'self'; " +
                    "script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net; " +
                    "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
                    "font-src 'self' https://fonts.gstatic.com data:; " +
                    "img-src 'self' data: blob: https:; " +
                    "frame-src 'self' https://www.youtube-nocookie.com https://www.openstreetmap.org; " +
                    "connect-src 'self' ws: wss:;";
            }
            await next();
        });

        app.UseForwardedHeaders();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging();
        app.UseExceptionHandler("/Home/Error");
        app.UseWhen(
            ctx => !ctx.Request.Path.StartsWithSegments("/api") &&
                   !ctx.Request.Path.StartsWithSegments("/health") &&
                   !ctx.Request.Path.StartsWithSegments("/metrics") &&
                   !ctx.Request.Path.StartsWithSegments("/hubs"),
            branch => branch.UseStatusCodePagesWithReExecute("/Home/StatusCode/{0}"));

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        if (app.Configuration.GetValue<bool>("Database:AutoMigrateAndSeed"))
        {
            await ApplyMigrationsAndSeedAsync(app);
        }

        var enableSwagger = app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled");
        if (enableSwagger)
        {
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                var provider = app.Services.GetRequiredService<IApiVersionDescriptionProvider>();
                foreach (var description in provider.ApiVersionDescriptions)
                {
                    options.SwaggerEndpoint(
                        $"/swagger/{description.GroupName}/swagger.json",
                        $"CineRush API {description.GroupName.ToUpperInvariant()}");
                }
            });
        }

        app.UseResponseCompression();
        var useHttpsRedirection = app.Configuration.GetValue("HttpsRedirection:Enabled", defaultValue: string.IsNullOrWhiteSpace(envPort));
        if (useHttpsRedirection)
        {
            app.UseHttpsRedirection();
        }
        app.UseRouting();

        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseOutputCache();

        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false
        });

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready"),
            ResponseWriter = async (context, report) =>
            {
                context.Response.ContentType = "application/json";
                var payload = new
                {
                    status = report.Status.ToString(),
                    totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
                    checks = report.Entries.Select(e => new
                    {
                        name = e.Key,
                        status = e.Value.Status.ToString(),
                        durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2),
                        error = e.Value.Exception?.Message
                    })
                };
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
            }
        });

        app.MapPrometheusScrapingEndpoint("/metrics");

        app.MapHub<SeatHub>("/hubs/seats");
        app.MapHub<NotificationHub>("/hubs/notifications");

        app.MapStaticAssets();
        app.MapControllerRoute(
            name: "default",
            pattern: "{controller=Home}/{action=Index}/{id?}")
            .WithStaticAssets();

        await app.RunAsync();
    }

    private static async Task ApplyMigrationsAndSeedAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        try
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            await db.Database.MigrateAsync();

            var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
            await seeder.SeedAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Database migration/seeding failed on startup. Ensure PostgreSQL is running (docker compose up -d postgres).");
        }
    }
}
