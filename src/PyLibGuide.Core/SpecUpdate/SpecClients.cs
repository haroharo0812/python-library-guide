using System.Net;
using System.Text.Json;

namespace PyLibGuide.Core.SpecUpdate;

/// <summary>ダウンロード結果（生データを保持したまま返す）。</summary>
public sealed record DownloadResult(int HttpStatus, byte[] Content, string? ContentType)
{
    public long ByteCount => Content.LongLength;
    public string Text => System.Text.Encoding.UTF8.GetString(Content);
}

/// <summary>公開元から生データを取ってくるだけの共通クライアント。</summary>
public sealed class SpecDownloader : IDisposable
{
    private readonly HttpClient _http;

    public SpecDownloader(int timeoutSeconds = 60, HttpMessageHandler? handler = null)
    {
        var h = handler ?? new HttpClientHandler { AllowAutoRedirect = true };
        _http = new HttpClient(h, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 600)),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PyLibGuideViewer/1.0 (spec-update)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/plain, */*");
    }

    public async Task<DownloadResult> GetAsync(string url, CancellationToken ct = default)
    {
        using var res = await _http.GetAsync(url, ct).ConfigureAwait(false);
        var bytes = await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return new DownloadResult((int)res.StatusCode, bytes, res.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>到達確認だけ行う。到達できなければ null。</summary>
    public async Task<int?> ProbeAsync(string url, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                                       .ConfigureAwait(false);
            return (int)res.StatusCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}

// ---------------------------------------------------------------- endoflife.date

/// <summary>endoflife.date の Python サイクル情報。</summary>
public sealed record EolCycle(
    string Cycle, string? Latest, DateOnly? LatestReleaseDate,
    DateOnly? ReleaseDate, DateOnly? Eol, DateOnly? Support);

public static class EndOfLifeParser
{
    public const string Url = "https://endoflife.date/api/python.json";

    public static List<EolCycle> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<EolCycle>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) { return list; }

        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var cycle = Str(e, "cycle");
            if (string.IsNullOrEmpty(cycle)) { continue; }
            list.Add(new EolCycle(
                cycle,
                Str(e, "latest"),
                Date(e, "latestReleaseDate"),
                Date(e, "releaseDate"),
                Date(e, "eol"),
                Date(e, "support")));
        }
        return list;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>eol / support は日付のほか true / false が入ることがある。</summary>
    private static DateOnly? Date(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String) { return null; }
        return DateOnly.TryParse(v.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                                 System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    }
}

// ---------------------------------------------------------------- python.org

public sealed record PythonOrgRelease(string Name, string Version, DateOnly? ReleaseDate, bool IsLatest, bool PreRelease);

public static class PythonOrgParser
{
    public const string Url = "https://www.python.org/api/v2/downloads/release/?is_published=true";

    public static List<PythonOrgRelease> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<PythonOrgRelease>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) { return list; }

        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var name = e.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (string.IsNullOrEmpty(name)) { continue; }

            DateOnly? date = null;
            if (e.TryGetProperty("release_date", out var d) && d.ValueKind == JsonValueKind.String
                && DateTime.TryParse(d.GetString(), null,
                       System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
            {
                date = DateOnly.FromDateTime(dt);
            }

            list.Add(new PythonOrgRelease(
                name,
                ExtractVersion(name),
                date,
                e.TryGetProperty("is_latest", out var il) && il.ValueKind == JsonValueKind.True,
                e.TryGetProperty("pre_release", out var pr) && pr.ValueKind == JsonValueKind.True));
        }
        return list;
    }

    /// <summary>"Python 3.14.7" → "3.14.7"。</summary>
    internal static string ExtractVersion(string name)
    {
        var m = System.Text.RegularExpressions.Regex.Match(name, @"(\d+\.\d+(?:\.\d+)?(?:[a-z]+\d+)?)");
        return m.Success ? m.Groups[1].Value : name;
    }

    /// <summary>"3.14.7" → "3.14"。系列が取れなければ null。</summary>
    internal static string? SeriesOf(string version)
    {
        var m = System.Text.RegularExpressions.Regex.Match(version, @"^(\d+\.\d+)");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>系列ごとの最新の安定版（プレリリースを除く）を返す。</summary>
    public static Dictionary<string, PythonOrgRelease> LatestStableBySeries(IEnumerable<PythonOrgRelease> releases)
    {
        var map = new Dictionary<string, PythonOrgRelease>(StringComparer.Ordinal);
        foreach (var r in releases.Where(r => !r.PreRelease))
        {
            var series = SeriesOf(r.Version);
            if (series is null) { continue; }
            if (!map.TryGetValue(series, out var cur)
                || Services.PythonSpec.CompareVersions(r.Version, cur.Version) > 0)
            {
                map[series] = r;
            }
        }
        return map;
    }
}

// ---------------------------------------------------------------- peps.python.org

public sealed record PepEntry(int Number, string? Title, string? Status, string? Type, string? PythonVersion, string? Url);

public static class PepParser
{
    public const string Url = "https://peps.python.org/api/peps.json";

    public static Dictionary<int, PepEntry> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var map = new Dictionary<int, PepEntry>();
        if (doc.RootElement.ValueKind != JsonValueKind.Object) { return map; }

        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (!int.TryParse(prop.Name, out var number)) { continue; }
            var e = prop.Value;
            map[number] = new PepEntry(
                number,
                Str(e, "title"),
                Str(e, "status"),
                Str(e, "type"),
                Str(e, "python_version"),
                Str(e, "url") ?? $"https://peps.python.org/pep-{number:0000}/");
        }
        return map;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>文章から "PEP 686" のような参照を拾って番号を集める。</summary>
    public static SortedSet<int> ExtractReferences(IEnumerable<string?> texts)
    {
        var found = new SortedSet<int>();
        var rx = new System.Text.RegularExpressions.Regex(
            @"PEP[\s ]*(\d{1,4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var rxUrl = new System.Text.RegularExpressions.Regex(@"peps\.python\.org/pep-(\d{1,4})");

        foreach (var text in texts)
        {
            if (string.IsNullOrEmpty(text)) { continue; }
            foreach (System.Text.RegularExpressions.Match m in rx.Matches(text))
            {
                if (int.TryParse(m.Groups[1].Value, out var n) && n > 0) { found.Add(n); }
            }
            foreach (System.Text.RegularExpressions.Match m in rxUrl.Matches(text))
            {
                if (int.TryParse(m.Groups[1].Value, out var n) && n > 0) { found.Add(n); }
            }
        }
        return found;
    }
}
