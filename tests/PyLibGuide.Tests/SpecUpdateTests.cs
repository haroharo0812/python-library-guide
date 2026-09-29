using PyLibGuide.Core.Data;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.SpecUpdate;

namespace PyLibGuide.Tests;

public class EndOfLifeParserTests
{
    private const string Sample = """
        [
          {"cycle":"3.14","releaseDate":"2025-10-07","eol":"2030-10-31",
           "latest":"3.14.7","latestReleaseDate":"2026-08-05","lts":false,"support":"2027-10-01"},
          {"cycle":"3.9","releaseDate":"2020-10-05","eol":"2025-10-31",
           "latest":"3.9.25","latestReleaseDate":"2025-10-31","lts":false,"support":false}
        ]
        """;

    [Fact]
    public void 系列ごとの情報を取り出す()
    {
        var list = EndOfLifeParser.Parse(Sample);
        Assert.Equal(2, list.Count);

        var c = list[0];
        Assert.Equal("3.14", c.Cycle);
        Assert.Equal("3.14.7", c.Latest);
        Assert.Equal(new DateOnly(2026, 8, 5), c.LatestReleaseDate);
        Assert.Equal(new DateOnly(2025, 10, 7), c.ReleaseDate);
        Assert.Equal(new DateOnly(2030, 10, 31), c.Eol);
        Assert.Equal(new DateOnly(2027, 10, 1), c.Support);
    }

    [Fact]
    public void supportが真偽値でも落ちない()
    {
        // endoflife.date は日付のかわりに false を返すことがある
        var list = EndOfLifeParser.Parse(Sample);
        Assert.Null(list[1].Support);
        Assert.Equal(new DateOnly(2025, 10, 31), list[1].Eol);
    }

    [Fact]
    public void 配列でなければ空を返す()
    {
        Assert.Empty(EndOfLifeParser.Parse("""{"error":"x"}"""));
    }
}

public class PythonOrgParserTests
{
    private const string Sample = """
        [
          {"name":"Python 3.14.7","release_date":"2026-08-05T12:40:32Z","is_latest":true,"pre_release":false},
          {"name":"Python 3.14.6","release_date":"2026-07-01T00:00:00Z","is_latest":false,"pre_release":false},
          {"name":"Python 3.15.0rc2","release_date":"2026-09-01T11:34:43Z","is_latest":false,"pre_release":true},
          {"name":"Python 3.13.15","release_date":"2026-08-05T13:19:06Z","is_latest":false,"pre_release":false}
        ]
        """;

    [Theory]
    [InlineData("Python 3.14.7", "3.14.7")]
    [InlineData("Python 3.15.0rc2", "3.15.0rc2")]
    [InlineData("Python 2.7", "2.7")]
    public void 版数を取り出す(string name, string expected)
    {
        Assert.Equal(expected, PythonOrgParser.ExtractVersion(name));
    }

    [Theory]
    [InlineData("3.14.7", "3.14")]
    [InlineData("3.15.0rc2", "3.15")]
    [InlineData("abc", null)]
    public void 系列を取り出す(string version, string? expected)
    {
        Assert.Equal(expected, PythonOrgParser.SeriesOf(version));
    }

    [Fact]
    public void 系列ごとの最新安定版を返す()
    {
        var releases = PythonOrgParser.Parse(Sample);
        Assert.Equal(4, releases.Count);

        var latest = PythonOrgParser.LatestStableBySeries(releases);
        Assert.Equal("3.14.7", latest["3.14"].Version);
        Assert.Equal("3.13.15", latest["3.13"].Version);
        // プレリリースだけの系列は含めない
        Assert.False(latest.ContainsKey("3.15"));
    }
}

public class PepParserTests
{
    private const string Sample = """
        {
          "686": {"number":686,"title":"Make UTF-8 mode default","status":"Final",
                  "type":"Standards Track","python_version":"3.15","url":"https://peps.python.org/pep-0686/"},
          "751": {"number":751,"title":"A file format to record Python dependencies","status":"Final",
                  "type":"Standards Track","python_version":null,"url":"https://peps.python.org/pep-0751/"}
        }
        """;

    [Fact]
    public void PEPを番号で引ける()
    {
        var map = PepParser.Parse(Sample);
        Assert.Equal(2, map.Count);
        Assert.Equal("Final", map[686].Status);
        Assert.Equal("3.15", map[686].PythonVersion);
        Assert.Null(map[751].PythonVersion);
        Assert.Equal("https://peps.python.org/pep-0686/", map[686].Url);
    }

