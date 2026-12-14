using Breakout.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Breakout.Infrastructure.Data;

public static class DatabaseInitializer
{
    /// <summary>Applies migrations, retrying while PostgreSQL starts up.</summary>
    public static async Task MigrateAsync(BreakoutDbContext db, ILogger log, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.Database.MigrateAsync(ct);
                return;
            }
            catch (Exception ex) when (attempt < 30 && ex is not OperationCanceledException)
            {
                log.LogWarning("Database not ready (attempt {Attempt}): {Message}", attempt, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }

    /// <summary>Waits until another service (the api) has applied all migrations.</summary>
    public static async Task WaitForMigrationsAsync(BreakoutDbContext db, ILogger log, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                if (await db.Database.CanConnectAsync(ct) && !(await db.Database.GetPendingMigrationsAsync(ct)).Any()) return;
                log.LogInformation("Waiting for database migrations…");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogInformation("Waiting for database: {Message}", ex.Message);
            }
            await Task.Delay(TimeSpan.FromSeconds(3), ct);
        }
    }

    /// <summary>
    /// Syncs the instrument universe with a CSV file (<c>ticker,name</c>): adds new tickers, updates names,
    /// reactivates listed ones and deactivates tickers no longer in the file. History is kept.
    /// </summary>
    public static async Task SeedUniverseAsync(BreakoutDbContext db, string path, ILogger log, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            log.LogWarning("Universe file {Path} not found; instruments not seeded", path);
            return;
        }

        var rows = (await File.ReadAllLinesAsync(path, ct))
            .Skip(1)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split(',', 2))
            .Where(f => f.Length == 2)
            .Select(f => (Ticker: f[0].Trim().ToUpperInvariant(), Name: f[1].Trim()))
            .DistinctBy(r => r.Ticker)
            .ToList();

        var existing = await db.Instruments.Where(i => i.Exchange == "OSL").ToDictionaryAsync(i => i.Ticker, ct);
        foreach (var (ticker, name) in rows)
        {
            if (existing.Remove(ticker, out var instrument))
            {
                instrument.Name = name;
                instrument.IsActive = true;
            }
            else
            {
                db.Instruments.Add(new Instrument { Ticker = ticker, Name = name, Exchange = "OSL" });
            }
        }
        foreach (var removed in existing.Values) removed.IsActive = false;

        await db.SaveChangesAsync(ct);
        log.LogInformation("Universe: {Count} active instruments from {Path}", rows.Count, path);
    }

    /// <summary>Adds the built-in strategy templates once (inactive), so users have something to start from.</summary>
    public static async Task SeedTemplatesAsync(BreakoutDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (await db.Strategies.AnyAsync(ct)) return;

        var now = clock.GetUtcNow();
        db.Strategies.Add(new Strategy
        {
            Name = "Fallen kjempe",
            IsActive = false,
            CreatedAt = now,
            UpdatedAt = now,
            Conditions =
            [
                new() { Position = 0, Kind = ConditionKind.MarketCap, Operator = ComparisonOperator.GreaterThan, Threshold = 50 },
                new() { Position = 1, Kind = ConditionKind.DrawdownFromHighPct, Operator = ComparisonOperator.GreaterThan, Threshold = 30, Period = 252 },
                new() { Position = 2, Kind = ConditionKind.PeRatio, Operator = ComparisonOperator.LessThan, Threshold = 10 },
            ],
        });
        db.Strategies.Add(new Strategy
        {
            Name = "Oversolgt i opptrend",
            IsActive = false,
            CreatedAt = now,
            UpdatedAt = now,
            Conditions =
            [
                new() { Position = 0, Kind = ConditionKind.PriceVsSmaPct, Operator = ComparisonOperator.GreaterThan, Threshold = 0, Period = 200 },
                new() { Position = 1, Kind = ConditionKind.Rsi, Operator = ComparisonOperator.LessThan, Threshold = 30, Period = 14 },
            ],
        });
        await db.SaveChangesAsync(ct);
    }
}
