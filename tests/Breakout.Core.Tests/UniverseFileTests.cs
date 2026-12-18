using Breakout.Core.Domain;

namespace Breakout.Core.Tests;

public class UniverseFileTests
{
    [Fact]
    public void Old_file_without_group_column_is_all_daily()
    {
        var r = UniverseFile.Parse(["ticker,name", "# comment", "EQNR,Equinor", "", "nhy,Norsk Hydro"]);
        Assert.Equal(
            [new UniverseRow("EQNR", "Equinor", ScreeningGroup.Daily), new UniverseRow("NHY", "Norsk Hydro", ScreeningGroup.Daily)],
            r.Rows);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void Reads_group_column_with_empty_meaning_daily()
    {
        var r = UniverseFile.Parse(["ticker,name,group", "EQNR,Equinor,daily", "AKSO,Aker Solutions,saturday", "NEL,Nel,sunday", "DNB,DNB Bank,", "TEL,Telenor"]);
        Assert.Equal(
        [
            new UniverseRow("EQNR", "Equinor", ScreeningGroup.Daily),
            new UniverseRow("AKSO", "Aker Solutions", ScreeningGroup.Saturday),
            new UniverseRow("NEL", "Nel", ScreeningGroup.Sunday),
            new UniverseRow("DNB", "DNB Bank", ScreeningGroup.Daily),
            new UniverseRow("TEL", "Telenor", ScreeningGroup.Daily),
        ], r.Rows);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void Commented_lines_are_ignored_also_with_group() =>
        Assert.Empty(UniverseFile.Parse(["ticker,name,group", "# AKSO,Aker Solutions,saturday"]).Rows);

    [Fact]
    public void Unknown_group_falls_back_to_daily_with_warning()
    {
        var r = UniverseFile.Parse(["ticker,name,group", "EQNR,Equinor,friday"]);
        Assert.Equal(ScreeningGroup.Daily, r.Rows.Single().Group);
        Assert.Contains("friday", r.Warnings.Single());
    }

    [Fact]
    public void Name_may_contain_commas_when_group_is_last()
    {
        var r = UniverseFile.Parse(["ticker,name,group", "X,Foo, Bar ASA,sunday"]);
        Assert.Equal(new UniverseRow("X", "Foo, Bar ASA", ScreeningGroup.Sunday), r.Rows.Single());
    }

    [Fact]
    public void Duplicates_keep_the_first()
    {
        var r = UniverseFile.Parse(["ticker,name,group", "EQNR,Equinor,daily", "eqnr,Equinor,saturday"]);
        Assert.Equal(ScreeningGroup.Daily, r.Rows.Single().Group);
        Assert.Single(r.Warnings);
    }

    [Fact]
    public void Quota_check_flags_only_groups_over_the_limit()
    {
        var rows = Enumerable.Range(0, 21).Select(i => new UniverseRow($"D{i}", "x", ScreeningGroup.Daily))
            .Concat(Enumerable.Range(0, 18).Select(i => new UniverseRow($"S{i}", "x", ScreeningGroup.Saturday)))
            .ToList();

        var warnings = UniverseFile.CheckQuota(rows, dailyCallLimit: 20, callsPerInstrument: 1);
        Assert.Contains("daily", Assert.Single(warnings));
        Assert.Empty(UniverseFile.CheckQuota(rows, 20, callsPerInstrument: 0)); // demo/csv: no calls
        Assert.Equal(2, UniverseFile.CheckQuota(rows, 20, callsPerInstrument: 11).Count); // with fundamentals
    }
}
