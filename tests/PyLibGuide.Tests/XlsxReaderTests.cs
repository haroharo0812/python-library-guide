using PyLibGuide.Core.Import;

namespace PyLibGuide.Tests;

public class XlsxReaderTests
{
    [Theory]
    [InlineData("A1", 0)]
    [InlineData("B12", 1)]
    [InlineData("Z3", 25)]
    [InlineData("AA1", 26)]
    [InlineData("AB100", 27)]
    [InlineData(null, -1)]
    [InlineData("", -1)]
    public void ColumnIndexOf_列番号に変換する(string? cellRef, int expected)
    {
        Assert.Equal(expected, XlsxWorkbook.ColumnIndexOf(cellRef));
    }

    [Fact]
    public void Open_存在しないファイルは例外()
    {
        Assert.Throws<FileNotFoundException>(() => XlsxWorkbook.Open(@"C:\存在しない\file.xlsx"));
    }

    [Fact]
    public void パラメータシートがリポジトリに存在する()
    {
        // 成果物そのものなので、見つからなければ構成の不備として落とす
        Assert.NotNull(TestPaths.ParameterSheet);
        Assert.True(File.Exists(TestPaths.ParameterSheet));
    }

    [Fact]
    public void 実物のパラメータシートを読める()
    {
        using var wb = XlsxWorkbook.Open(TestPaths.ParameterSheet!);
        Assert.Equal(15, wb.SheetNames.Count);
        Assert.Contains("00_表紙", wb.SheetNames);
        Assert.Contains("10_ライブラリ一覧", wb.SheetNames);
        Assert.Contains("14_出典一覧", wb.SheetNames);
    }

    [Fact]
    public void ライブラリ一覧シートの中身が想定どおり()
    {
        using var wb = XlsxWorkbook.Open(TestPaths.ParameterSheet!);
        var rows = wb.ReadSheet("10_ライブラリ一覧");

        // 1 行目=表題 2 行目=注記 3 行目=見出し 4 行目以降=データ
        Assert.Equal("ライブラリ一覧（472 件）", rows[0][0]);
        Assert.Equal("No", rows[2][0]);
        Assert.Equal("パッケージ名", rows[2][1]);
        Assert.Equal("用途・特徴", rows[2][9]);

        var data = rows.Skip(3).Where(r => r.Length > 1 && !string.IsNullOrWhiteSpace(r[1])).ToList();
        Assert.Equal(472, data.Count);

        Assert.Equal("pip", data[0][1]);
        Assert.Equal("26.2.1", data[0][3]);
    }

    [Fact]
    public void 各シートの行数が原典どおり()
    {
        using var wb = XlsxWorkbook.Open(TestPaths.ParameterSheet!);
        var expected = new Dictionary<string, int>
        {
            ["01_凡例"] = 10,
            ["02_Pythonランタイム"] = 7,
            ["03_環境変数"] = 48,
            ["04_起動オプション"] = 30,
            ["05_InstallManager設定"] = 25,
            ["06_pip設定"] = 26,
            ["07_uv設定"] = 28,
            ["08_プロジェクト設定"] = 21,
            ["09_Windows設定"] = 19,
            ["10_ライブラリ一覧"] = 472,
            ["11_主要ライブラリ設定"] = 54,
            ["12_外部依存ソフトウェア"] = 22,
            ["13_GPU"] = 19,
            ["14_出典一覧"] = 74,
        };

        foreach (var (sheet, count) in expected)
        {
            var rows = wb.ReadSheet(sheet);
            var data = rows.Skip(3).Count(r => r.Any(v => !string.IsNullOrWhiteSpace(v)));
            Assert.Equal(count, data);
        }
    }

    [Fact]
    public void 存在しないシート名は例外()
    {
        using var wb = XlsxWorkbook.Open(TestPaths.ParameterSheet!);
        Assert.Throws<KeyNotFoundException>(() => wb.ReadSheet("存在しないシート"));
    }

    [Fact]
    public void Excelで開いたままでも読める()
    {
        // 共有読み取りで開くため、他プロセスが掴んでいても失敗しない
        using var holder = new FileStream(TestPaths.ParameterSheet!, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var wb = XlsxWorkbook.Open(TestPaths.ParameterSheet!);
        Assert.NotEmpty(wb.SheetNames);
    }
}
