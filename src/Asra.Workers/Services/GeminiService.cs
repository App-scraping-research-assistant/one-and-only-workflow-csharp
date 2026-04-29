/*
 * <summary>
 * Vertex AI Gemini client. Exposes RunAsync(prompt) and a static resilient
 * JSON parser (ParseJson) that handles common malformed Gemini outputs.
 * </summary>
 */

using System.Text.Json;
using System.Text.RegularExpressions;
using Google.Cloud.AIPlatform.V1;

namespace Asra.Workers.Services;

public class GeminiService
{
    private readonly Lazy<PredictionServiceClient> _client;
    private readonly string _project;
    private readonly string _location;
    private readonly string _model;

    public GeminiService()
    {
        _project = Environment.GetEnvironmentVariable("GCP_PROJECT_ID")
            ?? throw new InvalidOperationException("GCP_PROJECT_ID is required");
        _location = Environment.GetEnvironmentVariable("GCP_REGION") ?? "us-central1";
        _model = Environment.GetEnvironmentVariable("GEMINI_MODEL") ?? "gemini-2.5-pro";
        _client = new Lazy<PredictionServiceClient>(BuildClient);
    }

    private PredictionServiceClient BuildClient()
    {
        return new PredictionServiceClientBuilder
        {
            Endpoint = $"{_location}-aiplatform.googleapis.com"
        }.Build();
    }

    /// <summary>Sends a prompt and returns the concatenated text from the first candidate.</summary>
    public async Task<string> RunAsync(string prompt)
    {
        var publisherModel = $"projects/{_project}/locations/{_location}/publishers/google/models/{_model}";
        var content = new Content();
        content.Parts.Add(new Part { Text = prompt });
        var req = new GenerateContentRequest
        {
            Model = publisherModel,
            GenerationConfig = new GenerationConfig
            {
                Temperature = 0.4f,
                MaxOutputTokens = 32768,
            },
        };
        req.Contents.Add(content);
        var res = await _client.Value.GenerateContentAsync(req);
        var text = string.Join("", res.Candidates.SelectMany(c => c.Content.Parts.Select(p => p.Text ?? "")));
        return text;
    }

    /// <summary>Resilient JSON parse with fallback. Returns default(T) if all attempts fail.</summary>
    public static T? ParseJson<T>(string raw)
    {
        try { return JsonSerializer.Deserialize<T>(raw); } catch { /* try extraction */ }
        var extracted = ExtractJson(raw);
        if (extracted != null)
        {
            try { return JsonSerializer.Deserialize<T>(extracted); } catch { /* try repair */ }
            try { return JsonSerializer.Deserialize<T>(RepairJson(extracted)); } catch { /* fall through */ }
        }
        return default;
    }

    /// <summary>Strips fences only at start/end and returns the first balanced JSON substring.</summary>
    public static string? ExtractJson(string raw)
    {
        var s = (raw ?? "").Trim();
        if (s.StartsWith("```")) s = Regex.Replace(s, @"^```(?:json|JSON)?\s*", "");
        if (s.EndsWith("```")) s = Regex.Replace(s, @"\s*```\s*$", "");
        int start = -1;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '{' || s[i] == '[') { start = i; break; }
        }
        if (start < 0) return null;
        int depth = 0; bool inStr = false, esc = false;
        for (int i = start; i < s.Length; i++)
        {
            var c = s[i];
            if (esc) { esc = false; continue; }
            if (c == '\\') { esc = true; continue; }
            if (c == '"') { inStr = !inStr; continue; }
            if (inStr) continue;
            if (c == '{' || c == '[') depth++;
            else if (c == '}' || c == ']')
            {
                depth--;
                if (depth == 0) return s.Substring(start, i - start + 1);
            }
        }
        return s.Substring(start);
    }

    /// <summary>Patches common Gemini typos: stray letters where { should be, trailing commas.</summary>
    public static string RepairJson(string s)
    {
        var x = Regex.Replace(s, @"(\},\s*)[a-zA-Z](\s+\")", "$1{$2");
        x = Regex.Replace(x, @",(\s*[\]\}])", "$1");
        return x;
    }
}
