using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using PyLibGuide.Core.Data;
using PyLibGuide.Core.Models;

namespace PyLibGuide.Core.Import;

/// <summary>
/// パラメータシート(.xlsx)を読み込んで PyLibGuideDb へ取り込む。
/// 取込は「全件入れ替え」。同一トランザクションで消してから入れる。
/// </summary>
public sealed class ParameterSheetImporter(SqlConnectionFactory factory)
{
    public const string LibrarySheet = "10_ライブラリ一覧";
    public const string RuntimeSheet = "02_Pythonランタイム";
    public const string SourceSheet = "14_出典一覧";
    public const string CoverSheet = "00_表紙";

    /// <summary>汎用テーブルへ入れるシート（表紙以外すべて）。</summary>
    private const int HeaderRowIndex = 2;   // 0 始まり。1 行目=表題 2 行目=注記 3 行目=見出し
    private const int FirstDataRowIndex = 3;

    public Action<string>? Progress { get; set; }

    public ImportResult Import(string xlsxPath)
    {
        var sw = Stopwatch.StartNew();
        var started = DateTime.Now;
        var detail = new List<string>();

        using var wb = XlsxWorkbook.Open(xlsxPath);
        Report($"シート数 {wb.SheetNames.Count} を検出");

        var parsed = ParseAll(wb);
        detail.Add($"ライブラリ {parsed.Libraries.Count} 件 / 分類 {parsed.Categories.Count} 件");
        detail.Add($"ランタイム {parsed.Runtimes.Count} 件 / 出典 {parsed.Sources.Count} 件");
        detail.Add($"汎用シート {parsed.Sheets.Count} 枚 / セル {parsed.Sheets.Sum(s => s.Cells.Count)} 個");

        using var conn = factory.Create();
        using var tx = conn.BeginTransaction();
        try
        {
            Report("既存データを削除");
            DeleteAll(conn, tx);

            Report("汎用シートを登録");
            WriteSheets(conn, tx, parsed.Sheets);

            Report("分類・ライブラリを登録");
            var catIds = WriteCategories(conn, tx, parsed.Categories);
            WriteLibraries(conn, tx, parsed.Libraries, catIds);

            Report("ランタイム・出典を登録");
            WriteRuntimes(conn, tx, parsed.Runtimes);
            WriteSources(conn, tx, parsed.Sources);

            Report("スターターセットを登録");
            StarterSetSeed.Write(conn, tx);

            Report("調査メタ情報を登録");
            WriteSurvey(conn, tx, parsed.Cover, parsed.Libraries.Count, parsed.Sources.Count, xlsxPath);

            WriteLog(conn, tx, started, xlsxPath, "成功", string.Join(" / ", detail));
            tx.Commit();
        }
        catch (Exception ex)
        {
            tx.Rollback();
            using var c2 = factory.Create();
            WriteLog(c2, null, started, xlsxPath, "失敗", ex.Message);
            throw;
        }

        sw.Stop();
        return new ImportResult
        {
            Succeeded = true,
            SourceFile = xlsxPath,
            CategoryCount = parsed.Categories.Count,
            LibraryCount = parsed.Libraries.Count,
            RuntimeCount = parsed.Runtimes.Count,
            SourceCount = parsed.Sources.Count,
            SheetCount = parsed.Sheets.Count,
            CellCount = parsed.Sheets.Sum(s => s.Cells.Count),
            Elapsed = sw.Elapsed,
            Detail = string.Join(Environment.NewLine, detail),
        };
    }

    private void Report(string message) => Progress?.Invoke(message);

    // ---------------------------------------------------------------- 解析

    internal sealed class ParsedSheet
    {
        public string Name { get; init; } = "";
        public string? Title { get; init; }
        public string? Note { get; init; }
        public List<string> Headers { get; init; } = [];
        public List<(int Row, int Col, string Value)> Cells { get; init; } = [];
        public int RowCount { get; init; }
        public int SortNo { get; init; }
    }

    internal sealed class ParsedWorkbook
    {
        public List<ParsedSheet> Sheets { get; init; } = [];
        public List<string> Categories { get; init; } = [];
        public List<LibrarySeed> Libraries { get; init; } = [];
        public List<RuntimeRow> Runtimes { get; init; } = [];
        public List<SourceRow> Sources { get; init; } = [];
        public Dictionary<string, string> Cover { get; init; } = new(StringComparer.Ordinal);
    }

