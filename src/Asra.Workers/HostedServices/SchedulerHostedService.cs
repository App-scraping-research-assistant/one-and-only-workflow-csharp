/*
 * <summary>
 * BackgroundService that schedules all 5 workflows using Cronos cron parsing.
 * Mirrors the n8n cadence:
 *   A — every 30 min, 8:00–23:30 America/New_York
 *   B — every 30 min, 8:15–23:45 America/New_York
 *   C — daily 00:00 America/New_York
 *   D — every 3 days, 06:00 (anchor-checked)
 *   E — every 3 days, 06:30 (anchor-checked)
 * </summary>
 */

using Cronos;
using Asra.Workers.Workflows;

namespace Asra.Workers.HostedServices;

public class SchedulerHostedService : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<SchedulerHostedService> _log;
    private readonly TimeZoneInfo _tz;
    private readonly DateOnly _anchor;
    private readonly int _interval;

    public SchedulerHostedService(IServiceProvider sp, ILogger<SchedulerHostedService> log)
    {
        _sp = sp;
        _log = log;
        var tzName = Environment.GetEnvironmentVariable("SCHEDULE_TZ") ?? "America/New_York";
        _tz = TimeZoneInfo.FindSystemTimeZoneById(tzName);
        var anchor = Environment.GetEnvironmentVariable("SCHEDULE_ANCHOR");
        _anchor = string.IsNullOrEmpty(anchor) ? DateOnly.FromDateTime(DateTime.UtcNow) : DateOnly.Parse(anchor);
        _interval = int.Parse(Environment.GetEnvironmentVariable("SCHEDULE_DAYS_INTERVAL") ?? "3");
    }

    /// <summary>Returns true iff today (in tz) is on the N-day cadence relative to anchor.</summary>
    private bool IsCadenceDay(DateTime nowLocal)
    {
        var today = DateOnly.FromDateTime(nowLocal);
        var diff = today.DayNumber - _anchor.DayNumber;
        return diff >= 0 && diff % _interval == 0;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        // For each workflow, fork a long-running loop that waits until the next
        // scheduled occurrence and invokes the runner. Failures are logged but
        // do not kill the loop.
        var tasks = new[]
        {
            Loop("A", "0,30 8-23 * * *", () => _sp.GetRequiredService<AWorkflow>().RunOneCycleAsync(), gate: null, ct),
            Loop("B", "15,45 8-23 * * *", () => _sp.GetRequiredService<BWorkflow>().RunOneCycleAsync(), gate: null, ct),
            Loop("C", "0 0 * * *",        () => _sp.GetRequiredService<CWorkflow>().RunOneCycleAsync(), gate: null, ct),
            Loop("D", "0 6 * * *",        () => _sp.GetRequiredService<DWorkflow>().RunOneCycleAsync(), gate: IsCadenceDay, ct),
            Loop("E", "30 6 * * *",       () => _sp.GetRequiredService<EWorkflow>().RunOneCycleAsync(), gate: IsCadenceDay, ct),
        };
        await Task.WhenAll(tasks);
    }

    private async Task Loop(string label, string cron, Func<Task> run, Func<DateTime, bool>? gate, CancellationToken ct)
    {
        var expr = CronExpression.Parse(cron);
        _log.LogInformation("[{Label}] cron loop started cron=\"{Cron}\" tz={Tz}", label, cron, _tz.Id);
        while (!ct.IsCancellationRequested)
        {
            var nowUtc = DateTime.UtcNow;
            var nextUtc = expr.GetNextOccurrence(nowUtc, _tz);
            if (nextUtc == null) break;
            var delay = nextUtc.Value - DateTime.UtcNow;
            if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
            try
            {
                var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _tz);
                if (gate != null && !gate(nowLocal))
                {
                    _log.LogInformation("[{Label}] not a cadence day; skipping", label);
                    continue;
                }
                _log.LogInformation("[{Label}] starting", label);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                await run();
                _log.LogInformation("[{Label}] done in {Sec}s", label, sw.Elapsed.TotalSeconds);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "[{Label}] failed", label);
            }
        }
    }
}
