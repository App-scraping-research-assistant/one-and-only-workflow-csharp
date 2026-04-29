/*
 * <summary>
 * Wraps the official Google Sheets v4 SDK with read/append/update helpers.
 * Auth via Application Default Credentials (set GOOGLE_APPLICATION_CREDENTIALS
 * to a service-account JSON path).
 * </summary>
 */

using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Google.Apis.Sheets.v4;
using Google.Apis.Sheets.v4.Data;

namespace Asra.Workers.Services;

public class SheetsService
{
    private readonly Lazy<SheetsService_> _client;

    public SheetsService()
    {
        _client = new Lazy<SheetsService_>(BuildClient);
    }

    private static SheetsService_ BuildClient()
    {
        var creds = GoogleCredential.GetApplicationDefault()
            .CreateScoped(SheetsService_.Scope.Spreadsheets);
        return new SheetsService_(new BaseClientService.Initializer
        {
            HttpClientInitializer = creds,
            ApplicationName = "asra-workers",
        });
    }

    /// <summary>Reads a sheet tab into a list of dicts keyed by header.</summary>
    public async Task<List<Dictionary<string, string>>> ReadTabAsync(string sheetId, string tab)
    {
        var req = _client.Value.Spreadsheets.Values.Get(sheetId, $"\'{tab}\'");
        var res = await req.ExecuteAsync();
        var values = res.Values;
        if (values == null || values.Count == 0) return new();
        var headers = values[0].Select(h => h?.ToString() ?? "").ToList();
        var rows = new List<Dictionary<string, string>>();
        for (int i = 1; i < values.Count; i++)
        {
            var dict = new Dictionary<string, string>();
            for (int j = 0; j < headers.Count; j++)
            {
                dict[headers[j]] = j < values[i].Count ? (values[i][j]?.ToString() ?? "") : "";
            }
            rows.Add(dict);
        }
        return rows;
    }

    /// <summary>Appends rows by reading the existing header order.</summary>
    public async Task AppendRowsAsync(string sheetId, string tab, IEnumerable<IDictionary<string, object?>> rows)
    {
        var rowList = rows.ToList();
        if (rowList.Count == 0) return;
        var headerRes = await _client.Value.Spreadsheets.Values.Get(sheetId, $"\'{tab}\'!A1:1").ExecuteAsync();
        var headers = (headerRes.Values?.FirstOrDefault() ?? new()).Select(h => h?.ToString() ?? "").ToList();
        var matrix = rowList
            .Select(r => headers.Select(h => (object?)(r.TryGetValue(h, out var v) ? (v ?? "") : "")).ToList())
            .ToList();
        var body = new ValueRange { Values = matrix.Select(r => (IList<object>)r.ToList()).ToList() };
        var append = _client.Value.Spreadsheets.Values.Append(body, sheetId, $"\'{tab}\'");
        append.ValueInputOption = SpreadsheetsResource.ValuesResource.AppendRequest.ValueInputOptionEnum.RAW;
        append.InsertDataOption = SpreadsheetsResource.ValuesResource.AppendRequest.InsertDataOptionEnum.INSERTROWS;
        await append.ExecuteAsync();
    }

    /// <summary>Updates specific cells (e.g. flipping `processed`=TRUE).</summary>
    public async Task UpdateCellsAsync(string sheetId, string tab, IEnumerable<(int Row, string Column, string Value)> updates)
    {
        var ups = updates.ToList();
        if (ups.Count == 0) return;
        var data = ups.Select(u => new ValueRange
        {
            Range = $"\'{tab}\'!{u.Column}{u.Row}",
            Values = new List<IList<object>> { new List<object> { u.Value } }
        }).ToList();
        var req = new BatchUpdateValuesRequest { ValueInputOption = "RAW", Data = data };
        await _client.Value.Spreadsheets.Values.BatchUpdate(req, sheetId).ExecuteAsync();
    }
}

// alias to avoid collision with our class name
internal class SheetsService_ : SheetsService_Base { public SheetsService_(BaseClientService.Initializer i) : base(i) { } }
internal abstract class SheetsService_Base : Google.Apis.Sheets.v4.SheetsService
{
    protected SheetsService_Base(BaseClientService.Initializer i) : base(i) { }
}
