using CineRush.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace CineRush.IntegrationTests.Infrastructure;

public sealed class CineRushWebFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("cinerush_test")
        .WithUsername("cinerush")
        .WithPassword("cinerush_test_pwd")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder()
        .WithImage("valkey/valkey:8-alpine")
        .Build();

    public bool EnableRateLimiting { get; init; } = false;
    public int BookingWritePermitLimit { get; init; } = 30;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        // UseSetting has higher precedence than appsettings.Development.json in WebApplication.CreateBuilder
        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
        builder.UseSetting("Database:AutoMigrateAndSeed", "true");
        builder.UseSetting("Jwt:SecretKey", "Integration_Test_Jwt_Secret_Key_At_Least_32_Bytes_Long!");
        builder.UseSetting("Booking:MockWebhookSecret", "Integration_Test_Webhook_Secret_2026!");
        builder.UseSetting("RateLimiting:Enabled", EnableRateLimiting.ToString());
        builder.UseSetting("RateLimiting:BookingWritePermitLimit", BookingWritePermitLimit.ToString());
    }

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _redis.DisposeAsync().AsTask());
    }
}