    [Theory]
    [InlineData("PEP 686 により UTF-8 が既定になる", new[] { 686 })]
    [InlineData("PEP649 と PEP 749 の両方", new[] { 649, 749 })]
    [InlineData("https://peps.python.org/pep-0790/", new[] { 790 })]
    [InlineData("pep 751 は小文字でも拾う", new[] { 751 })]
    [InlineData("PEP が付かない 686 は拾わない", new int[0])]
    public void 文章からPEP番号を拾う(string text, int[] expected)
    {
        Assert.Equal(expected, PepParser.ExtractReferences([text]).ToArray());
    }

    [Fact]
    public void 複数の文章から重複なく集める()
    {
        var found = PepParser.ExtractReferences(
            ["PEP 686 と PEP 810", "PEP 686 を再掲", null, "", "https://peps.python.org/pep-0751/"]);
        Assert.Equal([686, 751, 810], found.ToArray());
    }
}

public class SpecSourceTests
{
    [Fact]
    public void PyPIの到達確認は代表パッケージのURLを使う()
    {
        // base_url がテンプレート（{package}）なのでそのままでは確認できない
        var source = new SpecSource { SourceCode = SpecSourceCode.PyPi, BaseUrl = "https://pypi.org/pypi/{package}/json" };
        Assert.Equal("https://pypi.org/pypi/pip/json", SpecUpdateService.ProbeUrlOf(source));
    }

    [Fact]
    public void その他の公開元はbase_urlをそのまま使う()
    {
        var source = new SpecSource { SourceCode = SpecSourceCode.EndOfLife, BaseUrl = EndOfLifeParser.Url };
        Assert.Equal(EndOfLifeParser.Url, SpecUpdateService.ProbeUrlOf(source));
    }

    [Fact]
    public void 公開元コードは4種類()
    {
        Assert.Equal(["pypi", "eol", "pyorg", "peps"], SpecSourceCode.All);
    }

    [Fact]
    public void 取得結果の区分に一部失敗がある()
    {
        // 取りこぼしを「差分なし」と取り違えないための区分
        Assert.Equal("一部失敗", SpecFetchResult.Partial);
        Assert.NotEqual(SpecFetchResult.Success, SpecFetchResult.Partial);
    }

    [Fact]
    public void HTTPタイムアウトの既定は巨大な応答に耐える長さ()
    {
        // PyPI の JSON は regex で 7MB・35 秒に達するため 30 秒では取りこぼす
        Assert.True(new AppSettings().HttpTimeoutSeconds >= 120);
    }
}

/// <summary>
/// 取り込み済み DB に対する結合テスト。SQL Server が無い環境では検証せずに終わる。
/// </summary>
public class SpecRepositoryTests
{
    private readonly SpecRepository? _repo;

    public SpecRepositoryTests()
    {
        if (TestPaths.DatabaseAvailable)
        {
            _repo = new SpecRepository(new SqlConnectionFactory(TestPaths.Settings.ConnectionString));
        }
    }

    private bool NoDatabase => _repo is null || !_repo.IsReady();

    [Fact]
    public void 公開元が4件登録されている()
    {
        if (NoDatabase) { return; }
        var sources = _repo!.GetSources();
        Assert.Equal(4, sources.Count);
        Assert.Equal(["pypi", "eol", "pyorg", "peps"], sources.Select(s => s.SourceCode));
        Assert.All(sources, s => Assert.StartsWith("https://", s.BaseUrl, StringComparison.Ordinal));
        Assert.All(sources, s => Assert.False(string.IsNullOrWhiteSpace(s.Publisher)));
    }

    [Fact]
    public void 取得履歴を記録できる()
    {
        if (NoDatabase) { return; }

        var runId = Guid.NewGuid();
        var started = DateTime.Now;
        var fetchId = _repo!.BeginFetch(runId, SpecSourceCode.EndOfLife, started);
        Assert.True(fetchId > 0);

        var result = new SpecFetchResult
        {
            FetchId = fetchId,
            RunId = runId,
            SourceCode = SpecSourceCode.EndOfLife,
            StartedAt = started,
            FinishedAt = DateTime.Now,
            HttpStatus = 200,
            ByteCount = 1234,
            ItemCount = 17,
            ResultName = SpecFetchResult.Success,
            Message = "テスト",
        };
        _repo.FinishFetch(result);

        var summary = _repo.GetFetchSummary();
        Assert.Contains(summary, s => s.FetchId == fetchId && s.Result == SpecFetchResult.Success);
    }

