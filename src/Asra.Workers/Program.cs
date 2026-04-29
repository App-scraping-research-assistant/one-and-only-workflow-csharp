/*
 * <summary>
 * ASP.NET Core entrypoint for the unified C# port of the App Scraping
 * Research Assistant pipeline. Hosts five `BackgroundService`-based hosted
 * services (one per workflow) plus a `/health` HTTP endpoint, plus a CLI
 * runner that allows `dotnet run -- a` style invocation for one-off runs.
 * </summary>
 */

using DotNetEnv;
using Asra.Workers.HostedServices;
using Asra.Workers.Services;
using Asra.Workers.Workflows;

// Load .env if present (no-op in production environments where env vars are
// injected directly).
Env.TraversePath().Load();

// CLI mode: `dotnet run -- a` / `b` / `c` / `d` / `e` / `all` — runs once and exits.
// Useful for local debugging and for cron-based deployments (k8s CronJob, etc.).
if (args.Length > 0 && new[] { "a", "b", "c", "d", "e", "all" }.Contains(args[0].ToLowerInvariant()))
{
    var hb = Host.CreateApplicationBuilder(args);
    RegisterServices(hb.Services);
    using var host = hb.Build();
    await CliRunner.RunAsync(host.Services, args[0].ToLowerInvariant());
    return;
}

// Normal mode: web host with five hosted services for scheduling.
var builder = WebApplication.CreateBuilder(args);
RegisterServices(builder.Services);
builder.Services.AddHostedService<SchedulerHostedService>();

var app = builder.Build();

// Tiny health endpoint — useful for k8s liveness/readiness probes and uptime checks.
app.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));

app.Run();

/// <summary>
/// Registers every singleton service, HttpClient, and workflow. Same shape
/// across Web mode and CLI mode so the dependency graph is identical.
/// </summary>
static void RegisterServices(IServiceCollection services)
{
    services.AddHttpClient();
    services.AddSingleton<SheetsService>();
    services.AddSingleton<GeminiService>();
    services.AddSingleton<NotionService>();
    services.AddSingleton<TelegramService>();
    services.AddSingleton<ApifyService>();
    services.AddSingleton<AWorkflow>();
    services.AddSingleton<BWorkflow>();
    services.AddSingleton<CWorkflow>();
    services.AddSingleton<DWorkflow>();
    services.AddSingleton<EWorkflow>();
}

/// <summary>
/// Console runner for one-off workflow execution.
/// </summary>
public static class CliRunner
{
    public static async Task RunAsync(IServiceProvider sp, string target)
    {
        var a = sp.GetRequiredService<AWorkflow>();
        var b = sp.GetRequiredService<BWorkflow>();
        var c = sp.GetRequiredService<CWorkflow>();
        var d = sp.GetRequiredService<DWorkflow>();
        var e = sp.GetRequiredService<EWorkflow>();
        if (target == "all")
        {
            foreach (var (name, fn) in new (string, Func<Task>)[]
            {
                ("A", a.RunOneCycleAsync),
                ("B", b.RunOneCycleAsync),
                ("C", c.RunOneCycleAsync),
                ("D", d.RunOneCycleAsync),
                ("E", e.RunOneCycleAsync),
            })
            {
                Console.WriteLine($"\n>>> Workflow {name}\n");
                await fn();
            }
            return;
        }
        Func<Task> run = target switch
        {
            "a" => a.RunOneCycleAsync,
            "b" => b.RunOneCycleAsync,
            "c" => c.RunOneCycleAsync,
            "d" => d.RunOneCycleAsync,
            "e" => e.RunOneCycleAsync,
            _   => throw new ArgumentException($"unknown target {target}"),
        };
        await run();
    }
}
