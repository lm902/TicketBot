using Microsoft.EntityFrameworkCore;

namespace TicketBot;

internal sealed class CacheEntry
{
    public string Key { get; set; } = string.Empty;

    public byte[] Value { get; set; } = [];

    public DateTimeOffset? AbsoluteExpiration { get; set; }

    /// <summary>Sliding window in ticks; null when the entry does not slide.</summary>
    public long? SlidingTicks { get; set; }

    public DateTimeOffset LastAccessed { get; set; }
}

internal sealed class CacheDbContext(DbContextOptions<CacheDbContext> options) : DbContext(options)
{
    public DbSet<CacheEntry> Entries => Set<CacheEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<CacheEntry>().HasKey(e => e.Key);
}
