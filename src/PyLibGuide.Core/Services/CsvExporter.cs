using System.Text;

namespace PyLibGuide.Core.Services;

/// <summary>
/// CSV 書き出し。Excel で開く前提のため既定は UTF-8 BOM 付き。
/// （Excel は BOM 無し UTF-8 を cp932 と誤読するため）
/// </summary>
public static class CsvExporter
{
    public static void Write(string path, IEnumerable<string> headers, IEnumerable<IEnumerable<string?>> rows,
                             Encoding? encoding = null)
    {
        var enc = encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        using var writer = new StreamWriter(path, false, enc);
        writer.WriteLine(string.Join(',', headers.Select(Escape)));
        foreach (var row in rows)
        {
            writer.WriteLine(string.Join(',', row.Select(Escape)));
        }
    }

    public static string ToCsvText(IEnumerable<string> headers, IEnumerable<IEnumerable<string?>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', headers.Select(Escape)));
        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(',', row.Select(Escape)));
        }
        return sb.ToString();
    }

    internal static string Escape(string? value)
    {
        var v = value ?? string.Empty;
        // 改行・カンマ・引用符を含む場合は引用符で囲み、内部の引用符は二重にする
        if (v.IndexOfAny([',', '"', '\r', '\n']) >= 0)
        {
            return '"' + v.Replace("\"", "\"\"") + '"';
        }
        return v;
    }
}
