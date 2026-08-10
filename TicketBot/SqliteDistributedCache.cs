using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace TicketBot;

/// <summary>
/// SQLite-backed <see cref="IDistributedCache"/> so buffered thread transcripts survive a restart.
/// Uses a short-lived scope per operation because the Teams turn-state loader is a singleton.
/// </summary>
internal sealed class SqliteDistributedCache(IDbContextFactory<CacheDbContext> dbFactory) : IDistributedCache
{
    // The sync members are required by the interface but unused: TurnStateLoader only calls the
    // async ones. Blocking here is acceptable only because nothing on a request path reaches it.
    public byte[]? Get(string key) => GetAsync(key).GetAwaiter().GetResult();

    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(token);

        var entry = await db.Entries.FirstOrDefaultAsync(e => e.Key == key, token);
        if (entry is null)
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        if (IsExpired(entry, now))
        {
            db.Entries.Remove(entry);
            await db.SaveChangesAsync(token);
            return null;
        }

        if (entry.SlidingTicks is not null)
        {
            entry.LastAccessed = now;
            await db.SaveChangesAsync(token);
        }

        return entry.Value;
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
        SetAsync(key, value, options).GetAwaiter().GetResult();

    public async Task SetAsync(
        string key,
        byte[] value,
        DistributedCacheEntryOptions options,
        CancellationToken token = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(token);

        var now = DateTimeOffset.UtcNow;
        var entry = await db.Entries.FirstOrDefaultAsync(e => e.Key == key, token);
        if (entry is null)
        {
            entry = new CacheEntry { Key = key };
            db.Entries.Add(entry);
        }

        entry.Value = value;
        entry.LastAccessed = now;
        entry.SlidingTicks = options.SlidingExpiration?.Ticks;
        entry.AbsoluteExpiration = options.AbsoluteExpiration
            ?? (options.AbsoluteExpirationRelativeToNow is { } relative ? now + relative : null);

        await db.SaveChangesAsync(token);
    }

    public void Refresh(string key) => RefreshAsync(key).GetAwaiter().GetResult();

    public Task RefreshAsync(string key, CancellationToken token = default) => GetAsync(key, token);

    public void Remove(string key) => RemoveAsync(key).GetAwaiter().GetResult();

    public async Task RemoveAsync(string key, CancellationToken token = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(token);
        await db.Entries.Where(e => e.Key == key).ExecuteDeleteAsync(token);
    }

    private static bool IsExpired(CacheEntry entry, DateTimeOffset now) =>
        (entry.AbsoluteExpiration is { } absolute && absolute <= now)
        || (entry.SlidingTicks is { } sliding && entry.LastAccessed.AddTicks(sliding) <= now);
}
