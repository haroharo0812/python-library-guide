using PyLibGuide.Core.Data;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.Services;

namespace PyLibGuide.Tests;

/// <summary>
/// 取り込み済みの PyLibGuideDb に対する結合テスト。
/// SQL Server が無い環境では（テストを落とさずに）何も検証せずに終わる。
/// </summary>
public class RepositoryTests
{
    private readonly SurveyRepository? _repo;

    public RepositoryTests()
    {
        if (TestPaths.DatabaseAvailable)
        {
            _repo = new SurveyRepository(new SqlConnectionFactory(TestPaths.Settings.ConnectionString));
        }
    }

    private bool NoDatabase => _repo is null || !_repo.HasData();

    [Fact]
    public void 調査メタ情報を取得できる()
    {
        if (NoDatabase) { return; }
        var s = _repo!.GetSurvey();
        Assert.NotNull(s);
        Assert.Equal("PY-SRV-2026-001", s!.DocNo);
        Assert.Equal(new DateOnly(2026, 9, 19), s.BaseDate);
        Assert.Equal(472, s.LibraryCount);
        Assert.Equal(74, s.SourceCount);
    }

    [Fact]
    public void ライブラリを全件取得できる()
    {
        if (NoDatabase) { return; }
        var libs = _repo!.GetLibraries();
        Assert.Equal(472, libs.Count);
        Assert.Equal(472, libs.Select(l => l.PackageName).Distinct().Count());
        Assert.All(libs, l => Assert.False(string.IsNullOrWhiteSpace(l.CategoryName)));
    }

    [Fact]
    public void キーワードで絞り込める()
    {
        if (NoDatabase) { return; }
        var hits = _repo!.GetLibraries(new LibraryFilter { Keyword = "pandas" });
        Assert.Contains(hits, l => l.PackageName == "pandas");
        Assert.All(hits, l =>
            Assert.True(l.PackageName.Contains("pandas", StringComparison.OrdinalIgnoreCase)
                     || (l.Description?.Contains("pandas", StringComparison.OrdinalIgnoreCase) ?? false)
                     || l.CategoryName.Contains("pandas", StringComparison.OrdinalIgnoreCase)
                     || (l.LicenseName?.Contains("pandas", StringComparison.OrdinalIgnoreCase) ?? false)));
    }

    [Fact]
    public void キーワードのワイルドカードはエスケープされる()
    {
        if (NoDatabase) { return; }
        // % をそのまま LIKE に渡すと全件返ってしまう
        var hits = _repo!.GetLibraries(new LibraryFilter { Keyword = "%" });
        Assert.True(hits.Count < 472);
    }

    [Fact]
    public void 分類で絞り込める()
    {
        if (NoDatabase) { return; }
        var hits = _repo!.GetLibraries(new LibraryFilter { CategoryName = "日本語NLP" });
        Assert.Equal(14, hits.Count);
        Assert.All(hits, l => Assert.Equal("日本語NLP", l.CategoryName));
    }

    [Fact]
    public void Windows留意区分で絞り込める()
    {
        if (NoDatabase) { return; }
        Assert.Equal(17, _repo!.GetLibraries(new LibraryFilter { WindowsNote = WindowsNote.WindowsOnly }).Count);
        Assert.Equal(8, _repo.GetLibraries(new LibraryFilter { WindowsNote = WindowsNote.WslRecommended }).Count);
        Assert.Equal(14, _repo.GetLibraries(new LibraryFilter { WindowsNote = WindowsNote.ExternalDependency }).Count);
    }

    [Fact]
    public void 更新2年以上前で絞り込める()
    {
        if (NoDatabase) { return; }
        var hits = _repo!.GetLibraries(new LibraryFilter { StaleOnly = true });
        Assert.Equal(49, hits.Count);
        Assert.All(hits, l => Assert.True(l.IsStale));
    }

    [Fact]
    public void 対応Pythonで絞り込むとNumPyは3_11から外れる()
    {
        if (NoDatabase) { return; }
        var py311 = _repo!.GetLibraries(new LibraryFilter { PythonSeries = "3.11" });
        var py312 = _repo.GetLibraries(new LibraryFilter { PythonSeries = "3.12" });

        Assert.DoesNotContain(py311, l => l.PackageName == "numpy");
        Assert.Contains(py312, l => l.PackageName == "numpy");
        Assert.True(py311.Count < py312.Count);
    }

    [Fact]
    public void 対応Python3_14は上限ありのものが外れる()
    {
        if (NoDatabase) { return; }
        var py314 = _repo!.GetLibraries(new LibraryFilter { PythonSeries = "3.14" });
        // autogluon は <3.14 なので対象外になる
        Assert.DoesNotContain(py314, l => l.PackageName == "autogluon");
    }

    [Fact]
    public void 分類サマリの合計が全件と一致する()
    {
        if (NoDatabase) { return; }
        var summary = _repo!.GetCategorySummary();
        Assert.Equal(29, summary.Count);
        Assert.Equal(472, summary.Sum(s => s.LibraryCount));
        Assert.Equal(17, summary.Sum(s => s.WinOnlyCount));
        Assert.Equal(49, summary.Sum(s => s.StaleCount));
    }

    [Fact]
    public void 公開年のヒストグラムが取れる()
    {
        if (NoDatabase) { return; }
        var years = _repo!.GetReleaseYearHistogram();
        Assert.NotEmpty(years);
        Assert.Equal(472, years.Sum(y => y.Count));
        Assert.Contains(years, y => y.Year == 2026);
    }

