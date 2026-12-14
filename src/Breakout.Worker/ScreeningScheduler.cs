using Breakout.Core.Domain;
using Breakout.Infrastructure;
using Breakout.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Breakout.Worker;

/// <summary>
/// Runs screening on weekdays after the configured time (catching up after a restart if today's run is
/// missing), and picks up manual run requests from the web app or Telegram.
/// </summary>
public sealed class ScreeningScheduler(
    IServiceScopeFactory scopes,
    IOptions<ScreeningOptions> options,
    TimeProvider clock,
    ILogger<ScreeningScheduler> log) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
            await DatabaseInitializer.WaitForMigrationsAsync(db, log, ct);
            await FailInterruptedRuns(db, ct);
        }

        log.LogInformation("Screening scheduled on weekdays at {RunAt} ({TimeZone})", options.Value.RunAt, options.Value.TimeZone);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Tick(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Scheduler tick failed");
            }
            await Task.Delay(PollInterval, clock, ct);
        }
    }

    private async Task Tick(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();

        var run = await db.ScreeningRuns.Where(r => r.Status == ScreeningRunStatus.Pending)
            .OrderBy(r => r.RequestedAt).FirstOrDefaultAsync(ct);

        if (run is null && await ScheduledRunDue(db, ct))
        {
            run = new ScreeningRun { Trigger = ScreeningTrigger.Scheduled, Status = ScreeningRunStatus.Pending, RequestedAt = clock.GetUtcNow() };
            db.ScreeningRuns.Add(run);
        }
        if (run is null) return;

        run.Status = ScreeningRunStatus.Running;
        run.StartedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        log.LogInformation("Screening run {Id} ({Trigger}) started", run.Id, run.Trigger);

        try
        {
            var job = scope.ServiceProvider.GetRequiredService<ScreeningJob>();
            var summary = await job.RunAsync(ct);
            db.ChangeTracker.Clear();
            db.Attach(run);
            run.Status = ScreeningRunStatus.Completed;
            run.Summary = summary.ToString();
            log.LogInformation("Screening run {Id} completed: {Summary}", run.Id, run.Summary);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Screening run {Id} failed", run.Id);
            db.ChangeTracker.Clear();
            db.Attach(run);
            run.Status = ScreeningRunStatus.Failed;
            run.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
        }
        run.CompletedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<bool> ScheduledRunDue(BreakoutDbContext db, CancellationToken ct)
    {
        var tz = options.Value.ParsedTimeZone;
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), tz);
        if (local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        if (TimeOnly.FromDateTime(local.DateTime) < options.Value.ParsedRunAt) return false;

        var startOfDayLocal = new DateTimeOffset(local.Date, local.Offset);
        return !await db.ScreeningRuns.AnyAsync(r =>
            r.Trigger == ScreeningTrigger.Scheduled &&
            r.Status != ScreeningRunStatus.Failed &&
            r.RequestedAt >= startOfDayLocal.ToUniversalTime(), ct);
    }

    /// <summary>Runs left "Running" by a crash or restart are marked failed so they are not stuck forever.</summary>
    private async Task FailInterruptedRuns(BreakoutDbContext db, CancellationToken ct)
    {
        var n = await db.ScreeningRuns.Where(r => r.Status == ScreeningRunStatus.Running)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, ScreeningRunStatus.Failed)
                .SetProperty(r => r.Error, "Avbrutt (worker ble startet på nytt)")
                .SetProperty(r => r.CompletedAt, clock.GetUtcNow()), ct);
        if (n > 0) log.LogWarning("Marked {Count} interrupted screening runs as failed", n);
    }
}
