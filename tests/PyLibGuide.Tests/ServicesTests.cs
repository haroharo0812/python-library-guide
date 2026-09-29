using System.Text;
using System.Text.Json;
using PyLibGuide.App.Tabs;
using PyLibGuide.Core;
using PyLibGuide.Core.Data;
using PyLibGuide.Core.Import;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.PyPi;
using PyLibGuide.Core.Services;

namespace PyLibGuide.Tests;

public class CommandBuilderTests
{
    private static StarterSet SampleSet()
    {
        var set = new StarterSet { SetCode = "C", Purpose = "Web API サーバ" };
        set.Items.Add(new StarterItem { ItemNo = 1, PackageName = "fastapi[standard]" });
        set.Items.Add(new StarterItem { ItemNo = 2, PackageName = "sqlalchemy" });
        set.Items.Add(new StarterItem { ItemNo = 3, PackageName = "pytest", IsDev = true });
        set.Items.Add(new StarterItem { ItemNo = 4, PackageName = "(別途作業)", ExtraNote = "playwright install chromium" });
        return set;
    }

    [Fact]
    public void Uv_プロジェクト作成から導入まで出力する()
    {
        var text = CommandBuilder.Build(SampleSet(), CommandBuilder.Tool.Uv, "3.14");

        Assert.Contains("uv init myapp", text);
        Assert.Contains("uv python pin 3.14", text);
        Assert.Contains("uv add \"fastapi[standard]\" sqlalchemy", text);
        Assert.Contains("uv add --dev pytest", text);
        // 別途作業はコメントとして末尾に出す
        Assert.Contains("# playwright install chromium", text);
    }

    [Fact]
    public void Pip_venv作成から導入まで出力する()
    {
        var text = CommandBuilder.Build(SampleSet(), CommandBuilder.Tool.Pip, "3.13");

        Assert.Contains("py -3.13 -m venv .venv", text);
        Assert.Contains(@".\.venv\Scripts\Activate.ps1", text);
        Assert.Contains("pip install \"fastapi[standard]\" sqlalchemy", text);
        Assert.Contains("pip install pytest", text);
    }

    [Fact]
    public void Requirements_1行1パッケージで出力する()
    {
        var text = CommandBuilder.Build(SampleSet(), CommandBuilder.Tool.Requirements);
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();

        Assert.Contains("fastapi[standard]", lines);
        Assert.Contains("sqlalchemy", lines);
        Assert.Contains("# --- 開発用 ---", lines);
        Assert.Contains("pytest", lines);
        // requirements には引用符を付けない
        Assert.DoesNotContain("\"", text);
    }

    [Fact]
    public void Nullのセットは例外()
    {
        Assert.Throws<ArgumentNullException>(() => CommandBuilder.Build(null!, CommandBuilder.Tool.Uv));
    }
}

public class CsvExporterTests
{
    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("a\nb", "\"a\nb\"")]
    [InlineData(null, "")]
    public void Escape_必要なときだけ引用符で囲む(string? input, string expected)
    {
        Assert.Equal(expected, CsvExporter.Escape(input));
    }

    [Fact]
    public void ToCsvText_見出しと行を並べる()
    {
        var text = CsvExporter.ToCsvText(
            ["名前", "版数"],
            [["pip", "26.2.1"], ["uv", "0.12.17"]]);

        var lines = text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("名前,版数", lines[0]);
        Assert.Equal("pip,26.2.1", lines[1]);
        Assert.Equal("uv,0.12.17", lines[2]);
    }

    [Fact]
    public void Write_ExcelのためにBOM付きUTF8で書く()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pylib_test_{Guid.NewGuid():N}.csv");
        try
        {
            CsvExporter.Write(path, ["分類"], [["データ処理・DataFrame"]]);
            var bytes = File.ReadAllBytes(path);
            Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3));
            Assert.Contains("データ処理", File.ReadAllText(path, Encoding.UTF8));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class PyPiClientTests
{
    private const string Sample = """
        {
          "info": {
            "name": "anthropic",
            "version": "1.9.0",
            "requires_python": ">=3.10",
            "license_expression": "MIT"
          },
          "releases": {
            "1.9.0": [ { "upload_time_iso_8601": "2026-09-25T04:05:06.000000Z" } ]
          }
        }
        """;

    [Fact]
    public void Parse_版数と公開日を取り出す()
    {
        using var doc = JsonDocument.Parse(Sample);
        var info = PyPiClient.Parse(doc, "anthropic");

        Assert.NotNull(info);
        Assert.Equal("anthropic", info!.Name);
        Assert.Equal("1.9.0", info.Version);
        Assert.Equal(new DateOnly(2026, 9, 25), info.Released);
        Assert.Equal(">=3.10", info.RequiresPython);
        Assert.Equal("MIT", info.License);
    }

    [Fact]
    public void Parse_infoが無ければnull()
    {
        using var doc = JsonDocument.Parse("""{"releases":{}}""");
        Assert.Null(PyPiClient.Parse(doc, "x"));
    }

    [Fact]
    public void Parse_公開日が無くても版数は取れる()
    {
        using var doc = JsonDocument.Parse("""{"info":{"name":"x","version":"1.0"}}""");
        var info = PyPiClient.Parse(doc, "x");
        Assert.Equal("1.0", info!.Version);
        Assert.Null(info.Released);
    }
}

