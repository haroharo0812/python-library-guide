using PyLibGuide.Core.Import;
using PyLibGuide.Core.Models;

namespace PyLibGuide.Tests;

public class ImporterTests
{
    private static ParameterSheetImporter.ParsedWorkbook Parse()
    {
        using var wb = XlsxWorkbook.Open(TestPaths.ParameterSheet!);
        // DB を使わず解析だけ行う
        var importer = new ParameterSheetImporter(new Core.Data.SqlConnectionFactory("Server=(unused);"));
        return importer.ParseAll(wb);
    }

    [Fact]
    public void 解析結果の件数が原典どおり()
    {
        var p = Parse();
        Assert.Equal(472, p.Libraries.Count);
        Assert.Equal(29, p.Categories.Count);
        Assert.Equal(7, p.Runtimes.Count);
        Assert.Equal(74, p.Sources.Count);
        Assert.Equal(14, p.Sheets.Count);   // 00_表紙 を除く
    }

    [Fact]
    public void Windows留意区分の内訳が報告書どおり()
    {
        var p = Parse();
        Assert.Equal(17, p.Libraries.Count(l => l.WindowsNote == WindowsNote.WindowsOnly));
        Assert.Equal(8, p.Libraries.Count(l => l.WindowsNote == WindowsNote.WslRecommended));
        Assert.Equal(14, p.Libraries.Count(l => l.WindowsNote == WindowsNote.ExternalDependency));
        Assert.Equal(49, p.Libraries.Count(l => l.IsStale));
    }

    [Fact]
    public void パッケージ名は重複しない()
    {
        var p = Parse();
        var dup = p.Libraries.GroupBy(l => l.PackageName, StringComparer.OrdinalIgnoreCase)
                             .Where(g => g.Count() > 1)
                             .Select(g => g.Key)
                             .ToList();
        Assert.Empty(dup);
    }

    [Fact]
    public void 代表的な行が正しく解析される()
    {
        var p = Parse();

        var numpy = p.Libraries.Single(l => l.PackageName == "numpy");
        Assert.Equal("2.5.3", numpy.LatestVersion);
        Assert.Equal(new DateOnly(2026, 9, 6), numpy.ReleasedOn);
        Assert.Equal(">=3.12", numpy.RequiresPython);
        Assert.Equal("データ処理・DataFrame", numpy.CategoryName);
        Assert.False(numpy.IsStale);

        var pywin32 = p.Libraries.Single(l => l.PackageName == "pywin32");
        Assert.Equal(WindowsNote.WindowsOnly, pywin32.WindowsNote);

        var tf = p.Libraries.Single(l => l.PackageName == "tensorflow");
        Assert.Equal(WindowsNote.WslRecommended, tf.WindowsNote);
    }

    [Fact]
    public void 公開日が全件解析できている()
    {
        var p = Parse();
        Assert.All(p.Libraries, l => Assert.NotNull(l.ReleasedOn));
    }

    [Fact]
    public void ランタイムが系列順に並ぶ()
    {
        var p = Parse();
        Assert.Equal("3.15", p.Runtimes[0].Series);
        Assert.Equal("3.14", p.Runtimes[1].Series);
        Assert.Equal("3.9", p.Runtimes[^1].Series);
        Assert.Equal("2030-10-31", p.Runtimes[1].Eol);
    }

    [Fact]
    public void 出典のURLがすべてhttpで始まる()
    {
        var p = Parse();
        Assert.All(p.Sources, s => Assert.StartsWith("http", s.Url, StringComparison.Ordinal));
        Assert.Equal(74, p.Sources.Select(s => s.Url).Distinct().Count());
    }

    [Fact]
    public void 表紙から文書情報を取り出せる()
    {
        var p = Parse();
        Assert.Equal("PY-SRV-2026-001", p.Cover["文書番号"]);
        Assert.Equal("第 1.0 版", p.Cover["版数"]);
        Assert.Contains("Windows 11", p.Cover["対象環境"]);
    }

    [Fact]
    public void 汎用シートの列と行が取れている()
    {
        var p = Parse();
        var env = p.Sheets.Single(s => s.Name == "03_環境変数");
        Assert.Equal(48, env.RowCount);
        Assert.Equal(8, env.Headers.Count);
        Assert.Equal("環境変数", env.Headers[1]);
        Assert.Contains(env.Cells, c => c.Value == "PYTHONUTF8");
    }

    [Theory]
    [InlineData("2026-08-04", 2026, 8, 4)]
    [InlineData("2020-01-01", 2020, 1, 1)]
    public void ParseDate_日付を解釈する(string text, int y, int m, int d)
    {
        Assert.Equal(new DateOnly(y, m, d), ParameterSheetImporter.ParseDate(text));
    }

    [Theory]
    [InlineData("—")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("不明")]
    public void ParseDate_解釈できない場合はnull(string? text)
    {
        Assert.Null(ParameterSheetImporter.ParseDate(text));
    }

    [Theory]
    [InlineData("2026年9月20日", 2026, 9, 20)]
    [InlineData("2026年12月1日", 2026, 12, 1)]
    public void ParseJpDate_和暦表記でない日本語日付を解釈する(string text, int y, int m, int d)
    {
        Assert.Equal(new DateTime(y, m, d), ParameterSheetImporter.ParseJpDate(text));
    }

    [Fact]
    public void ParseJpDate_解釈できない場合は調査基準日を返す()
    {
        Assert.Equal(new DateTime(2026, 9, 19), ParameterSheetImporter.ParseJpDate("不明"));
    }

    [Theory]
    [InlineData("12345", 3, "123")]
    [InlineData("  abc  ", 10, "abc")]
    [InlineData(null, 5, null)]
    public void Truncate_長さを丸める(string? input, int max, string? expected)
    {
        Assert.Equal(expected, ParameterSheetImporter.Truncate(input, max));
    }

    [Fact]
    public void EstimateWidth_内容の長さから幅を決める()
    {
        var sheet = new ParameterSheetImporter.ParsedSheet
        {
            Name = "t",
            Headers = ["短", "説明"],
            Cells =
            {
                (1, 1, "あ"),
                (1, 2, new string('x', 100)),
            },
        };

        // 下限 70px、上限 420px に収める
        Assert.Equal(70, ParameterSheetImporter.EstimateWidth(sheet, 0));
        Assert.Equal(420, ParameterSheetImporter.EstimateWidth(sheet, 1));
    }
}
