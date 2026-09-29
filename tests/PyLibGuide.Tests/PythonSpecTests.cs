using PyLibGuide.Core.Services;

namespace PyLibGuide.Tests;

public class PythonSpecTests
{
    [Theory]
    // 下限のみ
    [InlineData(">=3.10", "3.10", true)]
    [InlineData(">=3.10", "3.9", false)]
    [InlineData(">=3.12", "3.11", false)]
    [InlineData(">=3.12", "3.12", true)]
    [InlineData(">=3.12", "3.14", true)]
    // 桁数が違う下限
    [InlineData(">=3.10.0", "3.10", true)]
    [InlineData(">=3.10.1", "3.10", false)]
    // 上限つき（実測データにある形）
    [InlineData("<3.14,>=3.10", "3.13", true)]
    [InlineData("<3.14,>=3.10", "3.14", false)]
    [InlineData("<4.0,>=3.10", "3.15", true)]
    [InlineData("<3.13,>=3.9", "3.13", false)]
    // 除外つき（python-dateutil 等）
    [InlineData("!=3.0.*,!=3.1.*,!=3.2.*,>=2.7", "3.11", true)]
    [InlineData("!=3.0.*,!=3.1.*,!=3.2.*,>=2.7", "3.1", false)]
    // 空・未指定は制限なし
    [InlineData(null, "3.9", true)]
    [InlineData("", "3.9", true)]
    [InlineData("   ", "3.9", true)]
    public void Allows_判定する(string? spec, string series, bool expected)
    {
        Assert.Equal(expected, PythonSpec.Allows(spec, series));
    }

    [Fact]
    public void Allows_解釈できない節は無視する()
    {
        // 想定外の書式が混ざっても、解釈できる節だけで判断する
        Assert.True(PythonSpec.Allows(">=3.10, ~~broken~~", "3.12"));
    }

    [Theory]
    [InlineData("3.14", "3.14", 0)]
    [InlineData("3.14.1", "3.14", 1)]
    [InlineData("1.7.0", "1.9.0", -1)]
    [InlineData("26.2.1", "26.10.0", -1)]
    [InlineData("2026.9.10", "2026.8.1", 1)]
    public void CompareVersions_大小を返す(string a, string b, int expectedSign)
    {
        Assert.Equal(expectedSign, Math.Sign(PythonSpec.CompareVersions(a, b)));
    }

    [Fact]
    public void CompareVersions_数値にできない版数も落ちない()
    {
        // 実測データには 20250625 のような日付版や 2.99 のような版がある
        Assert.Equal(0, Math.Sign(PythonSpec.CompareVersions("20250625", "20250625")));
        Assert.True(PythonSpec.CompareVersions("2.99", "2.9") > 0);
    }

    [Theory]
    [InlineData("3.14.7", new[] { 3, 14, 7 })]
    [InlineData("1.0", new[] { 1, 0 })]
    [InlineData("0.12.17", new[] { 0, 12, 17 })]
    [InlineData("5.0.0.93", new[] { 5, 0, 0, 93 })]
    public void TryParseVersion_数字列に分解する(string text, int[] expected)
    {
        Assert.True(PythonSpec.TryParseVersion(text, out var parts));
        Assert.Equal(expected, parts);
    }

    [Fact]
    public void TryParseVersion_数字が無ければ失敗する()
    {
        Assert.False(PythonSpec.TryParseVersion("abc", out _));
        Assert.False(PythonSpec.TryParseVersion("", out _));
    }

    [Fact]
    public void Compare_桁数が違っても0埋めで比較する()
    {
        Assert.Equal(0, PythonSpec.Compare([3, 14], [3, 14, 0]));
        Assert.True(PythonSpec.Compare([3, 14, 1], [3, 14]) > 0);
    }
}