public class LinkCheckerTests
{
    [Theory]
    [InlineData(200, true)]
    [InlineData(301, true)]
    [InlineData(399, true)]
    [InlineData(404, false)]
    [InlineData(500, false)]
    [InlineData(null, false)]
    public void IsSuccess_2xxと3xxを成功とみなす(int? status, bool expected)
    {
        Assert.Equal(expected, LinkChecker.IsSuccess(status));
    }
}

public class AppSettingsTests
{
    [Fact]
    public void FindUpwards_上位ディレクトリからファイルを探す()
    {
        var found = AppSettings.FindUpwards(AppContext.BaseDirectory, AppSettings.DefaultSheetFileName);
        Assert.NotNull(found);
        Assert.True(File.Exists(found));
    }

    [Fact]
    public void FindUpwards_見つからなければnull()
    {
        Assert.Null(AppSettings.FindUpwards(AppContext.BaseDirectory, "存在しないはずのファイル_zzz.dat"));
    }

    [Fact]
    public void BaseDate_設定値を日付として読む()
    {
        Assert.Equal(new DateOnly(2026, 9, 19), new AppSettings { SurveyBaseDate = "2026-09-19" }.BaseDate);
        // 壊れていても既定へ落とす
        Assert.Equal(new DateOnly(2026, 9, 19), new AppSettings { SurveyBaseDate = "xxx" }.BaseDate);
    }

    [Fact]
    public void 既定の接続文字列にタイムアウトを指定している()
    {
        // SQL Express はログイン応答が遅いことがあるため既定 15 秒では足りない
        Assert.Contains("Connect Timeout=", new AppSettings().ConnectionString);
    }
}

public class SurveyServicesTests
{
    [Fact]
    public void SplitBatches_GO行で分割する()
    {
        var script = "SELECT 1\nGO\nSELECT 2\nGO\nSELECT 3\n";
        var batches = SurveyServices.SplitBatches(script)
                                    .Select(b => b.Trim())
                                    .Where(b => b.Length > 0)
                                    .ToList();
        Assert.Equal(3, batches.Count);
        Assert.Equal("SELECT 1", batches[0]);
        Assert.Equal("SELECT 3", batches[2]);
    }

    [Fact]
    public void SplitBatches_小文字のgoも区切りとして扱う()
    {
        var batches = SurveyServices.SplitBatches("SELECT 1\ngo\nSELECT 2")
                                    .Select(b => b.Trim())
                                    .Where(b => b.Length > 0)
                                    .ToList();
        Assert.Equal(2, batches.Count);
    }

    [Fact]
    public void EnsureDatabase_スキーマが無ければ例外()
    {
        var services = new SurveyServices(new AppSettings());
        Assert.Throws<FileNotFoundException>(() => services.EnsureDatabase(@"C:\存在しない\01_schema.sql"));
    }
}

public class StarterSetSeedTests
{
    [Fact]
    public void 用途は8種類が定義されている()
    {
        Assert.Equal(8, StarterSetSeed.Sets.Length);
        Assert.Equal(["A", "B", "C", "D", "E", "F", "G", "H"],
                     StarterSetSeed.Sets.Select(s => s.Code));
    }

    [Fact]
    public void すべてのセットに実行時パッケージがある()
    {
        Assert.All(StarterSetSeed.Sets, s => Assert.NotEmpty(s.Runtime));
    }

    [Fact]
    public void パッケージ名はセット内で重複しない()
    {
        foreach (var s in StarterSetSeed.Sets)
        {
            var all = s.Runtime.Concat(s.Dev).ToList();
            Assert.Equal(all.Count, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    [Fact]
    public void 収録ライブラリは一覧に存在する()
    {
        // 「(別途作業)」以外は 472 件の一覧に含まれていること
        using var wb = XlsxWorkbook.Open(TestPaths.ParameterSheet!);
        var importer = new ParameterSheetImporter(new SqlConnectionFactory("Server=(unused);"));
        var known = importer.ParseAll(wb).Libraries
            .Select(l => l.PackageName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = new List<string>();
        foreach (var s in StarterSetSeed.Sets)
        {
            foreach (var pkg in s.Runtime.Concat(s.Dev))
            {
                var baseName = pkg.Split('[')[0];
                if (!known.Contains(baseName)) { missing.Add($"{s.Code}:{pkg}"); }
            }
        }
        Assert.Empty(missing);
    }
}

public class EolTimelineTests
{
    [Theory]
    [InlineData("2030-10-31", 2030, 10, 31)]
    [InlineData("2031-10 頃", 2031, 10, 31)]
    [InlineData("2026-10-01 予定", 2026, 10, 1)]
    [InlineData("2028-10 頃", 2028, 10, 31)]
    public void ParseLooseDate_付記があっても日付を取り出す(string text, int y, int m, int d)
    {
        Assert.Equal(new DateOnly(y, m, d), EolTimeline.ParseLooseDate(text));
    }

    [Theory]
    [InlineData("済")]
    [InlineData("非対応")]
    [InlineData("")]
    [InlineData(null)]
    public void ParseLooseDate_日付でなければnull(string? text)
    {
        Assert.Null(EolTimeline.ParseLooseDate(text));
    }

    [Fact]
    public void DaysUntil_基準日からの日数を返す()
    {
        var baseDate = new DateOnly(2026, 9, 19);
        Assert.Equal(42, EolTimeline.DaysUntil("2026-10-31", baseDate));
        Assert.True(EolTimeline.DaysUntil("2025-10-31", baseDate) < 0);
        Assert.Null(EolTimeline.DaysUntil("済", baseDate));
    }
}
