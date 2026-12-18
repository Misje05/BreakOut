using System.Globalization;

namespace Breakout.Core.Domain;

/// <summary>Provider calls used on one (UTC) day. Stored as "yyyy-MM-dd:N" so a worker restart keeps the count.</summary>
public sealed record CallUsage(DateOnly Day, int Used)
{
    public override string ToString() => $"{Day:yyyy-MM-dd}:{Used.ToString(CultureInfo.InvariantCulture)}";

    public static CallUsage? TryParse(string? value)
    {
        var parts = value?.Split(':');
        if (parts is not [var d, var n]) return null;
        if (!DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
        if (!int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var used)) return null;
        return new CallUsage(day, used);
    }

    /// <summary>Calls used on <paramref name="today"/>; a value from another day counts as zero.</summary>
    public static int UsedOn(string? stored, DateOnly today) => TryParse(stored) is { } u && u.Day == today ? u.Used : 0;
}

/// <summary>What a run of one group will cost before it starts.</summary>
/// <param name="Instruments">Active instruments in the group.</param>
/// <param name="ToFetch">Instruments that do not yet have the latest trading day.</param>
public sealed record CallEstimate(ScreeningGroup Group, int Instruments, int ToFetch, int CallsPerInstrument, int Used, int Limit)
{
    public int Needed => ToFetch * CallsPerInstrument;
    public int Remaining => Math.Max(0, Limit - Used);
    /// <summary>Instruments that will not get fresh prices because the quota runs out (they are then not evaluated).</summary>
    public int Shortfall => CallsPerInstrument == 0 ? 0 : Math.Max(0, ToFetch - Remaining / CallsPerInstrument);

    /// <summary>"Lørdag: 18 aksjer. Bruker ca. 18 kall, 20 av 20 igjen i dag."</summary>
    public string Describe()
    {
        var head = $"{Group.Label()}: {Instruments} aksjer.";
        if (CallsPerInstrument == 0) return $"{head} Datakilden bruker ingen API-kall.";
        var text = $"{head} Bruker ca. {Needed} kall, {Remaining} av {Limit} igjen i dag.";
        if (ToFetch < Instruments) text += $" {Instruments - ToFetch} er allerede oppdatert.";
        if (Shortfall > 0) text += $"\n⚠️ Kvoten holder ikke: {Shortfall} aksjer får ikke ny kurs og blir ikke vurdert.";
        return text;
    }
}