    [Fact]
    public void 差分の記録と適用ができる()
    {
        if (NoDatabase) { return; }

        var survey = new SurveyRepository(new SqlConnectionFactory(TestPaths.Settings.ConnectionString));
        var before = survey.GetLibraries().FirstOrDefault(l => l.PackageName == "pip");
        if (before is null) { return; }

        var runId = Guid.NewGuid();
        var fetchId = _repo!.BeginFetch(runId, SpecSourceCode.PyPi, DateTime.Now);
        _repo.InsertChanges(fetchId, SpecSourceCode.PyPi,
        [
            new SpecChange
            {
                TargetKind = SpecTargetKind.Library,
                TargetKey = "pip",
                FieldName = "ライセンス",
                OldValue = before.LicenseName,
                NewValue = "TEST-LICENSE",
                ChangeKind = SpecChangeKind.Changed,
            },
        ]);

        var pending = _repo.GetChanges(fetchId);
        Assert.Single(pending);

        var applied = _repo.ApplyChanges(pending);
        Assert.Equal(1, applied);

        var after = survey.GetLibraries().Single(l => l.PackageName == "pip");
        Assert.Equal("TEST-LICENSE", after.LicenseName);

        // 適用済みは未適用一覧に出ない
        Assert.Empty(_repo.GetChanges(fetchId, pendingOnly: true));

        // 後片付け：元の値に戻す
        var revertFetch = _repo.BeginFetch(Guid.NewGuid(), SpecSourceCode.PyPi, DateTime.Now);
        _repo.InsertChanges(revertFetch, SpecSourceCode.PyPi,
        [
            new SpecChange
            {
                TargetKind = SpecTargetKind.Library,
                TargetKey = "pip",
                FieldName = "ライセンス",
                OldValue = "TEST-LICENSE",
                NewValue = before.LicenseName,
                ChangeKind = SpecChangeKind.Changed,
            },
        ]);
        _repo.ApplyChanges(_repo.GetChanges(revertFetch));
        Assert.Equal(before.LicenseName, survey.GetLibraries().Single(l => l.PackageName == "pip").LicenseName);
    }

    [Fact]
    public void 未知の項目名は適用されない()
    {
        if (NoDatabase) { return; }

        var fetchId = _repo!.BeginFetch(Guid.NewGuid(), SpecSourceCode.PyPi, DateTime.Now);
        _repo.InsertChanges(fetchId, SpecSourceCode.PyPi,
        [
            new SpecChange
            {
                TargetKind = SpecTargetKind.Library,
                TargetKey = "pip",
                FieldName = "存在しない項目",
                NewValue = "x",
                ChangeKind = SpecChangeKind.Changed,
            },
        ]);
        // 列に対応付かない差分は反映件数に数えない
        Assert.Equal(0, _repo.ApplyChanges(_repo.GetChanges(fetchId)));

        // 反映されないまま残り続けるので破棄する
        Assert.Equal(1, _repo.DiscardChanges(fetchId));
        Assert.Empty(_repo.GetChanges(fetchId));
    }

    [Fact]
    public void 調査データが参照するPEPを拾える()
    {
        if (NoDatabase) { return; }
        var texts = _repo!.GetAllText();
        Assert.NotEmpty(texts);

        var refs = PepParser.ExtractReferences(texts);
        // 出典一覧に載っている PEP は必ず含まれる
        var inSources = _repo.GetPepNumbersInSources();
        Assert.NotEmpty(inSources);
        Assert.All(inSources, n => Assert.Contains(n, refs));
    }

    [Fact]
    public void PEPマスタが登録されている()
    {
        if (NoDatabase) { return; }
        var peps = _repo!.GetPeps();
        if (peps.Count == 0) { return; }   // まだ一度も取得していない場合

        Assert.All(peps, p => Assert.True(p.PepNo > 0));
        Assert.Contains(peps, p => p.InSources);
        // 出典に載っている PEP には URL がある
        Assert.All(peps.Where(p => p.InSources), p => Assert.NotNull(p.PepUrl));
    }
}