    internal sealed class LibrarySeed
    {
        public int SeqNo { get; init; }
        public string PackageName { get; init; } = "";
        public string CategoryName { get; init; } = "";
        public string LatestVersion { get; init; } = "";
        public DateOnly? ReleasedOn { get; init; }
        public string? RequiresPython { get; init; }
        public string? LicenseName { get; init; }
        public string WindowsNote { get; init; } = Models.WindowsNote.None;
        public bool IsStale { get; init; }
        public string? Description { get; init; }
    }

    internal ParsedWorkbook ParseAll(XlsxWorkbook wb)
    {
        var result = new ParsedWorkbook();
        var sortNo = 0;

        foreach (var name in wb.SheetNames)
        {
            if (name == CoverSheet)
            {
                ParseCover(wb.ReadSheet(name), result.Cover);
                continue;
            }

            var rows = wb.ReadSheet(name);
            var sheet = BuildSheet(name, rows, ++sortNo);
            result.Sheets.Add(sheet);

            switch (name)
            {
                case LibrarySheet:
                    ParseLibraries(rows, result);
                    break;
                case RuntimeSheet:
                    ParseRuntimes(rows, result.Runtimes);
                    break;
                case SourceSheet:
                    ParseSources(rows, result.Sources);
                    break;
            }
        }

        return result;
    }

    private static ParsedSheet BuildSheet(string name, List<string?[]> rows, int sortNo)
    {
        var title = Cell(rows, 0, 0);
        var note = Cell(rows, 1, 0);
        var headers = HeaderRowIndex < rows.Count
            ? rows[HeaderRowIndex].Select(v => v ?? string.Empty).ToList()
            : [];
        // 末尾の空見出しを落とす
        while (headers.Count > 0 && string.IsNullOrWhiteSpace(headers[^1])) { headers.RemoveAt(headers.Count - 1); }

        var cells = new List<(int, int, string)>();
        var dataRow = 0;
        for (var i = FirstDataRowIndex; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.All(v => string.IsNullOrWhiteSpace(v))) { continue; }
            dataRow++;
            for (var c = 0; c < headers.Count && c < row.Length; c++)
            {
                var v = row[c];
                if (!string.IsNullOrWhiteSpace(v))
                {
                    cells.Add((dataRow, c + 1, Truncate(v, 2000) ?? string.Empty));
                }
            }
        }

