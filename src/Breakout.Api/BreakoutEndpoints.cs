using Breakout.Core.Domain;
using Breakout.Core.Screening;
using Breakout.Infrastructure.Data;
using Breakout.Infrastructure.Screening;
using Microsoft.EntityFrameworkCore;

namespace Breakout.Api;

public sealed record ConditionDto(ConditionKind Kind, ComparisonOperator Operator, decimal? Threshold, int? Period);

public sealed record StrategyRequest(string? Name, bool IsActive, List<ConditionDto>? Conditions);

public sealed record StrategyDto(
    int Id, string Name, bool IsActive, string Description, int MatchingCount,
    DateTimeOffset UpdatedAt, List<ConditionDto> Conditions);

public sealed record SetActiveRequest(bool IsActive);

public sealed record RunRequest(ScreeningGroup? Group);

public static class BreakoutEndpoints
{
    public static void MapBreakoutEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/conditions/kinds", () => ConditionCatalog.All.Select(k => new
        {
            k.Kind,
            Category = k.Category.ToString(),
            k.Label,
            k.Description,
            k.IsBoolean,
            k.Unit,
            k.DefaultPeriod,
            k.PeriodLabel,
            k.DefaultOperator,
            k.DefaultThreshold,
        }));

        var strategies = api.MapGroup("/strategies");

        strategies.MapGet("/", async (BreakoutDbContext db, CancellationToken ct) =>
        {
            var list = await db.Strategies.Include(s => s.Conditions).OrderBy(s => s.Name).ToListAsync(ct);
            var counts = await MatchingCounts(db, ct);
            return list.Select(s => ToDto(s, counts.GetValueOrDefault(s.Id)));
        });

        strategies.MapGet("/{id:int}", async (int id, BreakoutDbContext db, CancellationToken ct) =>
        {
            var s = await db.Strategies.Include(x => x.Conditions).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s is null) return Results.NotFound();
            var counts = await MatchingCounts(db, ct);
            return Results.Ok(ToDto(s, counts.GetValueOrDefault(s.Id)));
        });

        strategies.MapGet("/{id:int}/matches", async (int id, CurrentMatchService matches, CancellationToken ct) =>
        {
            // Match set from the last screening run; numbers recomputed from stored data (no provider calls).
            var m = await matches.GetAsync(id, ct);
            if (m is null) return Results.NotFound();
            return Results.Ok(new
            {
                StrategyId = m.Strategy.Id,
                m.Strategy.Name,
                m.Strategy.IsActive,
                m.HasRun,
                Matches = m.Matches.OrderBy(x => x.Instrument.Ticker).Select(x => new
                {
                    InstrumentId = x.Instrument.Id,
                    x.Instrument.Ticker,
                    x.Instrument.Name,
                    Details = SignalFormatter.FormatDetails(x.Result),
                    x.Since,
                    Group = x.Instrument.ScreeningGroup,
                    x.PriceDate,
                }),
            });
        });

        strategies.MapPost("/", async (StrategyRequest req, BreakoutDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var (name, conditions, error) = Validate(req);
            if (error is not null) return Results.Problem(error, statusCode: 400);
            if (await db.Strategies.AnyAsync(s => s.Name == name, ct))
                return Results.Problem($"Det finnes allerede en strategi som heter «{name}».", statusCode: 409);

            var now = clock.GetUtcNow();
            var s = new Strategy { Name = name!, IsActive = req.IsActive, CreatedAt = now, UpdatedAt = now, Conditions = conditions! };
            db.Strategies.Add(s);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/strategies/{s.Id}", ToDto(s, 0));
        });

        strategies.MapPut("/{id:int}", async (int id, StrategyRequest req, BreakoutDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var (name, conditions, error) = Validate(req);
            if (error is not null) return Results.Problem(error, statusCode: 400);

            var s = await db.Strategies.Include(x => x.Conditions).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s is null) return Results.NotFound();
            if (await db.Strategies.AnyAsync(x => x.Name == name && x.Id != id, ct))
                return Results.Problem($"Det finnes allerede en strategi som heter «{name}».", statusCode: 409);

            var rulesChanged = !SameRules(s.Conditions, conditions!);
            s.Name = name!;
            s.IsActive = req.IsActive;
            s.UpdatedAt = clock.GetUtcNow();
            if (rulesChanged)
            {
                db.Conditions.RemoveRange(s.Conditions);
                s.Conditions = conditions!;
                await StrategyCommands.ResetMatchStateAsync(db, s, ct);
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(s, rulesChanged ? 0 : (await MatchingCounts(db, ct)).GetValueOrDefault(s.Id)));
        });

        strategies.MapPut("/{id:int}/active", async (int id, SetActiveRequest req, BreakoutDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var s = await db.Strategies.FindAsync([id], ct);
            if (s is null) return Results.NotFound();
            s.IsActive = req.IsActive;
            s.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        strategies.MapDelete("/{id:int}", async (int id, BreakoutDbContext db, CancellationToken ct) =>
        {
            var deleted = await db.Strategies.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        api.MapGet("/signals", async (BreakoutDbContext db, int? take, CancellationToken ct) =>
            await db.Signals
                .OrderByDescending(s => s.TriggeredAt).ThenByDescending(s => s.Id)
                .Take(Math.Clamp(take ?? 50, 1, 500))
                .Select(s => new
                {
                    s.Id, s.StrategyId, StrategyName = s.Strategy!.Name,
                    s.Instrument!.Ticker, InstrumentName = s.Instrument.Name,
                    s.TriggeredAt, s.TradingDate, s.Message, s.NotifiedAt, s.IsInitial,
                })
                .ToListAsync(ct));

        api.MapGet("/instruments", async (BreakoutDbContext db, CancellationToken ct) =>
        {
            var lastBars = await db.PriceBars.GroupBy(b => b.InstrumentId)
                .Select(g => new { g.Key, Last = g.Max(b => b.Date), Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, ct);
            var instruments = await db.Instruments.OrderBy(i => i.Ticker).ToListAsync(ct);
            return instruments.Select(i => new
            {
                i.Id, i.Ticker, i.Name, i.Exchange, i.IsActive, Group = i.ScreeningGroup,
                LastBarDate = lastBars.TryGetValue(i.Id, out var lb) ? lb.Last : (DateOnly?)null,
                BarCount = lastBars.TryGetValue(i.Id, out var lb2) ? lb2.Count : 0,
            });
        });

        // What running a group would cost in provider calls, and today's default group.
        api.MapGet("/screening/estimate", async (ScreeningGroup? group, CallEstimator estimator, CancellationToken ct) =>
        {
            var today = estimator.TodayGroup();
            var e = await estimator.EstimateAsync(group ?? today, ct);
            return new
            {
                e.Group, TodayGroup = today, e.Instruments, e.ToFetch, e.Needed, e.Used, e.Limit, e.Remaining, e.Shortfall,
                Text = e.Describe(),
            };
        });

        api.MapPost("/screening/run", async (RunRequest? req, BreakoutDbContext db, CallEstimator estimator, TimeProvider clock, CancellationToken ct) =>
        {
            if (await db.ScreeningRuns.AnyAsync(r => r.Status == ScreeningRunStatus.Pending || r.Status == ScreeningRunStatus.Running, ct))
                return Results.Problem("En screening står allerede i kø eller kjører.", statusCode: 409);
            // Default: today's group (weekdays daily, Saturday/Sunday the weekend groups).
            var run = StrategyCommands.RequestManualRun(db, clock, req?.Group ?? estimator.TodayGroup());
            await db.SaveChangesAsync(ct);
            return Results.Accepted($"/api/screening/runs", new { run.Id });
        });

        api.MapGet("/screening/runs", async (BreakoutDbContext db, CancellationToken ct) =>
            await db.ScreeningRuns.OrderByDescending(r => r.RequestedAt).Take(10)
                .Select(r => new
                {
                    r.Id, Trigger = r.Trigger.ToString(), Status = r.Status.ToString(), r.Group,
                    r.RequestedAt, r.StartedAt, r.CompletedAt, r.Summary, r.Error,
                })
                .ToListAsync(ct));
    }

    private static Task<Dictionary<int, int>> MatchingCounts(BreakoutDbContext db, CancellationToken ct) =>
        db.StrategyMatchStates.Where(m => m.IsMatching)
            .GroupBy(m => m.StrategyId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    private static StrategyDto ToDto(Strategy s, int matching) => new(
        s.Id, s.Name, s.IsActive, SignalFormatter.DescribeStrategy(s), matching, s.UpdatedAt,
        s.Conditions.OrderBy(c => c.Position).Select(c => new ConditionDto(c.Kind, c.Operator, c.Threshold, c.Period)).ToList());

    private static (string? Name, List<Condition>? Conditions, string? Error) Validate(StrategyRequest req)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return (null, null, "Strategien må ha et navn.");
        if (name.Length > 100) return (null, null, "Navnet kan være maks 100 tegn.");
        if (req.Conditions is not { Count: > 0 }) return (null, null, "Strategien må ha minst én betingelse.");
        if (req.Conditions.Count > 20) return (null, null, "Maks 20 betingelser per strategi.");

        var conditions = new List<Condition>();
        for (var i = 0; i < req.Conditions.Count; i++)
        {
            var d = req.Conditions[i];
            var c = new Condition { Position = i, Kind = d.Kind, Operator = d.Operator, Threshold = d.Threshold, Period = d.Period };
            if (ConditionCatalog.Validate(c) is { } err) return (null, null, err);
            ConditionCatalog.Normalize(c);
            conditions.Add(c);
        }
        return (name, conditions, null);
    }

    private static bool SameRules(List<Condition> a, List<Condition> b) =>
        a.Count == b.Count &&
        a.OrderBy(c => c.Position).Zip(b.OrderBy(c => c.Position))
            .All(p => p.First.Kind == p.Second.Kind && p.First.Operator == p.Second.Operator &&
                      p.First.Threshold == p.Second.Threshold && p.First.Period == p.Second.Period);
}
