namespace Breakout.Core.Domain;

/// <summary>
/// When an instrument is fetched and screened. Daily runs Monday–Friday; the weekend groups run once a week, so a
/// quota-limited plan (EODHD free: 20 calls/day) can cover more stocks.
/// </summary>
public enum ScreeningGroup
{
    Daily = 0,
    Saturday = 1,
    Sunday = 2,
}

/// <summary>Set of groups, e.g. the groups a strategy has had its first overview for.</summary>
[Flags]
public enum ScreeningGroupSet
{
    None = 0,
    Daily = 1,
    Saturday = 2,
    Sunday = 4,
}

public static class ScreeningGroups
{
    public static readonly IReadOnlyList<ScreeningGroup> All = [ScreeningGroup.Daily, ScreeningGroup.Saturday, ScreeningGroup.Sunday];

    /// <summary>Monday–Friday → Daily, Saturday → Saturday, Sunday → Sunday.</summary>
    public static ScreeningGroup ForDay(DayOfWeek day) => day switch
    {
        DayOfWeek.Saturday => ScreeningGroup.Saturday,
        DayOfWeek.Sunday => ScreeningGroup.Sunday,
        _ => ScreeningGroup.Daily,
    };

    public static ScreeningGroup ForDate(DateOnly date) => ForDay(date.DayOfWeek);

    /// <summary>Most recent weekday on or before <paramref name="day"/>. Holidays are not known, so a holiday costs one extra call.</summary>
    public static DateOnly LastTradingDay(DateOnly day) => day.DayOfWeek switch
    {
        DayOfWeek.Saturday => day.AddDays(-1),
        DayOfWeek.Sunday => day.AddDays(-2),
        _ => day,
    };

    public static ScreeningGroupSet ToSet(this ScreeningGroup group) => group switch
    {
        ScreeningGroup.Saturday => ScreeningGroupSet.Saturday,
        ScreeningGroup.Sunday => ScreeningGroupSet.Sunday,
        _ => ScreeningGroupSet.Daily,
    };

    /// <summary>
    /// True if the strategy has not yet had its first overview for this group. The first run per group only sends
    /// an overview, so stocks in a group seen for the first time never flood the user with "new" matches.
    /// </summary>
    public static bool NeedsInitialRun(this Strategy strategy, ScreeningGroup group) =>
        (strategy.InitializedGroups & group.ToSet()) == 0;

    public static void MarkInitialized(this Strategy strategy, ScreeningGroup group, DateTimeOffset now)
    {
        strategy.InitializedGroups |= group.ToSet();
        strategy.InitialRunCompletedAt ??= now;
    }

    /// <summary>Active instruments in <paramref name="group"/>: the only ones a run of that group fetches or evaluates.</summary>
    public static IEnumerable<Instrument> InGroup(this IEnumerable<Instrument> instruments, ScreeningGroup group) =>
        instruments.Where(i => i.IsActive && i.ScreeningGroup == group);

    /// <summary>
    /// Max age of the newest bar before it counts as missing data. Screening always uses the base value. Views of
    /// weekend stocks on weekdays allow one extra week, because those stocks are only updated once a week.
    /// </summary>
    public static int MaxBarAgeDays(ScreeningGroup group, int baseDays, bool forDisplay) =>
        forDisplay && group != ScreeningGroup.Daily ? baseDays + 7 : baseDays;

    /// <summary>Value in the universe file: daily, saturday, sunday.</summary>
    public static string Code(this ScreeningGroup group) => group switch
    {
        ScreeningGroup.Saturday => "saturday",
        ScreeningGroup.Sunday => "sunday",
        _ => "daily",
    };

    /// <summary>Parses a universe-file value. Empty means daily; anything unknown returns false.</summary>
    public static bool TryParseCode(string? value, out ScreeningGroup group)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "daily": group = ScreeningGroup.Daily; return true;
            case "saturday": group = ScreeningGroup.Saturday; return true;
            case "sunday": group = ScreeningGroup.Sunday; return true;
            default: group = ScreeningGroup.Daily; return false;
        }
    }

    /// <summary>"Hverdag", "Lørdag", "Søndag".</summary>
    public static string Label(this ScreeningGroup group) => group switch
    {
        ScreeningGroup.Saturday => "Lørdag",
        ScreeningGroup.Sunday => "Søndag",
        _ => "Hverdag",
    };

    /// <summary>"hverdagsgruppen", "lørdagsgruppen", "søndagsgruppen".</summary>
    public static string GroupName(this ScreeningGroup group) => group switch
    {
        ScreeningGroup.Saturday => "lørdagsgruppen",
        ScreeningGroup.Sunday => "søndagsgruppen",
        _ => "hverdagsgruppen",
    };
}
