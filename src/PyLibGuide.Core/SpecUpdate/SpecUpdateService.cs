using System.Text.Json;
using PyLibGuide.Core.Data;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.PyPi;

namespace PyLibGuide.Core.SpecUpdate;

/// <summary>
/// 公開元から最新仕様を取得し、いま DB にある内容との差分を出す。
/// 取得と差分検出までを行い、マスタへの反映は利用者が選んでから行う。
/// </summary>
public sealed class SpecUpdateService(
    SpecRepository specRepository,
    SurveyRepository surveyRepository,
    AppSettings settings)
{
    public sealed record Progress(string Message, int Done, int Total);

    /// <summary>取得した生データの保存先。</summary>
    public string SnapshotDirectory { get; } = ResolveSnapshotDirectory(settings);

    private static string ResolveSnapshotDirectory(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.SnapshotDirectory))
        {
            return settings.SnapshotDirectory;
        }
        // リポジトリ直下（PyLibGuide.slnx のある場所）の data\snapshots に置く
        var slnx = AppSettings.FindUpwards(AppContext.BaseDirectory, "PyLibGuide.slnx");
        var root = slnx is not null
            ? Path.GetDirectoryName(slnx)!
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PyLibGuide");
        return Path.Combine(root, "data", "snapshots");
    }

    // ---------------------------------------------------------------- 到達確認

    public async Task<int?> ProbeAsync(SpecSource source, CancellationToken ct = default)
    {
        using var dl = new SpecDownloader(settings.HttpTimeoutSeconds);
        var url = ProbeUrlOf(source);
        var status = await dl.ProbeAsync(url, ct).ConfigureAwait(false);
        specRepository.UpdateSourceState(source.SourceCode, status,
            status is null ? "到達できません" : $"HTTP {status}", touchFetchedAt: false);
        return status;
    }

    /// <summary>公開元の到達確認に使う URL（PyPI はテンプレートなので代表パッケージで確かめる）。</summary>
    public static string ProbeUrlOf(SpecSource source) => source.SourceCode switch
    {
        SpecSourceCode.PyPi => "https://pypi.org/pypi/pip/json",
        _ => source.BaseUrl,
    };

    // ---------------------------------------------------------------- 取得と差分

    public async Task<SpecFetchResult> FetchAsync(
        SpecSource source, Guid runId,
        IProgress<Progress>? progress = null, CancellationToken ct = default)
    {
        var started = DateTime.Now;
        var result = new SpecFetchResult
        {
            RunId = runId,
            SourceCode = source.SourceCode,
            StartedAt = started,
            ResultName = SpecFetchResult.Success,
        };
        result.FetchId = specRepository.BeginFetch(runId, source.SourceCode, started);

        try
        {
            switch (source.SourceCode)
            {
                case SpecSourceCode.EndOfLife:
                    await FetchEndOfLifeAsync(result, progress, ct).ConfigureAwait(false);
                    break;
                case SpecSourceCode.PythonOrg:
                    await FetchPythonOrgAsync(result, progress, ct).ConfigureAwait(false);
                    break;
                case SpecSourceCode.Peps:
                    await FetchPepsAsync(result, progress, ct).ConfigureAwait(false);
                    break;
                case SpecSourceCode.PyPi:
                    await FetchPyPiAsync(result, progress, ct).ConfigureAwait(false);
                    break;
                default:
                    throw new NotSupportedException($"未対応の公開元です: {source.SourceCode}");
            }

            if (result.Changes.Count > 0)
            {
                specRepository.InsertChanges(result.FetchId, source.SourceCode, result.Changes);
                result.PersistedChangeCount = result.Changes.Count;
            }
            result.Message ??= $"{result.ItemCount:N0} 件を取得し、差分 {result.Changes.Count:N0} 件を検出";
        }
        catch (OperationCanceledException)
        {
            result.ResultName = SpecFetchResult.Skipped;
            result.Message = "利用者の操作により中止しました";
        }
        catch (Exception ex)
        {
            result.ResultName = SpecFetchResult.Failed;
            result.Message = $"{ex.GetType().Name}: {ex.Message}";
        }
        finally
        {
            result.FinishedAt = DateTime.Now;
            specRepository.FinishFetch(result);
            // 一部失敗でも取得自体は行っているので最終取得日時は更新する
            specRepository.UpdateSourceState(source.SourceCode, result.HttpStatus, result.Message,
                touchFetchedAt: result.ResultName is SpecFetchResult.Success or SpecFetchResult.Partial);
        }

        return result;
    }

    // ---------------------------------------------------------------- endoflife.date

    private async Task FetchEndOfLifeAsync(SpecFetchResult result, IProgress<Progress>? progress, CancellationToken ct)
    {
        progress?.Report(new Progress("endoflife.date から取得しています…", 0, 1));

        using var dl = new SpecDownloader(settings.HttpTimeoutSeconds);
        var res = await dl.GetAsync(EndOfLifeParser.Url, ct).ConfigureAwait(false);
        result.HttpStatus = res.HttpStatus;
        result.ByteCount = res.ByteCount;
        if (res.HttpStatus != 200) { throw new HttpRequestException($"HTTP {res.HttpStatus}"); }

        result.SnapshotPath = SaveSnapshot(result.SourceCode, res.Content);

        var cycles = EndOfLifeParser.Parse(res.Text);
        result.ItemCount = cycles.Count;

        var current = surveyRepository.GetRuntimes();
        foreach (var rt in current)
        {
            var c = cycles.FirstOrDefault(x => x.Cycle == rt.Series);
            if (c is null) { continue; }

            Compare(result, SpecTargetKind.Runtime, rt.Series, "最新パッチ", rt.LatestPatch, c.Latest);
            Compare(result, SpecTargetKind.Runtime, rt.Series, "初回リリース", rt.FirstRelease, Fmt(c.ReleaseDate));
            Compare(result, SpecTargetKind.Runtime, rt.Series, "EOL", rt.Eol, Fmt(c.Eol));
            // バグ修正終了は「2027-10 頃」のような概数表記のため、年月が一致していれば差分としない
            CompareLoose(result, SpecTargetKind.Runtime, rt.Series, "バグ修正終了", rt.BugfixEnd, Fmt(c.Support));
        }
        progress?.Report(new Progress($"{cycles.Count} 系列を確認しました", 1, 1));
    }

    // ---------------------------------------------------------------- python.org

    private async Task FetchPythonOrgAsync(SpecFetchResult result, IProgress<Progress>? progress, CancellationToken ct)
    {
        progress?.Report(new Progress("python.org から取得しています…", 0, 1));

        using var dl = new SpecDownloader(settings.HttpTimeoutSeconds);
        var res = await dl.GetAsync(PythonOrgParser.Url, ct).ConfigureAwait(false);
        result.HttpStatus = res.HttpStatus;
        result.ByteCount = res.ByteCount;
        if (res.HttpStatus != 200) { throw new HttpRequestException($"HTTP {res.HttpStatus}"); }

        result.SnapshotPath = SaveSnapshot(result.SourceCode, res.Content);

        var releases = PythonOrgParser.Parse(res.Text);
        result.ItemCount = releases.Count;
        var latest = PythonOrgParser.LatestStableBySeries(releases);

        foreach (var rt in surveyRepository.GetRuntimes())
        {
            if (!latest.TryGetValue(rt.Series, out var rel)) { continue; }
            Compare(result, SpecTargetKind.Runtime, rt.Series, "最新パッチ", rt.LatestPatch, rel.Version);
        }
        progress?.Report(new Progress($"{releases.Count} リリースを確認しました", 1, 1));
    }

    // ---------------------------------------------------------------- PEPs

    private async Task FetchPepsAsync(SpecFetchResult result, IProgress<Progress>? progress, CancellationToken ct)
    {
        progress?.Report(new Progress("peps.python.org から取得しています…", 0, 1));

        using var dl = new SpecDownloader(settings.HttpTimeoutSeconds);
        var res = await dl.GetAsync(PepParser.Url, ct).ConfigureAwait(false);
        result.HttpStatus = res.HttpStatus;
        result.ByteCount = res.ByteCount;
        if (res.HttpStatus != 200) { throw new HttpRequestException($"HTTP {res.HttpStatus}"); }

        result.SnapshotPath = SaveSnapshot(result.SourceCode, res.Content);

        var all = PepParser.Parse(res.Text);

        // 調査の本文・出典から参照されている PEP 番号だけを対象にする
        var referenced = PepParser.ExtractReferences(specRepository.GetAllText());
        var inSources = specRepository.GetPepNumbersInSources();
        var targets = referenced.Where(all.ContainsKey).ToList();
        result.ItemCount = targets.Count;

        var known = specRepository.GetPeps().ToDictionary(p => p.PepNo);
        var done = 0;

        foreach (var no in targets)
        {
            ct.ThrowIfCancellationRequested();
            var e = all[no];

            if (!known.TryGetValue(no, out var cur))
            {
                // 初回はマスタへ登録し、内容そのものを「新規」として記録する
                specRepository.InsertPepIfMissing(new PepRow
                {
                    PepNo = no,
                    Title = e.Title,
                    StatusName = e.Status,
                    PepType = e.Type,
                    PythonVersion = e.PythonVersion,
                    PepUrl = e.Url,
                    InSources = inSources.Contains(no),
                });
                result.Changes.Add(New(SpecTargetKind.Pep, no.ToString(), "状態", null, e.Status));
            }
            else
            {
                Compare(result, SpecTargetKind.Pep, no.ToString(), "状態", cur.StatusName, e.Status);
                Compare(result, SpecTargetKind.Pep, no.ToString(), "対象Python", cur.PythonVersion, e.PythonVersion);
                Compare(result, SpecTargetKind.Pep, no.ToString(), "表題", cur.Title, e.Title);
                specRepository.InsertPepIfMissing(new PepRow
                {
                    PepNo = no,
                    Title = e.Title,
                    StatusName = e.Status,
                    PepType = e.Type,
                    PythonVersion = e.PythonVersion,
                    PepUrl = e.Url,
                    InSources = inSources.Contains(no),
                });
            }

            progress?.Report(new Progress($"PEP を確認中… {++done} / {targets.Count}", done, targets.Count));
        }
    }

    // ---------------------------------------------------------------- PyPI

    private async Task FetchPyPiAsync(SpecFetchResult result, IProgress<Progress>? progress, CancellationToken ct)
    {
        var libraries = surveyRepository.GetLibraries();
        result.ItemCount = libraries.Count;

        using var client = new PyPiClient(settings.PyPiBaseUrl, settings.HttpTimeoutSeconds);
        var snapshot = new List<object>();
        var lockObj = new object();
        var done = 0;

        // 1 回目は 8 並列。失敗したものは同時実行数を落として 1 度だけ取り直す。
        // PyPI の JSON は全リリース履歴を含み、regex で 7MB あるため混雑すると取りこぼす。
        var failed = await QueryAsync(libraries.Select(l => l.PackageName).ToList(), 8).ConfigureAwait(false);
        if (failed.Count > 0)
        {
            progress?.Report(new Progress($"取りこぼし {failed.Count} 件を取り直しています…", done, libraries.Count + failed.Count));
            failed = await QueryAsync(failed, 2).ConfigureAwait(false);
        }

        result.HttpStatus = 200;
        var json = JsonSerializer.SerializeToUtf8Bytes(snapshot,
            new JsonSerializerOptions { WriteIndented = true });
        result.ByteCount = json.LongLength;
        result.SnapshotPath = SaveSnapshot(result.SourceCode, json);

        var okCount = libraries.Count - failed.Count;
        result.Message = $"{libraries.Count:N0} 件中 {okCount:N0} 件を取得し、差分 {result.Changes.Count:N0} 件を検出";
        if (failed.Count > 0)
        {
            // 取得できなかったものがあると「差分なし」を取りこぼしと取り違えるため、結果に明示する
            result.ResultName = SpecFetchResult.Partial;
            result.Message += $"。取得できなかったもの（{failed.Count} 件）: "
                            + string.Join(", ", failed.Take(15))
                            + (failed.Count > 15 ? " ほか" : "");
        }
        return;

        // 指定したパッケージを照会し、取得できなかったものを返す
        async Task<List<string>> QueryAsync(List<string> names, int parallel)
        {
            var gate = new SemaphoreSlim(parallel);
            var stillFailed = new List<string>();
            var byName = libraries.ToDictionary(l => l.PackageName, StringComparer.Ordinal);

            var tasks = names.Select(async name =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    var info = await client.GetPackageAsync(name, ct).ConfigureAwait(false);
                    lock (lockObj)
                    {
                        if (info is null)
                        {
                            // PyPI に存在しない。取りこぼしではないので再試行の対象にしない
                            snapshot.Add(new { name, version = (string?)null, error = "404" });
                            return;
                        }
                        snapshot.Add(new
                        {
                            name,
                            version = info.Version,
                            released = info.Released?.ToString("yyyy-MM-dd"),
                            requires_python = info.RequiresPython,
                            license = info.License,
                        });
                        if (!byName.TryGetValue(name, out var lib)) { return; }
                        Compare(result, SpecTargetKind.Library, name, "最新版", lib.LatestVersion, info.Version);
                        Compare(result, SpecTargetKind.Library, name, "公開日",
                                lib.ReleasedOn?.ToString("yyyy-MM-dd"), info.Released?.ToString("yyyy-MM-dd"));
                        Compare(result, SpecTargetKind.Library, name, "対応Python", lib.RequiresPython, info.RequiresPython);
                        Compare(result, SpecTargetKind.Library, name, "ライセンス", lib.LicenseName, info.License);
                    }
                }
                // HttpClient はタイムアウトでも TaskCanceledException を投げる。
                // 利用者の中止だけを中止として扱い、タイムアウトは取りこぼしとして記録する。
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    lock (lockObj)
                    {
                        stillFailed.Add(name);
                        snapshot.Add(new { name, error = ex.Message });
                    }
                }
                finally
                {
                    gate.Release();
                    var n = Interlocked.Increment(ref done);
                    progress?.Report(new Progress($"PyPI へ照会中… {n:N0} / {libraries.Count:N0}",
                                                  Math.Min(n, libraries.Count), libraries.Count));
                }
            }).ToList();

            await Task.WhenAll(tasks).ConfigureAwait(false);
            return stillFailed;
        }
    }

    // ---------------------------------------------------------------- 差分の判定

    private static void Compare(SpecFetchResult result, string kind, string key, string field,
                                string? oldValue, string? newValue)
    {
        var o = Norm(oldValue);
        var n = Norm(newValue);
        if (n is null) { return; }          // 取得できなかった項目は差分にしない
        if (string.Equals(o, n, StringComparison.Ordinal)) { return; }

        result.Changes.Add(new SpecChange
        {
            TargetKind = kind,
            TargetKey = key,
            FieldName = field,
            OldValue = oldValue,
            NewValue = newValue,
            ChangeKind = o is null ? SpecChangeKind.New : SpecChangeKind.Changed,
        });
    }

    /// <summary>「2027-10 頃」のような概数表記は年月が一致していれば差分としない。</summary>
    private static void CompareLoose(SpecFetchResult result, string kind, string key, string field,
                                     string? oldValue, string? newValue)
    {
        var o = Norm(oldValue);
        var n = Norm(newValue);
        if (n is null) { return; }
        if (o is not null && YearMonth(o) is { } ym && ym == YearMonth(n)) { return; }
        Compare(result, kind, key, field, oldValue, newValue);
    }

    private static string? YearMonth(string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d{4})[-/](\d{1,2})");
        return m.Success ? $"{m.Groups[1].Value}-{int.Parse(m.Groups[2].Value):00}" : null;
    }

    private static SpecChange New(string kind, string key, string field, string? oldValue, string? newValue) => new()
    {
        TargetKind = kind,
        TargetKey = key,
        FieldName = field,
        OldValue = oldValue,
        NewValue = newValue,
        ChangeKind = SpecChangeKind.New,
    };

    private static string? Norm(string? value)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) || v == "—" ? null : v;
    }

    private static string? Fmt(DateOnly? d) => d?.ToString("yyyy-MM-dd");

    // ---------------------------------------------------------------- スナップショット

    /// <summary>取得した生データをそのままファイルに残す（後から検証できるように）。</summary>
    internal string SaveSnapshot(string sourceCode, byte[] content)
    {
        Directory.CreateDirectory(SnapshotDirectory);
        var name = $"{DateTime.Now:yyyyMMdd_HHmmss}_{sourceCode}.json";
        var path = Path.Combine(SnapshotDirectory, name);
        File.WriteAllBytes(path, content);
        return path;
    }
}
