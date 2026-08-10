using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;

namespace TicketBot.Tests;

public class SqliteDistributedCacheTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"ticketbot-test-{Guid.NewGuid():N}.db");
    private ServiceProvider _provider = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddDbContextFactory<CacheDbContext>(o => o.UseSqlite($"Data Source={_dbPath}"));
        services.AddSingleton<IDistributedCache, SqliteDistributedCache>();
        _provider = services.BuildServiceProvider();

        await using var db = await _provider.GetRequiredService<IDbContextFactory<CacheDbContext>>().CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _provider.DisposeAsync();
        SqliteConnectionPoolReset();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task RoundTripsAValue()
    {
        var cache = _provider.GetRequiredService<IDistributedCache>();

        await cache.SetAsync("k", [1, 2, 3], new DistributedCacheEntryOptions());

        Assert.Equal<byte[]>([1, 2, 3], (await cache.GetAsync("k"))!);
    }

    [Fact]
    public async Task ReturnsNullForMissingKey() =>
        Assert.Null(await _provider.GetRequiredService<IDistributedCache>().GetAsync("absent"));

    [Fact]
    public async Task OverwritesAnExistingKey()
    {
        var cache = _provider.GetRequiredService<IDistributedCache>();

        await cache.SetAsync("k", [1], new DistributedCacheEntryOptions());
        await cache.SetAsync("k", [9, 9], new DistributedCacheEntryOptions());

        Assert.Equal<byte[]>([9, 9], (await cache.GetAsync("k"))!);
    }

    [Fact]
    public async Task RemovesAKey()
    {
        var cache = _provider.GetRequiredService<IDistributedCache>();

        await cache.SetAsync("k", [1], new DistributedCacheEntryOptions());
        await cache.RemoveAsync("k");

        Assert.Null(await cache.GetAsync("k"));
    }

    [Fact]
    public async Task TreatsAnExpiredEntryAsMissing()
    {
        var cache = _provider.GetRequiredService<IDistributedCache>();

        await cache.SetAsync("k", [1], new DistributedCacheEntryOptions
        {
            AbsoluteExpiration = DateTimeOffset.UtcNow.AddSeconds(-1),
        });

        Assert.Null(await cache.GetAsync("k"));
    }

    [Fact]
    public async Task SurvivesADroppedProviderAsRestartWould()
    {
        await _provider.GetRequiredService<IDistributedCache>()
            .SetAsync("thread", [7], new DistributedCacheEntryOptions());

        // A fresh provider over the same file stands in for a process restart.
        var services = new ServiceCollection();
        services.AddDbContextFactory<CacheDbContext>(o => o.UseSqlite($"Data Source={_dbPath}"));
        services.AddSingleton<IDistributedCache, SqliteDistributedCache>();
        await using var restarted = services.BuildServiceProvider();

        Assert.Equal<byte[]>([7], (await restarted.GetRequiredService<IDistributedCache>().GetAsync("thread"))!);
    }

    // SQLite keeps the file handle pooled, so release it before deleting the temp database.
    private static void SqliteConnectionPoolReset() =>
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
}
