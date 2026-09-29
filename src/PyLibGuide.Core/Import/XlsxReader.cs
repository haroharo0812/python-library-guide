using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace PyLibGuide.Core.Import;

/// <summary>
/// .xlsx を外部ライブラリなしで読むための最小実装。
/// 本アプリが読むのは自前で生成したパラメータシートだけなので、
/// 共有文字列・インライン文字列・数値・真偽値・日付シリアル値のみを扱う。
/// </summary>
public sealed class XlsxWorkbook : IDisposable
{
    private const string NsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string NsRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string NsPkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

    private readonly ZipArchive _zip;
    private readonly string[] _sharedStrings;
    private readonly Dictionary<string, string> _sheetPaths = new(StringComparer.Ordinal);
    private readonly List<string> _sheetNames = [];

    public IReadOnlyList<string> SheetNames => _sheetNames;

    private XlsxWorkbook(ZipArchive zip)
    {
        _zip = zip;
        _sharedStrings = LoadSharedStrings(zip);
        LoadSheetIndex(zip);
    }

    public static XlsxWorkbook Open(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"パラメータシートが見つかりません: {path}", path);
        }
        // 読み取り専用で開く（Excel で開いたままでも読めるように共有指定）
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        try
        {
            return new XlsxWorkbook(new ZipArchive(stream, ZipArchiveMode.Read));
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static string[] LoadSharedStrings(ZipArchive zip)
    {
        var entry = zip.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return [];
        }

        using var s = entry.Open();
        var doc = XDocument.Load(s);
        XNamespace ns = NsMain;
        var list = new List<string>();
        foreach (var si in doc.Root!.Elements(ns + "si"))
        {
            // <si><t>…</t></si> と <si><r><t>…</t></r>…</si> の両方に対応する
            var text = string.Concat(si.Descendants(ns + "t")
                                       .Where(t => t.Parent?.Name.LocalName != "rPh")
                                       .Select(t => t.Value));
            list.Add(text);
        }
        return [.. list];
    }

    private void LoadSheetIndex(ZipArchive zip)
    {
        var wbEntry = zip.GetEntry("xl/workbook.xml")
            ?? throw new InvalidDataException("xl/workbook.xml が見つかりません。xlsx ではない可能性があります。");

        XNamespace ns = NsMain;
        XNamespace r = NsRel;
        XDocument wb;
        using (var s = wbEntry.Open()) { wb = XDocument.Load(s); }

        // 関係定義（rId → シートのパス）
        var rels = new Dictionary<string, string>(StringComparer.Ordinal);
        var relEntry = zip.GetEntry("xl/_rels/workbook.xml.rels");
        if (relEntry is not null)
        {
            XNamespace pr = NsPkgRel;
            using var s = relEntry.Open();
            foreach (var e in XDocument.Load(s).Root!.Elements(pr + "Relationship"))
            {
                var id = (string?)e.Attribute("Id");
                var target = (string?)e.Attribute("Target");
                if (id is null || target is null) { continue; }
                rels[id] = target.StartsWith("/", StringComparison.Ordinal)
                    ? target.TrimStart('/')
                    : "xl/" + target.Replace("../", string.Empty);
            }
        }

        foreach (var sheet in wb.Root!.Element(ns + "sheets")?.Elements(ns + "sheet") ?? [])
        {
            var name = (string?)sheet.Attribute("name");
            var rid = (string?)sheet.Attribute(r + "id");
            if (name is null || rid is null || !rels.TryGetValue(rid, out var path)) { continue; }
            _sheetNames.Add(name);
            _sheetPaths[name] = path;
        }
    }

    /// <summary>指定シートを行×列の文字列表として読む。空行は詰めずに保持する。</summary>
    public List<string?[]> ReadSheet(string sheetName)
    {
        if (!_sheetPaths.TryGetValue(sheetName, out var path))
        {
            throw new KeyNotFoundException($"シートがありません: {sheetName}");
        }
        var entry = _zip.GetEntry(path)
            ?? throw new InvalidDataException($"シート本体が見つかりません: {path}");

        var rows = new List<List<string?>>();
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { IgnoreWhitespace = true });

        List<string?>? current = null;
        var rowIndex = 0;
        string? cellRef = null;
        string? cellType = null;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                switch (reader.LocalName)
                {
                    case "row":
                        {
                            var rAttr = reader.GetAttribute("r");
                            var declared = rAttr is not null && int.TryParse(rAttr, out var rv) ? rv : rowIndex + 1;
                            // 欠番行を空行で埋める（行番号をずらさない）
                            while (rows.Count < declared - 1) { rows.Add([]); }
                            current = [];
                            rows.Add(current);
                            rowIndex = declared;
                            break;
                        }
                    case "c":
                        cellRef = reader.GetAttribute("r");
                        cellType = reader.GetAttribute("t");
                        break;
                    case "v":
                    case "t":
                        {
                            if (current is null) { break; }
                            var raw = reader.ReadElementContentAsString();
                            var value = Decode(raw, cellType);
                            var col = ColumnIndexOf(cellRef);
                            if (col >= 0)
                            {
                                while (current.Count < col) { current.Add(null); }
                                if (current.Count == col) { current.Add(value); }
                                else { current[col] = string.Concat(current[col], value); }
                            }
                            else
                            {
                                current.Add(value);
                            }
                            break;
                        }
                }
            }
        }

        return [.. rows.Select(r => r.ToArray())];
    }

    private string Decode(string raw, string? type) => type switch
    {
        "s" when int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)
                 && i >= 0 && i < _sharedStrings.Length => _sharedStrings[i],
        "b" => raw == "1" ? "TRUE" : "FALSE",
        _ => raw,
    };

    /// <summary>"B12" のようなセル参照から 0 始まりの列番号を得る。取れない場合は -1。</summary>
    internal static int ColumnIndexOf(string? cellRef)
    {
        if (string.IsNullOrEmpty(cellRef)) { return -1; }
        var n = 0;
        foreach (var ch in cellRef)
        {
            if (ch is >= 'A' and <= 'Z') { n = n * 26 + (ch - 'A' + 1); }
            else if (ch is >= 'a' and <= 'z') { n = n * 26 + (ch - 'a' + 1); }
            else { break; }
        }
        return n - 1;
    }

    public void Dispose() => _zip.Dispose();
}
