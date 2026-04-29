/*
 * <summary>Workflow A — Apify scrapers → Staging tab.
 *
 * Calls four Apify actors in parallel (Reddit, HackerNews, IndieHackers,
 * Twitter), normalises items, dedupes by URL, and appends to the Staging
 * tab with `processed = FALSE`.</summary>
 */

using System.Text.Json.Nodes;
using Asra.Workers.Services;

namespace Asra.Workers.Workflows;

public class AWorkflow
{
    private readonly SheetsService _sheets;
    private readonly ApifyService _apify;
    private readonly ILogger<AWorkflow> _log;

    public AWorkflow(SheetsService sheets, ApifyService apify, ILogger<AWorkflow> log)
    {
        _sheets = sheets;
        _apify = apify;
        _log = log;
    }

    public async Task RunOneCycleAsync()
    {
        var sheetId = Environment.GetEnvironmentVariable("GOOGLE_SHEET_ID")!;
        var subs = (Environment.GetEnvironmentVariable("REDDIT_SUBREDDITS")
            ?? "startups,smallbusiness,Entrepreneur,SaaS,sysadmin,nutrition,fitness,parenting").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

        var tasks = new[]
        {
            ScrapeRedditAsync(subs, 8, today),
            ScrapeHnAsync(8, today),
            ScrapeIndieHackersAsync(8, today),
            ScrapeTwitterAsync(8, today),
        };
        var results = await Task.WhenAll(tasks.Select(WrapAsync));
        var rows = results.SelectMany(x => x).ToList();
        var seen = new HashSet<string>();
        var unique = rows.Where(r => !string.IsNullOrEmpty((string?)r["URL"]) && seen.Add((string)r["URL"]!)).ToList();
        if (unique.Count == 0) { _log.LogInformation("[A] no rows"); return; }
        await _sheets.AppendRowsAsync(sheetId, "Staging", unique.Select(d => (IDictionary<string, object?>)d).ToList());
        _log.LogInformation("[A] appended {Count} staging rows", unique.Count);
    }

    private async Task<List<Dictionary<string, object?>>> WrapAsync(Task<List<Dictionary<string, object?>>> t)
    {
        try { return await t; }
        catch (Exception e) { _log.LogError(e, "[A] source failed"); return new(); }
    }

    private async Task<List<Dictionary<string, object?>>> ScrapeRedditAsync(List<string> subs, int n, string today)
    {
        var input = new JsonObject
        {
            ["startUrls"] = new JsonArray(subs.Select(s => (JsonNode?)new JsonObject { ["url"] = $"https://www.reddit.com/r/{s}/new/" }).ToArray()),
            ["maxItems"] = n,
            ["skipComments"] = true,
        };
        var items = await _apify.RunActorAsync("trudax/reddit-scraper-lite", input);
        return Normalise(items, "reddit", today);
    }

    private async Task<List<Dictionary<string, object?>>> ScrapeHnAsync(int n, string today)
    {
        var input = new JsonObject
        {
            ["queries"] = new JsonArray("frustrating", "pain point", "I hate", "wish there was"),
            ["maxItems"] = n,
        };
        var items = await _apify.RunActorAsync("epctex/hackernews-scraper", input);
        return Normalise(items, "hackernews", today);
    }

    private async Task<List<Dictionary<string, object?>>> ScrapeIndieHackersAsync(int n, string today)
    {
        var input = new JsonObject
        {
            ["startUrls"] = new JsonArray(new JsonObject { ["url"] = "https://www.indiehackers.com/posts" }),
            ["maxRequestsPerCrawl"] = n,
            ["pageFunction"] = "async function pageFunction(c) { return { url: c.request.url, title: document.title, text: document.body.innerText.slice(0, 4000) }; }",
        };
        var items = await _apify.RunActorAsync("apify/web-scraper", input, 120);
        return Normalise(items, "indiehackers", today);
    }

    private async Task<List<Dictionary<string, object?>>> ScrapeTwitterAsync(int n, string today)
    {
        var input = new JsonObject
        {
            ["searchTerms"] = new JsonArray("I wish there was an app for", "frustrated with", "why is there no app"),
            ["maxItems"] = n,
        };
        var items = await _apify.RunActorAsync("apidojo/twitter-scraper-lite", input);
        return Normalise(items, "twitter", today);
    }

    private static List<Dictionary<string, object?>> Normalise(JsonArray items, string source, string today)
    {
        var result = new List<Dictionary<string, object?>>();
        foreach (var it in items.OfType<JsonObject>())
        {
            string Get(params string[] keys)
            {
                foreach (var k in keys) if (it[k]?.ToString() is { Length: > 0 } v) return v;
                return "";
            }
            result.Add(new()
            {
                ["Date"] = today,
                ["Source"] = source,
                ["URL"] = Get("url"),
                ["Title"] = Get("title", "fullText"),
                ["Text"] = Get("body", "selftext", "text", "fullText"),
                ["Metadata"] = "{}",
                ["processed"] = "FALSE",
            });
        }
        return result;
    }
}
