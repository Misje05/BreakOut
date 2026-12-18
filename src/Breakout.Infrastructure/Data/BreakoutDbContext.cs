using Breakout.Core.Domain;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Breakout.Infrastructure.Data;

public class BreakoutDbContext(DbContextOptions<BreakoutDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<PriceBar> PriceBars => Set<PriceBar>();
    public DbSet<FundamentalSnapshot> FundamentalSnapshots => Set<FundamentalSnapshot>();
    public DbSet<Strategy> Strategies => Set<Strategy>();
    public DbSet<Condition> Conditions => Set<Condition>();
    public DbSet<StrategyMatchState> StrategyMatchStates => Set<StrategyMatchState>();
    public DbSet<Signal> Signals => Set<Signal>();
    public DbSet<ScreeningRun> ScreeningRuns => Set<ScreeningRun>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    /// <summary>ASP.NET Core Data Protection keys, so login cookies survive container restarts.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Instrument>(e =>
        {
            e.Property(x => x.Ticker).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Exchange).HasMaxLength(10);
            e.HasIndex(x => new { x.Exchange, x.Ticker }).IsUnique();
        });

        b.Entity<PriceBar>(e =>
        {
            e.HasKey(x => new { x.InstrumentId, x.Date });
            e.HasOne<Instrument>().WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Open).HasPrecision(18, 4);
            e.Property(x => x.High).HasPrecision(18, 4);
            e.Property(x => x.Low).HasPrecision(18, 4);
            e.Property(x => x.Close).HasPrecision(18, 4);
        });

        b.Entity<FundamentalSnapshot>(e =>
        {
            e.HasKey(x => new { x.InstrumentId, x.AsOf });
            e.HasOne<Instrument>().WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.PeRatio).HasPrecision(18, 4);
            e.Property(x => x.MarketCap).HasPrecision(24, 2);
            e.Property(x => x.DividendYieldPct).HasPrecision(9, 4);
            e.Property(x => x.Currency).HasMaxLength(3);
        });

        b.Entity<Strategy>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasMany(x => x.Conditions).WithOne().HasForeignKey(x => x.StrategyId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Condition>(e =>
        {
            e.Property(x => x.Threshold).HasPrecision(24, 4);
        });

        b.Entity<StrategyMatchState>(e =>
        {
            e.HasKey(x => new { x.StrategyId, x.InstrumentId });
            e.HasOne<Strategy>().WithMany().HasForeignKey(x => x.StrategyId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Instrument>().WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Signal>(e =>
        {
            e.Property(x => x.Message).HasMaxLength(1000);
            e.HasOne(x => x.Strategy).WithMany().HasForeignKey(x => x.StrategyId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Instrument).WithMany().HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TriggeredAt);
        });

        b.Entity<AppSetting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.Value).HasMaxLength(1000);
        });

        b.Entity<ScreeningRun>(e =>
        {
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.RequestedAt);
            e.HasOne<Strategy>().WithMany().HasForeignKey(x => x.StrategyId).OnDelete(DeleteBehavior.SetNull);
        });
    }
}

/// <summary>Used only by <c>dotnet ef</c> when creating migrations.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<BreakoutDbContext>
{
    public BreakoutDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<BreakoutDbContext>()
            .UseNpgsql("Host=localhost;Database=breakout;Username=breakout;Password=design-time-only")
            .Options);
}