        return new ParsedSheet
        {
            Name = name,
            Title = Truncate(title, 200),
            Note = Truncate(note, 600),
            Headers = headers,
            Cells = cells,
            RowCount = dataRow,
            SortNo = sortNo,
        };
    }

    private static void ParseCover(List<string?[]> rows, Dictionary<string, string> cover)
    {
        // 表紙は「B列=ラベル / C列=値」の並び。既知のラベルだけ拾う。
        foreach (var row in rows)
        {
            if (row.Length < 3) { continue; }
            var key = row[1]?.Trim();
            var val = row[2]?.Trim();
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(val)) { continue; }
            cover.TryAdd(key, val);
        }
    }

    private static void ParseLibraries(List<string?[]> rows, ParsedWorkbook result)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = FirstDataRowIndex; i < rows.Count; i++)
        {
            var r = rows[i];
            var pkg = Get(r, 1);
            if (string.IsNullOrWhiteSpace(pkg)) { continue; }

            var category = Get(r, 2) ?? "未分類";
            if (seen.Add(category)) { result.Categories.Add(category); }

            result.Libraries.Add(new LibrarySeed
            {
                SeqNo = ParseInt(Get(r, 0)) ?? result.Libraries.Count + 1,
                PackageName = Truncate(pkg, 120)!,
                CategoryName = category,
                LatestVersion = Truncate(Get(r, 3) ?? "", 60)!,
                ReleasedOn = ParseDate(Get(r, 4)),
                RequiresPython = Normalize(Get(r, 5), 120),
                LicenseName = Normalize(Get(r, 6), 200),
                WindowsNote = Truncate(Get(r, 7) ?? Models.WindowsNote.None, 60)!,
                IsStale = (Get(r, 8) ?? "").Trim() is "○" or "〇",
                Description = Truncate(Get(r, 9), 1000),
            });
        }
    }

    private static void ParseRuntimes(List<string?[]> rows, List<RuntimeRow> list)
    {
        var sort = 0;
        for (var i = FirstDataRowIndex; i < rows.Count; i++)
        {
            var r = rows[i];
            var series = Get(r, 0);
            if (string.IsNullOrWhiteSpace(series)) { continue; }
            list.Add(new RuntimeRow
            {
                Series = Truncate(series, 20)!,
                LatestPatch = Truncate(Get(r, 1), 40),
                FirstRelease = Truncate(Get(r, 2), 40),
                BugfixEnd = Truncate(Get(r, 3), 40),
                Eol = Truncate(Get(r, 4), 40),
                StatusName = Truncate(Get(r, 5), 60),
                Spec0Drop = Truncate(Get(r, 6), 60),
                FreeThreaded = Truncate(Get(r, 7), 60),
                Remarks = Truncate(Get(r, 8), 600),
                Confidence = Truncate(Get(r, 9), 20),
                SortNo = ++sort,
            });
        }
    }

    private static void ParseSources(List<string?[]> rows, List<SourceRow> list)
    {
        for (var i = FirstDataRowIndex; i < rows.Count; i++)
        {
            var r = rows[i];
            var url = Get(r, 3);
            if (string.IsNullOrWhiteSpace(url)) { continue; }
            list.Add(new SourceRow
            {
                SeqNo = ParseInt(Get(r, 0)) ?? list.Count + 1,
                CategoryName = Truncate(Get(r, 1) ?? "", 60)!,
                Title = Truncate(Get(r, 2) ?? "", 300)!,
                Url = Truncate(url, 500)!,
                CheckedNote = Truncate(Get(r, 4), 60),
            });
        }
    }

    // ---------------------------------------------------------------- 書き込み

    private static void DeleteAll(SqlConnection conn, SqlTransaction tx)
    {
        // 参照の子側から順に消す
        foreach (var sql in new[]
        {
            "DELETE FROM dbo.t_sheet_cell",
            "DELETE FROM dbo.m_sheet_column",
            "DELETE FROM dbo.m_sheet",
            "DELETE FROM dbo.m_starter_item",
            "DELETE FROM dbo.m_starter_set",
            "DELETE FROM dbo.m_library",
            "DELETE FROM dbo.m_category",
            "DELETE FROM dbo.m_runtime",
            "DELETE FROM dbo.m_source",
            "DELETE FROM dbo.m_survey",
        })
        {
            Exec(conn, tx, sql);
        }
    }

    private void WriteSheets(SqlConnection conn, SqlTransaction tx, List<ParsedSheet> sheets)
    {
        var cellTable = NewCellTable();

        foreach (var s in sheets)
        {
            int sheetId;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO dbo.m_sheet (sheet_name, sheet_title, sheet_note, row_count, sort_no)
                    OUTPUT INSERTED.sheet_id
                    VALUES (@name, @title, @note, @rows, @sort)
                    """;
                cmd.Parameters.AddWithValue("@name", s.Name);
                cmd.Parameters.AddWithValue("@title", (object?)s.Title ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@note", (object?)s.Note ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@rows", s.RowCount);
                cmd.Parameters.AddWithValue("@sort", s.SortNo);
                sheetId = (int)cmd.ExecuteScalar()!;
            }

            for (var c = 0; c < s.Headers.Count; c++)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO dbo.m_sheet_column (sheet_id, col_no, header_name, width_hint)
                    VALUES (@sid, @col, @head, @w)
                    """;
                cmd.Parameters.AddWithValue("@sid", sheetId);
                cmd.Parameters.AddWithValue("@col", c + 1);
                cmd.Parameters.AddWithValue("@head", Truncate(s.Headers[c], 120) ?? "");
                cmd.Parameters.AddWithValue("@w", EstimateWidth(s, c));
                cmd.ExecuteNonQuery();
            }

            foreach (var (row, col, value) in s.Cells)
            {
                cellTable.Rows.Add(sheetId, row, col, value);
            }
        }

        if (cellTable.Rows.Count > 0)
        {
            using var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, tx)
            {
                DestinationTableName = "dbo.t_sheet_cell",
                BatchSize = 2000,
            };
            foreach (DataColumn c in cellTable.Columns)
            {
                bulk.ColumnMappings.Add(c.ColumnName, c.ColumnName);
            }
            bulk.WriteToServer(cellTable);
        }
    }

    /// <summary>列の実データ長から表示幅の目安を決める（DataGridView の初期幅に使う）。</summary>
    internal static int EstimateWidth(ParsedSheet sheet, int colIndex)
    {
        var colNo = colIndex + 1;
        var max = sheet.Headers[colIndex].Length;
        foreach (var (_, col, value) in sheet.Cells)
        {
            if (col == colNo && value.Length > max) { max = value.Length; }
        }
        // 全角想定で 1 文字 9px。下限 70px・上限 420px。
        return Math.Clamp(max * 9, 70, 420);
    }

    private static DataTable NewCellTable()
    {
        var t = new DataTable();
        t.Columns.Add("sheet_id", typeof(int));
        t.Columns.Add("row_no", typeof(int));
        t.Columns.Add("col_no", typeof(int));
        t.Columns.Add("cell_value", typeof(string));
        return t;
    }

    private static Dictionary<string, int> WriteCategories(SqlConnection conn, SqlTransaction tx, List<string> categories)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        var sort = 0;
        foreach (var name in categories)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO dbo.m_category (category_name, sort_no)
                OUTPUT INSERTED.category_id
                VALUES (@name, @sort)
                """;
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@sort", ++sort);
            map[name] = (int)cmd.ExecuteScalar()!;
        }
        return map;
    }

    private static void WriteLibraries(SqlConnection conn, SqlTransaction tx,
                                       List<LibrarySeed> libraries, Dictionary<string, int> catIds)
    {
        var t = new DataTable();
        t.Columns.Add("seq_no", typeof(int));
        t.Columns.Add("package_name", typeof(string));
        t.Columns.Add("category_id", typeof(int));
        t.Columns.Add("latest_version", typeof(string));
        t.Columns.Add("released_on", typeof(DateTime));
        t.Columns.Add("requires_python", typeof(string));
        t.Columns.Add("license_name", typeof(string));
        t.Columns.Add("windows_note", typeof(string));
        t.Columns.Add("is_stale", typeof(bool));
        t.Columns.Add("description", typeof(string));

        foreach (var l in libraries)
        {
            t.Rows.Add(
                l.SeqNo, l.PackageName, catIds[l.CategoryName], l.LatestVersion,
                l.ReleasedOn.HasValue ? l.ReleasedOn.Value.ToDateTime(TimeOnly.MinValue) : DBNull.Value,
                (object?)l.RequiresPython ?? DBNull.Value,
                (object?)l.LicenseName ?? DBNull.Value,
                l.WindowsNote, l.IsStale,
                (object?)l.Description ?? DBNull.Value);
        }

        using var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, tx)
        {
            DestinationTableName = "dbo.m_library",
            BatchSize = 500,
        };
        foreach (DataColumn c in t.Columns) { bulk.ColumnMappings.Add(c.ColumnName, c.ColumnName); }
        bulk.WriteToServer(t);
    }

    private static void WriteRuntimes(SqlConnection conn, SqlTransaction tx, List<RuntimeRow> list)
    {
        foreach (var r in list)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO dbo.m_runtime
                    (series, latest_patch, first_release, bugfix_end, eol,
                     status_name, spec0_drop, free_threaded, remarks, confidence, sort_no)
                VALUES (@s, @lp, @fr, @be, @eol, @st, @sp, @ft, @rm, @cf, @sort)
                """;
            cmd.Parameters.AddWithValue("@s", r.Series);
            cmd.Parameters.AddWithValue("@lp", (object?)r.LatestPatch ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@fr", (object?)r.FirstRelease ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@be", (object?)r.BugfixEnd ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@eol", (object?)r.Eol ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@st", (object?)r.StatusName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@sp", (object?)r.Spec0Drop ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ft", (object?)r.FreeThreaded ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@rm", (object?)r.Remarks ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cf", (object?)r.Confidence ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@sort", r.SortNo);
            cmd.ExecuteNonQuery();
        }
    }

    private static void WriteSources(SqlConnection conn, SqlTransaction tx, List<SourceRow> list)
    {
        foreach (var s in list)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO dbo.m_source (seq_no, category_name, title, url, checked_note)
                VALUES (@n, @c, @t, @u, @k)
                """;
            cmd.Parameters.AddWithValue("@n", s.SeqNo);
            cmd.Parameters.AddWithValue("@c", s.CategoryName);
            cmd.Parameters.AddWithValue("@t", s.Title);
            cmd.Parameters.AddWithValue("@u", s.Url);
            cmd.Parameters.AddWithValue("@k", (object?)s.CheckedNote ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    private static void WriteSurvey(SqlConnection conn, SqlTransaction tx,
                                    Dictionary<string, string> cover, int libCount, int srcCount, string path)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO dbo.m_survey
                (survey_id, doc_no, doc_version, issued_on, base_date,
                 target_env, confidentiality, library_count, source_count, source_file)
            VALUES (1, @no, @ver, @issued, @base, @env, @conf, @lib, @src, @file)
            """;
        cmd.Parameters.AddWithValue("@no", Pick(cover, "文書番号", "PY-SRV-2026-001"));
        cmd.Parameters.AddWithValue("@ver", Pick(cover, "版数", "第 1.0 版"));
        cmd.Parameters.AddWithValue("@issued", ParseJpDate(Pick(cover, "発行日", "2026年9月20日")));
        cmd.Parameters.AddWithValue("@base", ParseJpDate(Pick(cover, "調査基準日", "2026年9月19日")));
        cmd.Parameters.AddWithValue("@env", Pick(cover, "対象環境", "Microsoft Windows 11"));
        cmd.Parameters.AddWithValue("@conf", Pick(cover, "機密区分", "社外秘"));
        cmd.Parameters.AddWithValue("@lib", libCount);
        cmd.Parameters.AddWithValue("@src", srcCount);
        cmd.Parameters.AddWithValue("@file", path);
        cmd.ExecuteNonQuery();
    }

    private static void WriteLog(SqlConnection conn, SqlTransaction? tx, DateTime started,
                                 string path, string result, string detail)
    {
        using var cmd = conn.CreateCommand();
        if (tx is not null) { cmd.Transaction = tx; }
        cmd.CommandText = """
            INSERT INTO dbo.t_import_log (started_at, finished_at, source_file, result_name, detail)
            VALUES (@s, SYSDATETIME(), @f, @r, @d)
            """;
        cmd.Parameters.AddWithValue("@s", started);
        cmd.Parameters.AddWithValue("@f", path);
        cmd.Parameters.AddWithValue("@r", result);
        cmd.Parameters.AddWithValue("@d", Truncate(detail, 2000) ?? "");
        cmd.ExecuteNonQuery();
    }

    private static void Exec(SqlConnection conn, SqlTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- 小道具

    private static string? Cell(List<string?[]> rows, int row, int col) =>
        row < rows.Count && col < rows[row].Length ? rows[row][col] : null;

    private static string? Get(string?[] row, int col) =>
        col < row.Length ? row[col]?.Trim() : null;

    internal static string? Truncate(string? value, int max)
    {
        if (value is null) { return null; }
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }

    private static string? Normalize(string? value, int max)
    {
        var v = Truncate(value, max);
        return string.IsNullOrWhiteSpace(v) || v == "—" ? null : v;
    }

    internal static int? ParseInt(string? s) =>
        int.TryParse(s?.Trim(), out var v) ? v : null;

    /// <summary>"2026-08-04" 形式。"—" や空は null。</summary>
    internal static DateOnly? ParseDate(string? s)
    {
        var v = s?.Trim();
        if (string.IsNullOrEmpty(v) || v == "—") { return null; }
        return DateOnly.TryParse(v, System.Globalization.CultureInfo.InvariantCulture,
                                 System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    }

    /// <summary>"2026年9月20日" 形式を受ける。解釈できなければ調査基準日を返す。</summary>
    internal static DateTime ParseJpDate(string s)
    {
        var digits = System.Text.RegularExpressions.Regex.Matches(s, "[0-9]+");
        if (digits.Count >= 3
            && int.TryParse(digits[0].Value, out var y)
            && int.TryParse(digits[1].Value, out var m)
            && int.TryParse(digits[2].Value, out var d)
            && y is >= 1900 and <= 2999 && m is >= 1 and <= 12 && d is >= 1 and <= 31)
        {
            return new DateTime(y, m, d);
        }
        return new DateTime(2026, 9, 19);
    }

    private static string Pick(Dictionary<string, string> cover, string key, string fallback) =>
        cover.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : fallback;
}
