using System.Net;
using System.Text.Json;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.Services;

namespace PyLibGuide.Core.PyPi;

/// <summary>PyPI 公式 JSON API から最新版を取得する。調査時と同じ取得方法。</summary>
public sealed class PyPiClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public PyPiClient(string baseUrl = "https://pypi.org/pypi", int timeoutSeconds = 30, HttpMessageHandler? handler = null)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: true);
        _http.Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 300));
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PyLibGuideViewer/1.0 (survey-verification)");
    }

    public sealed record PackageInfo(string Name, string Version, DateOnly? Released, string? RequiresPython, string? License);

    public async Task<PackageInfo?> GetPackageAsync(string packageName, CancellationToken ct = default)
    {
        var url = $"{_baseUrl}/{Uri.EscapeDataString(packageName)}/json";
        using var res = await _http.GetAsync(url, ct).ConfigureAwait(false);
        if (res.StatusCode == HttpStatusCode.NotFound) { return null; }
        res.EnsureSuccessStatusCode();

        await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        return Parse(doc, packageName);
    }

    internal static PackageInfo? Parse(JsonDocument doc, string fallbackName)
    {
        if (!doc.RootElement.TryGetProperty("info", out var info)) { return null; }

        var name = info.TryGetProperty("name", out var n) ? n.GetString() ?? fallbackName : fallbackName;
        var version = info.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
        if (string.IsNullOrEmpty(version)) { return null; }

        var requires = info.TryGetProperty("requires_python", out var rp) ? rp.GetString() : null;
        var license = info.TryGetProperty("license_expression", out var le) ? le.GetString() : null;

        DateOnly? released = null;
        if (doc.RootElement.TryGetProperty("releases", out var releases)
            && releases.TryGetProperty(version, out var files)
            && files.ValueKind == JsonValueKind.Array
            && files.GetArrayLength() > 0)
        {
            var first = files[0];
            if (first.TryGetProperty("upload_time_iso_8601", out var t)
                && DateTime.TryParse(t.GetString(), null,
                       System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
            {
                released = DateOnly.FromDateTime(dt);
            }
        }

        return new PackageInfo(name, version, released, requires, license);
    }

    /// <summary>1 件分の照会結果を、調査時の版数と突き合わせて区分に落とす。</summary>
    public async Task<VersionCheckResult> CheckAsync(string packageName, string? surveyVersion, CancellationToken ct = default)
    {
        try
        {
            var info = await GetPackageAsync(packageName, ct).ConfigureAwait(false);
            if (info is null)
            {
                return new VersionCheckResult
                {
                    PackageName = packageName,
                    OldVersion = surveyVersion,
                    StatusName = CheckStatus.NotFound,
                    Message = "PyPI に該当パッケージがありません（404）",
                };
            }

            var cmp = PythonSpec.CompareVersions(info.Version, surveyVersion);
            var status = cmp switch
            {
                0 => CheckStatus.Same,
                > 0 => CheckStatus.Updated,
                _ => CheckStatus.Older,
            };

            return new VersionCheckResult
            {
                PackageName = packageName,
                OldVersion = surveyVersion,
                NewVersion = info.Version,
                ReleasedOn = info.Released,
                StatusName = status,
                Message = status == CheckStatus.Same ? null : $"{surveyVersion} → {info.Version}",
            };
        }
        // HttpClient はタイムアウトでも TaskCanceledException を投げるため、
        // 利用者が中止した場合だけ再送出し、タイムアウトはエラーとして返す。
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new VersionCheckResult
            {
                PackageName = packageName,
                OldVersion = surveyVersion,
                StatusName = CheckStatus.Error,
                Message = $"応答がありません（{_http.Timeout.TotalSeconds:F0} 秒で打ち切り）",
            };
        }
        catch (Exception ex)
        {
            return new VersionCheckResult
            {
                PackageName = packageName,
                OldVersion = surveyVersion,
                StatusName = CheckStatus.Error,
                Message = ex.Message,
            };
        }
    }

    public void Dispose() => _http.Dispose();
}
