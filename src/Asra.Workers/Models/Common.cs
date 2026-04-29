using System.Text.Json.Serialization;

namespace Asra.Workers.Models;

/// <summary>One row staged by Workflow A (apify-scrapers).</summary>
public record StagingRow(
    string Date,
    string Source,
    string Url,
    string Title,
    string Text,
    string Metadata,
    string Processed = "FALSE"
);

/// <summary>Generic Apify dataset item — keys vary per actor.</summary>
public class ApifyItem : Dictionary<string, object?> { }
