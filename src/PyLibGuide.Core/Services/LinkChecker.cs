using System.Net;

namespace PyLibGuide.Core.Services;

/// <summary>出典 URL の HTTP 疎通を確認する。</summary>
public sealed class LinkChecker : IDisposable
{
    private readonly HttpClient _http;

    public LinkChecker(int timeoutSeconds = 30, HttpMessageHandler? handler = null)
    {
        var h = handler ?? new HttpClientHandler { AllowAutoRedirect = true };
        _http = new HttpClient(h, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 300)),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (compatible; PyLibGuideViewer/1.0; link-check)");
    }

    /// <summary>到達できれば HTTP ステータス、到達できなければ null。</summary>
    public async Task<int?> CheckAsync(string url, CancellationToken ct = default)
    {
        try
        {
            // HEAD を拒むサイトがあるため GET で確認する（本文は読み捨てる）
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                                       .ConfigureAwait(false);
            return (int)res.StatusCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;   // タイムアウト
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    public static bool IsSuccess(int? status) => status is >= 200 and < 400;

    public void Dispose() => _http.Dispose();
}
