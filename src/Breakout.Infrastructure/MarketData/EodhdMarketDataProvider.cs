using System.Net;
using System.Text.Json;
using Breakout.Core;
using Breakout.Core.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Breakout.Infrastructure.MarketData;

/// <summary>
/// EODHD (eodhd.com), a licensed data vendor. Each user brings their own personal API key.
/// The free plan gives 20 calls/day and about one year of end-of-day history, without fundamentals.
/// The API key is sent as a query parameter, so request URLs must never be logged.
/// </summary>
public sealed class EodhdMarketDataProvider(
    HttpClient http,
    ApiCallBudget budget,
    IOptions<MarketDataOptions> options,
    ILogger<EodhdMarketDataProvider> log) : IMarketDataProvider
{
    private const string BaseUrl = "https://eodhd.com/api";
    // EODHD charges 10 API calls per fundamentals request.
    private const int FundamentalsCost = 10;
    private static readonly Dictionary<string, string> ExchangeCode = new() { ["OSL"] = "OL" };

    private bool _fundamentalsUnavailableLogged;

    public string Name => "eodhd";

    private static string Symbol(Instrument i) =>
        $"{i.Ticker}.{(ExchangeCode.TryGetValue(i.Exchange, out var c) ? c : i.Exchange)}";

    private string Key => Uri.EscapeDataString(options.Value.ApiKey ?? "");

    public async Task<IReadOnlyList<DailyBar>> GetDailyBarsAsync(Instrument instrument, DateOnly from, CancellationToken ct)
    {
        if (!budget.TryConsume())
        {
            log.LogWarning("EODHD daily call limit ({Limit}) reached; {Ticker} not updated", budget.DailyLimit, instrument.Ticker);
            return [];
        }

        await Throttle(ct);
        var url = $"{BaseUrl}/eod/{Uri.EscapeDataString(Symbol(instrument))}?api_token={Key}&fmt=json&from={from:yyyy-MM-dd}";
        using var resp = await Send(url, ct);
        if (resp is null || !Ok(resp, instrument, "eod")) return [];

        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return ParseEod(doc.RootElement);
    }

    public async Task<FundamentalData?> GetFundamentalsAsync(Instrument instrument, CancellationToken ct)
    {
        // Off by default: the free plan has no fundamentals, and each request costs 10 calls.
        if (!options.Value.FetchFundamentals) return null;
        if (!budget.TryConsume(FundamentalsCost)) return null;

        await Throttle(ct);
        var url = $"{BaseUrl}/fundamentals/{Uri.EscapeDataString(Symbol(instrument))}?api_token={Key}&filter=Highlights";
        using var resp = await Send(url, ct);
        if (resp is null) return null;
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            if (!_fundamentalsUnavailableLogged)
                log.LogWarning("EODHD fundamentals not available on this plan ({Status}). " +
                               "Set EODHD_FETCH_FUNDAMENTALS=false or upgrade the plan.", (int)resp.StatusCode);
            _fundamentalsUnavailableLogged = true;
            return null;
        }
        if (!Ok(resp, instrument, "fundamentals")) return null;

        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return ParseHighlights(doc.RootElement);
    }

    internal static IReadOnlyList<DailyBar> ParseEod(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array) return [];
        var bars = new List<DailyBar>(root.GetArrayLength());
        foreach (var e in root.EnumerateArray())
        {
            if (!e.TryGetProperty("date", out var d) || !DateOnly.TryParseExact(d.GetString(), "yyyy-MM-dd", out var date)) continue;
            if (Num(e, "open") is not { } o || Num(e, "high") is not { } h || Num(e, "low") is not { } l || Num(e, "close") is not { } c) continue;
            var volume = e.TryGetProperty("volume", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var vol) ? vol : 0;
            bars.Add(new DailyBar(date, o, h, l, c, volume));
        }
        return bars.GroupBy(b => b.Date).Select(g => g.Last()).OrderBy(b => b.Date).ToList();
    }

    internal static FundamentalData? ParseHighlights(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        var dy = Num(root, "DividendYield");
        var pe = Num(root, "PERatio");
        return new FundamentalData(
            // EODHD reports 0 when P/E is not meaningful (losses); treat that as missing.
            PeRatio: pe is > 0 ? Math.Round(pe.Value, 4) : null,
            MarketCap: Num(root, "MarketCapitalization"),
            DividendYieldPct: dy is null ? null : Math.Round(dy.Value * 100m, 4),
            Currency: null);
    }

    private static decimal? Num(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetDecimal(out var d) ? d : null;

    private bool Ok(HttpResponseMessage resp, Instrument instrument, string what)
    {
        if (resp.IsSuccessStatusCode) return true;
        if (resp.StatusCode is HttpStatusCode.PaymentRequired or HttpStatusCode.TooManyRequests)
        {
            budget.MarkExhausted();
            log.LogWarning("EODHD quota used up ({Status}); no more calls today", (int)resp.StatusCode);
        }
        else if (resp.StatusCode is HttpStatusCode.Unauthorized)
        {
            log.LogError("EODHD rejected the API key (401). Check EODHD_API_KEY in .env");
        }
        else
        {
            // Status only. The URL contains the API key and is never logged.
            log.LogWarning("EODHD {What} for {Ticker} failed: {Status}", what, instrument.Ticker, (int)resp.StatusCode);
        }
        return false;
    }

    private async Task<HttpResponseMessage?> Send(string url, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var resp = await http.GetAsync(url, ct);
                if ((int)resp.StatusCode < 500 || attempt >= 3) return resp;
                resp.Dispose();
            }
            catch (HttpRequestException ex) when (attempt < 3)
            {
                log.LogDebug("EODHD request failed ({Error}), retrying", ex.HttpRequestError);
            }
            catch (HttpRequestException ex)
            {
                // Only the error category: HttpRequestException messages can include the URL.
                log.LogWarning("EODHD request failed: {Error}", ex.HttpRequestError);
                return null;
            }
            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), ct);
        }
    }

    private Task Throttle(CancellationToken ct) => Task.Delay(Math.Max(0, options.Value.RequestDelayMs), ct);
}
