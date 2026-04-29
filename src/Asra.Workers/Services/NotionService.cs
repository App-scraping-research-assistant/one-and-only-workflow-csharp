/*
 * <summary>
 * Notion REST client (HttpClient-based, no SDK dependency). Wraps page
 * creation and the dynamic title-property lookup, plus a small block builder
 * helper class used by every workflow.
 * </summary>
 */

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Asra.Workers.Services;

public class NotionService
{
    private readonly IHttpClientFactory _factory;
    private readonly string _key;

    public NotionService(IHttpClientFactory factory)
    {
        _factory = factory;
        _key = Environment.GetEnvironmentVariable("NOTION_API_KEY")
            ?? throw new InvalidOperationException("NOTION_API_KEY is required");
    }

    private HttpClient Client()
    {
        var c = _factory.CreateClient("notion");
        c.BaseAddress = new Uri("https://api.notion.com/v1/");
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _key);
        c.DefaultRequestHeaders.Add("Notion-Version", "2022-06-28");
        return c;
    }

    /// <summary>Looks up the title-property name dynamically.</summary>
    public async Task<string> GetTitlePropAsync(string databaseId)
    {
        using var http = Client();
        var res = await http.GetAsync($"databases/{databaseId}");
        res.EnsureSuccessStatusCode();
        var node = JsonNode.Parse(await res.Content.ReadAsStringAsync());
        var props = node?["properties"]?.AsObject();
        if (props == null) return "Name";
        foreach (var (k, v) in props)
            if (v?["type"]?.ToString() == "title") return k;
        return "Name";
    }

    /// <summary>Creates a Notion page in the DB. Returns the new page URL.</summary>
    public async Task<string> CreatePageAsync(string databaseId, string titleText, IList<JsonNode> children, string icon = "📄", string? coverUrl = null)
    {
        var titleKey = await GetTitlePropAsync(databaseId);
        var properties = new JsonObject
        {
            [titleKey] = new JsonObject
            {
                ["title"] = NotionBlocks.RichText(titleText),
            },
        };
        var body = new JsonObject
        {
            ["parent"] = new JsonObject { ["database_id"] = databaseId },
            ["icon"] = new JsonObject { ["type"] = "emoji", ["emoji"] = icon },
            ["properties"] = properties,
            ["children"] = new JsonArray(children.Take(99).Select(c => (JsonNode?)c.DeepClone()).ToArray()),
        };
        if (!string.IsNullOrEmpty(coverUrl))
        {
            body["cover"] = new JsonObject
            {
                ["type"] = "external",
                ["external"] = new JsonObject { ["url"] = coverUrl },
            };
        }
        using var http = Client();
        var res = await http.PostAsJsonAsync("pages", body);
        res.EnsureSuccessStatusCode();
        var node = JsonNode.Parse(await res.Content.ReadAsStringAsync());
        return node?["url"]?.ToString() ?? "";
    }
}

/// <summary>Static helpers to build Notion blocks.</summary>
public static class NotionBlocks
{
    public static JsonArray RichText(string s)
    {
        s ??= "";
        var arr = new JsonArray();
        const int max = 1900;
        for (int i = 0; i < Math.Max(s.Length, 1); i += max)
        {
            arr.Add(new JsonObject { ["type"] = "text", ["text"] = new JsonObject { ["content"] = s.Substring(i, Math.Min(max, Math.Max(0, s.Length - i))) } });
        }
        return arr;
    }

    private static JsonObject Block(string type, string contentKey, string text)
        => new() { ["object"] = "block", ["type"] = type, [type] = new JsonObject { [contentKey] = RichText(text) } };

    public static JsonObject H1(string s) => Block("heading_1", "rich_text", s);
    public static JsonObject H2(string s) => Block("heading_2", "rich_text", s);
    public static JsonObject H3(string s) => Block("heading_3", "rich_text", s);
    public static JsonObject Para(string s) => Block("paragraph", "rich_text", s);
    public static JsonObject Bullet(string s) => Block("bulleted_list_item", "rich_text", s);
    public static JsonObject Quote(string s) => Block("quote", "rich_text", s);
    public static JsonObject Divider() => new() { ["object"] = "block", ["type"] = "divider", ["divider"] = new JsonObject() };
    public static JsonObject Callout(string emoji, string s) => new()
    {
        ["object"] = "block",
        ["type"] = "callout",
        ["callout"] = new JsonObject
        {
            ["rich_text"] = RichText(s),
            ["icon"] = new JsonObject { ["type"] = "emoji", ["emoji"] = emoji },
        },
    };
}
