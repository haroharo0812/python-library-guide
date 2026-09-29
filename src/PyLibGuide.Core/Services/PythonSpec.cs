using System.Globalization;

namespace PyLibGuide.Core.Services;

/// <summary>
/// PyPI の requires_python（PEP 440 のバージョン指定子）を判定する。
/// 「この指定子は Python 3.11 を許すか」を調べるのが目的で、
/// 本アプリが扱う範囲（比較演算子と末尾ワイルドカード）だけを解釈する。
/// </summary>
public static class PythonSpec
{
    /// <summary>spec が series（"3.11" など）を許すか。spec が空なら「制限なし」として true。</summary>
    public static bool Allows(string? spec, string series)
    {
        if (string.IsNullOrWhiteSpace(spec)) { return true; }
        if (!TryParseVersion(series, out var target)) { return false; }

        foreach (var raw in spec.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var clause = raw.Trim();
            if (clause.Length == 0) { continue; }
            if (!EvaluateClause(clause, target)) { return false; }
        }
        return true;
    }

    private static bool EvaluateClause(string clause, int[] target)
    {
        var (op, versionText) = SplitOperator(clause);
        var isWildcard = versionText.EndsWith(".*", StringComparison.Ordinal);
        if (isWildcard) { versionText = versionText[..^2]; }

        if (!TryParseVersion(versionText, out var bound)) { return true; }  // 解釈できない節は無視する

        // ワイルドカードは「指定した桁までの一致」で判断する
        if (isWildcard)
        {
            var same = PrefixEquals(target, bound);
            return op switch
            {
                "==" => same,
                "!=" => !same,
                _ => Compare(target, bound) is var c && ApplyOperator(op, c),
            };
        }

        return ApplyOperator(op, Compare(target, bound));
    }

    private static bool ApplyOperator(string op, int cmp) => op switch
    {
        ">=" => cmp >= 0,
        "<=" => cmp <= 0,
        ">" => cmp > 0,
        "<" => cmp < 0,
        "==" => cmp == 0,
        "!=" => cmp != 0,
        // ~=3.10 は「3.10 以上かつ 3.x 系の範囲内」だが、系列判定では下限だけで十分
        "~=" => cmp >= 0,
        _ => true,
    };

    private static (string Op, string Version) SplitOperator(string clause)
    {
        foreach (var op in new[] { ">=", "<=", "==", "!=", "~=", ">", "<" })
        {
            if (clause.StartsWith(op, StringComparison.Ordinal))
            {
                return (op, clause[op.Length..].Trim());
            }
        }
        return ("==", clause.Trim());
    }

    /// <summary>"3.14.7" → [3,14,7]。数値以外が混ざる要素はそこで打ち切る。</summary>
    internal static bool TryParseVersion(string text, out int[] parts)
    {
        parts = [];
        var t = text.Trim();
        if (t.Length == 0) { return false; }

        var list = new List<int>();
        foreach (var seg in t.Split('.'))
        {
            var digits = new string([.. seg.TakeWhile(char.IsDigit)]);
            if (digits.Length == 0) { break; }
            list.Add(int.Parse(digits, CultureInfo.InvariantCulture));
        }
        if (list.Count == 0) { return false; }
        parts = [.. list];
        return true;
    }

    /// <summary>桁数を揃えて比較する。</summary>
    internal static int Compare(int[] a, int[] b)
    {
        var n = Math.Max(a.Length, b.Length);
        for (var i = 0; i < n; i++)
        {
            var x = i < a.Length ? a[i] : 0;
            var y = i < b.Length ? b[i] : 0;
            if (x != y) { return x.CompareTo(y); }
        }
        return 0;
    }

    /// <summary>bound の桁数ぶんだけ一致しているか（ワイルドカード判定用）。</summary>
    private static bool PrefixEquals(int[] target, int[] bound)
    {
        for (var i = 0; i < bound.Length; i++)
        {
            var x = i < target.Length ? target[i] : 0;
            if (x != bound[i]) { return false; }
        }
        return true;
    }

    /// <summary>a と b を版数として比べる。表示用の「新しい/古い」判定に使う。</summary>
    public static int CompareVersions(string? a, string? b)
    {
        var okA = TryParseVersion(a ?? "", out var pa);
        var okB = TryParseVersion(b ?? "", out var pb);
        if (!okA && !okB) { return string.CompareOrdinal(a, b); }
        if (!okA) { return -1; }
        if (!okB) { return 1; }
        return Compare(pa, pb);
    }
}