    [Fact]
    public void 対応Python記載のヒストグラムが取れる()
    {
        if (NoDatabase) { return; }
        var specs = _repo!.GetRequiresPythonHistogram();
        Assert.Equal(472, specs.Sum(s => s.Count));
        Assert.Contains(specs, s => s.Spec == ">=3.10");
    }

    [Fact]
    public void ランタイムを取得できる()
    {
        if (NoDatabase) { return; }
        var runtimes = _repo!.GetRuntimes();
        Assert.Equal(7, runtimes.Count);
        Assert.Equal("3.15", runtimes[0].Series);
        Assert.Equal("2026-10-31", runtimes.Single(r => r.Series == "3.10").Eol);
    }

    [Fact]
    public void 出典を取得できる()
    {
        if (NoDatabase) { return; }
        var sources = _repo!.GetSources();
        Assert.Equal(74, sources.Count);
        Assert.All(sources, s => Assert.StartsWith("https://", s.Url, StringComparison.Ordinal));
    }

    [Fact]
    public void 汎用シートを取得できる()
    {
        if (NoDatabase) { return; }
        var sheets = _repo!.GetSheets();
        Assert.Equal(14, sheets.Count);

        var env = sheets.Single(s => s.SheetName == "03_環境変数");
        var data = _repo.GetSheetData(env);
        Assert.Equal(48, data.Rows.Count);
        Assert.Equal(8, data.Headers.Count);
        Assert.All(data.WidthHints, w => Assert.InRange(w, 70, 420));
    }

    [Fact]
    public void シートを絞り込める()
    {
        if (NoDatabase) { return; }
        var env = _repo!.GetSheets().Single(s => s.SheetName == "03_環境変数");
        var hits = _repo.GetSheetData(env, "PYTHONUTF8");
        Assert.NotEmpty(hits.Rows);
        Assert.True(hits.Rows.Count < 48);
        Assert.All(hits.Rows, r => Assert.Contains(r, v => v?.Contains("PYTHONUTF8") == true));
    }

    [Fact]
    public void スターターセットを取得できる()
    {
        if (NoDatabase) { return; }
        var sets = _repo!.GetStarterSets();
        Assert.Equal(8, sets.Count);
        Assert.All(sets, s => Assert.NotEmpty(s.Items));

        var c = sets.Single(s => s.SetCode == "C");
        Assert.Contains(c.Items, i => i.PackageName == "fastapi[standard]");
        Assert.Contains(c.Items, i => i.IsDev && i.PackageName == "pytest");
    }

    [Fact]
    public void スターターセットからコマンドを組み立てられる()
    {
        if (NoDatabase) { return; }
        var set = _repo!.GetStarterSets().Single(s => s.SetCode == "A");
        var text = CommandBuilder.Build(set, CommandBuilder.Tool.Uv, "3.14");
        Assert.Contains("uv add pandas pyarrow duckdb", text);
    }

    [Fact]
    public void 取込ログが残っている()
    {
        if (NoDatabase) { return; }
        var logs = _repo!.GetImportLogs();
        Assert.NotEmpty(logs);
        Assert.Contains(logs, l => l.Result == "成功");
    }

    [Fact]
    public void 版数チェックの保存と反映ができる()
    {
        if (NoDatabase) { return; }

        var before = _repo!.GetLibraries().Single(l => l.PackageName == "pip");
        var runId = Guid.NewGuid();
        _repo.SaveVersionChecks(runId,
        [
            new VersionCheckResult
            {
                PackageName = "pip",
                OldVersion = before.LatestVersion,
                NewVersion = before.LatestVersion,
                StatusName = CheckStatus.Same,
            },
        ]);

        var after = _repo.GetLibraries().Single(l => l.PackageName == "pip");
        Assert.Equal(CheckStatus.Same, after.CheckStatus);
        Assert.Equal("一致", after.VersionDiff);
        Assert.NotNull(after.CheckedAt);

        var runs = _repo.GetVersionCheckRuns();
        Assert.Contains(runs, r => r.RunId == runId);
    }

    [Fact]
    public void 差異ありで絞り込める()
    {
        if (NoDatabase) { return; }

        var runId = Guid.NewGuid();
        _repo!.SaveVersionChecks(runId,
        [
            new VersionCheckResult
            {
                PackageName = "uv",
                OldVersion = "0.12.17",
                NewVersion = "99.0.0",
                StatusName = CheckStatus.Updated,
            },
        ]);

        var diff = _repo.GetLibraries(new LibraryFilter { DiffOnly = true });
        Assert.Contains(diff, l => l.PackageName == "uv");

        // 後片付け：元の値に戻す
        _repo.SaveVersionChecks(Guid.NewGuid(),
        [
            new VersionCheckResult
            {
                PackageName = "uv",
                OldVersion = "0.12.17",
                NewVersion = "0.12.17",
                StatusName = CheckStatus.Same,
            },
        ]);
    }

    [Fact]
    public void 出典の疎通結果を保存できる()
    {
        if (NoDatabase) { return; }
        var first = _repo!.GetSources()[0];
        _repo.UpdateSourceStatus(first.SourceId, 200);

        var after = _repo.GetSources().Single(s => s.SourceId == first.SourceId);
        Assert.Equal(200, after.LastStatus);
        Assert.NotNull(after.LastChecked);
    }
}
