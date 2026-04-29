/*
 * <summary>HttpClient wrapper for the Apify REST API.
 * Synchronous "run-and-wait" pattern via /v2/acts/{id}/run-sync-get-dataset-items.</summary>
 */

using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Asra.Workers.Services;

public class ApifyService
{
    private readonly IHttpClientFactory _factory;
    private readonly string _token;

    public ApifyService(IHttpClientFactory factory)
    {
        _factory = factory;
        _token = Environment.GetEnvironmentVariable("APIFY_TOKEN")
            ?? throw new InvalidOperationException("APIFY_TOKEN is required");
    }

    /// <summary>Runs an actor synchronously and returns the dataset items.</summary>
    public async Task<JsonArray> RunActorAsync(string actorId, JsonObject input, int timeoutSecs = 90)
    {
        using var http = _factory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(timeoutSecs + 30);
        var safeId = actorId.Replace("/", "~");
        var url = $"https://api.apify.com/v2/acts/{safeId}/run-sync-get-dataset-items?token={_token}&timeout={timeoutSecs}";
        var res = await http.PostAsJsonAsync(url, input);
        res.EnsureSuccessStatusCode();
        var json = await res.Content.ReadAsStringAsync();
        return JsonNode.Parse(json) as JsonArray ?? new JsonArray();
    }
}
