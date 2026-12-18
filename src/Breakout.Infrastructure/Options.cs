namespace Breakout.Infrastructure;

public sealed class TelegramOptions
{
    public const string Section = "Telegram";
    public string? BotToken { get; set; }
    /// <summary>Comma-separated chat IDs. The bot ignores every other chat and only sends alerts to these.</summary>
    public string? AllowedChatIds { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BotToken);

    public IReadOnlySet<long> ParsedChatIds =>
        (AllowedChatIds ?? "")
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => long.TryParse(s, out var id) ? id : (long?)null)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .ToHashSet();
}

public sealed class MarketDataOptions
{
    public const string Section = "MarketData";
    /// <summary>"demo" (synthetic), "csv" (your own files) or "eodhd" (licensed, your own API key).</summary>
    public string Provider { get; set; } = "demo";
    public string CsvDirectory { get; set; } = "data/csv";
    /// <summary>Personal API key for the provider (EODHD). Never logged.</summary>
    public string? ApiKey { get; set; }
    /// <summary>Fetch P/E, market cap and dividend yield. Requires a paid EODHD fundamentals plan.</summary>
    public bool FetchFundamentals { get; set; }
    /// <summary>Max provider calls per day (EODHD free plan: 20).</summary>
    public int DailyCallLimit { get; set; } = 20;
    /// <summary>Manually maintained shares, EPS and dividend per ticker. Used when the provider has no fundamentals.</summary>
    public string KeyFiguresFile { get; set; } = "data/key-figures.csv";
    /// <summary>Fixed FX rates to NOK for companies reporting in other currencies.</summary>
    public string FxRatesFile { get; set; } = "data/fx-rates.csv";
    /// <summary>Pause between requests to external providers.</summary>
    public int RequestDelayMs { get; set; } = 500;
    /// <summary>How far back to fetch the first time an instrument is loaded.</summary>
    public int InitialHistoryDays { get; set; } = 800;

    /// <summary>Provider calls one instrument costs per update: 1 for EODHD prices (+10 with fundamentals), 0 for demo/csv.</summary>
    public int CallsPerInstrument =>
        Provider.Trim().Equals("eodhd", StringComparison.OrdinalIgnoreCase)
            ? 1 + (FetchFundamentals ? MarketData.EodhdMarketDataProvider.FundamentalsCost : 0)
            : 0;
}

public sealed class ScreeningOptions
{
    public const string Section = "Screening";
    /// <summary>
    /// Local time (HH:mm), every day: weekdays screen the daily group, Saturday and Sunday their own groups.
    /// Oslo Børs closes 16:20; data is usually settled by 17:30.
    /// </summary>
    public string RunAt { get; set; } = "17:30";
    public string TimeZone { get; set; } = "Europe/Oslo";
    /// <summary>Instruments whose newest bar is older than this are treated as missing data.</summary>
    public int MaxBarAgeDays { get; set; } = 7;

    public TimeOnly ParsedRunAt => TimeOnly.TryParse(RunAt, out var t) ? t : new TimeOnly(17, 30);
    public TimeZoneInfo ParsedTimeZone => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    /// <summary>Today in the screening time zone.</summary>
    public DateOnly LocalToday(TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), ParsedTimeZone).DateTime);
}
