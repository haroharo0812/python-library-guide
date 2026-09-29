using System.Text;
using Microsoft.Data.SqlClient;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.Services;

namespace PyLibGuide.Core.Data;

/// <summary>ライブラリ一覧の絞り込み条件。</summary>
public sealed class LibraryFilter
{
    public string? Keyword { get; set; }
    public string? CategoryName { get; set; }
    public string? WindowsNote { get; set; }
    public bool StaleOnly { get; set; }
    public bool DiffOnly { get; set; }
    /// <summary>"3.10"〜"3.15"。指定すると requires_python がその版を許すものだけに絞る。</summary>
    public string? PythonSeries { get; set; }
}

public sealed class SurveyRepository(SqlConnectionFactory factory)
{
    public bool HasData()
    {
        try
        {
            using var conn = factory.Create();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.m_library";
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }
        catch (SqlException)
        {
            return false;
        }
    }

    public SurveyInfo? GetSurvey()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT doc_no, doc_version, issued_on, base_date, target_env, confidentiality,
                   library_count, source_count, imported_at, source_file,
                   TRY_CAST(spec_updated_at AS datetime2(0)) AS spec_updated_at
            FROM dbo.m_survey WHERE survey_id = 1
            """;
        using var r = cmd.ExecuteReader();
        if (!r.Read()) { return null; }
        return new SurveyInfo
        {
            DocNo = r.GetStringOrEmpty("doc_no"),
            DocVersion = r.GetStringOrEmpty("doc_version"),
            IssuedOn = r.GetDateOrNull("issued_on") ?? default,
            BaseDate = r.GetDateOrNull("base_date") ?? default,
            TargetEnv = r.GetStringOrEmpty("target_env"),
            Confidentiality = r.GetStringOrEmpty("confidentiality"),
            LibraryCount = r.GetInt("library_count"),
            SourceCount = r.GetInt("source_count"),
            ImportedAt = r.GetDateTimeOrNull("imported_at") ?? default,
            SourceFile = r.GetStringOrNull("source_file"),
            SpecUpdatedAt = r.GetDateTimeOrNull("spec_updated_at"),
        };
    }

    // ---------------------------------------------------------------- ライブラリ

    public List<LibraryRow> GetLibraries(LibraryFilter? filter = null)
    {
        filter ??= new LibraryFilter();
        var sql = new StringBuilder("""
            SELECT library_id, seq_no, package_name, category_name, latest_version, released_on,
                   requires_python, license_name, windows_note, is_stale, description,
                   checked_version, checked_at, check_status, version_diff
            FROM   dbo.v_library
            WHERE  1 = 1
            """);

        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();

        if (!string.IsNullOrWhiteSpace(filter.Keyword))
        {
            sql.AppendLine(" AND (package_name LIKE @kw OR category_name LIKE @kw OR description LIKE @kw OR license_name LIKE @kw)");
            cmd.Parameters.AddWithValue("@kw", "%" + EscapeLike(filter.Keyword.Trim()) + "%");
        }
        if (!string.IsNullOrWhiteSpace(filter.CategoryName))
        {
            sql.AppendLine(" AND category_name = @cat");
            cmd.Parameters.AddWithValue("@cat", filter.CategoryName);
        }
        if (!string.IsNullOrWhiteSpace(filter.WindowsNote))
        {
            sql.AppendLine(" AND windows_note = @win");
            cmd.Parameters.AddWithValue("@win", filter.WindowsNote);
        }
        if (filter.StaleOnly)
        {
            sql.AppendLine(" AND is_stale = 1");
        }
        if (filter.DiffOnly)
        {
            sql.AppendLine(" AND version_diff = N'差異あり'");
        }
        sql.AppendLine(" ORDER BY seq_no");

        cmd.CommandText = sql.ToString();

        var list = new List<LibraryRow>();
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                list.Add(ReadLibrary(r));
            }
        }

        // requires_python による絞り込みは文字列解釈が要るのでアプリ側で行う
        if (!string.IsNullOrWhiteSpace(filter.PythonSeries))
        {
            list = [.. list.Where(l => PythonSpec.Allows(l.RequiresPython, filter.PythonSeries!))];
        }
        return list;
    }

    private static LibraryRow ReadLibrary(SqlDataReader r) => new()
    {
        LibraryId = r.GetInt("library_id"),
        SeqNo = r.GetInt("seq_no"),
        PackageName = r.GetStringOrEmpty("package_name"),
        CategoryName = r.GetStringOrEmpty("category_name"),
        LatestVersion = r.GetStringOrEmpty("latest_version"),
        ReleasedOn = r.GetDateOrNull("released_on"),
        RequiresPython = r.GetStringOrNull("requires_python"),
        LicenseName = r.GetStringOrNull("license_name"),
        WindowsNote = r.GetStringOrEmpty("windows_note"),
        IsStale = r.GetBool("is_stale"),
        Description = r.GetStringOrNull("description"),
        CheckedVersion = r.GetStringOrNull("checked_version"),
        CheckedAt = r.GetDateTimeOrNull("checked_at"),
        CheckStatus = r.GetStringOrNull("check_status"),
        VersionDiff = r.GetStringOrEmpty("version_diff"),
    };

    public List<string> GetCategoryNames()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT category_name FROM dbo.m_category ORDER BY sort_no";
        var list = new List<string>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) { list.Add(r.GetString(0)); }
        return list;
    }

    public List<CategorySummary> GetCategorySummary()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT category_id, category_name, sort_no, library_count,
                   win_only_count, wsl_count, ext_dep_count, stale_count
            FROM   dbo.v_category_summary
            ORDER BY sort_no
            """;
        var list = new List<CategorySummary>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new CategorySummary
            {
                CategoryId = r.GetInt("category_id"),
                CategoryName = r.GetStringOrEmpty("category_name"),
                SortNo = r.GetInt("sort_no"),
                LibraryCount = r.GetInt("library_count"),
                WinOnlyCount = r.GetInt("win_only_count"),
                WslCount = r.GetInt("wsl_count"),
                ExtDepCount = r.GetInt("ext_dep_count"),
                StaleCount = r.GetInt("stale_count"),
            });
        }
        return list;
    }

    /// <summary>公開年ごとの件数（ダッシュボードの折れ線・棒グラフ用）。</summary>
    public List<(int Year, int Count)> GetReleaseYearHistogram()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT YEAR(released_on) AS y, COUNT(*) AS c
            FROM   dbo.m_library
            WHERE  released_on IS NOT NULL
            GROUP BY YEAR(released_on)
            ORDER BY y
            """;
        var list = new List<(int, int)>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) { list.Add((r.GetInt32(0), r.GetInt32(1))); }
        return list;
    }

    /// <summary>requires_python の記載別の件数。</summary>
    public List<(string Spec, int Count)> GetRequiresPythonHistogram()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT ISNULL(requires_python, N'(記載なし)') AS s, COUNT(*) AS c
            FROM   dbo.m_library
            GROUP BY ISNULL(requires_python, N'(記載なし)')
            ORDER BY c DESC
            """;
        var list = new List<(string, int)>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) { list.Add((r.GetString(0), r.GetInt32(1))); }
        return list;
    }

    // ---------------------------------------------------------------- ランタイム

    public List<RuntimeRow> GetRuntimes()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT runtime_id, series, latest_patch, first_release, bugfix_end, eol,
                   status_name, spec0_drop, free_threaded, remarks, confidence, sort_no
            FROM   dbo.m_runtime ORDER BY sort_no
            """;
        var list = new List<RuntimeRow>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new RuntimeRow
            {
                RuntimeId = r.GetInt("runtime_id"),
                Series = r.GetStringOrEmpty("series"),
                LatestPatch = r.GetStringOrNull("latest_patch"),
                FirstRelease = r.GetStringOrNull("first_release"),
                BugfixEnd = r.GetStringOrNull("bugfix_end"),
                Eol = r.GetStringOrNull("eol"),
                StatusName = r.GetStringOrNull("status_name"),
                Spec0Drop = r.GetStringOrNull("spec0_drop"),
                FreeThreaded = r.GetStringOrNull("free_threaded"),
                Remarks = r.GetStringOrNull("remarks"),
                Confidence = r.GetStringOrNull("confidence"),
                SortNo = r.GetInt("sort_no"),
            });
        }
        return list;
    }

    // ---------------------------------------------------------------- 出典

    public List<SourceRow> GetSources()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT source_id, seq_no, category_name, title, url, checked_note, last_status, last_checked
            FROM   dbo.m_source ORDER BY seq_no
            """;
        var list = new List<SourceRow>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new SourceRow
            {
                SourceId = r.GetInt("source_id"),
                SeqNo = r.GetInt("seq_no"),
                CategoryName = r.GetStringOrEmpty("category_name"),
                Title = r.GetStringOrEmpty("title"),
                Url = r.GetStringOrEmpty("url"),
                CheckedNote = r.GetStringOrNull("checked_note"),
                LastStatus = r.GetIntOrNull("last_status"),
                LastChecked = r.GetDateTimeOrNull("last_checked"),
            });
        }
        return list;
    }

    public void UpdateSourceStatus(int sourceId, int? status)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE dbo.m_source
            SET    last_status = @s, last_checked = SYSDATETIME()
            WHERE  source_id = @id
            """;
        cmd.Parameters.AddWithValue("@s", (object?)status ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@id", sourceId);
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- 汎用シート

    public List<SheetInfo> GetSheets()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT sheet_id, sheet_name, sheet_title, sheet_note, row_count, sort_no
            FROM   dbo.m_sheet ORDER BY sort_no
            """;
        var list = new List<SheetInfo>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new SheetInfo
            {
                SheetId = r.GetInt("sheet_id"),
                SheetName = r.GetStringOrEmpty("sheet_name"),
                SheetTitle = r.GetStringOrNull("sheet_title"),
                SheetNote = r.GetStringOrNull("sheet_note"),
                RowCount = r.GetInt("row_count"),
                SortNo = r.GetInt("sort_no"),
            });
        }
        return list;
    }

    /// <summary>1 シート分を行×列の表として取り出す。keyword 指定時は該当行だけ返す。</summary>
    public SheetData GetSheetData(SheetInfo info, string? keyword = null)
    {
        using var conn = factory.Create();

        var headers = new List<string>();
        var widths = new List<int>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT header_name, width_hint FROM dbo.m_sheet_column WHERE sheet_id = @id ORDER BY col_no";
            cmd.Parameters.AddWithValue("@id", info.SheetId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) { headers.Add(r.GetString(0)); widths.Add(r.GetInt32(1)); }
        }

        var cells = new SortedDictionary<int, string?[]>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT row_no, col_no, cell_value FROM dbo.t_sheet_cell WHERE sheet_id = @id";
            cmd.Parameters.AddWithValue("@id", info.SheetId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var rowNo = r.GetInt32(0);
                var colNo = r.GetInt32(1);
                if (!cells.TryGetValue(rowNo, out var arr))
                {
                    arr = new string?[headers.Count];
                    cells[rowNo] = arr;
                }
                if (colNo - 1 < arr.Length) { arr[colNo - 1] = r.IsDBNull(2) ? null : r.GetString(2); }
            }
        }

        var rows = cells.Values.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            rows = rows.Where(r => r.Any(v => v is not null &&
                v.Contains(kw, StringComparison.OrdinalIgnoreCase)));
        }

        return new SheetData
        {
            Info = info,
            Headers = headers,
            WidthHints = widths,
            Rows = [.. rows],
        };
    }

    // ---------------------------------------------------------------- スターターセット

    public List<StarterSet> GetStarterSets()
    {
        using var conn = factory.Create();
        var sets = new List<StarterSet>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT set_id, set_code, purpose, gpu_note, remarks, sort_no FROM dbo.m_starter_set ORDER BY sort_no";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                sets.Add(new StarterSet
                {
                    SetId = r.GetInt("set_id"),
                    SetCode = r.GetStringOrEmpty("set_code"),
                    Purpose = r.GetStringOrEmpty("purpose"),
                    GpuNote = r.GetStringOrNull("gpu_note"),
                    Remarks = r.GetStringOrNull("remarks"),
                    SortNo = r.GetInt("sort_no"),
                });
            }
        }

        var byId = sets.ToDictionary(s => s.SetId);
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT set_id, item_no, package_name, is_dev, extra_note FROM dbo.m_starter_item ORDER BY set_id, item_no";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var sid = r.GetInt("set_id");
                if (!byId.TryGetValue(sid, out var set)) { continue; }
                set.Items.Add(new StarterItem
                {
                    ItemNo = r.GetInt("item_no"),
                    PackageName = r.GetStringOrEmpty("package_name"),
                    IsDev = r.GetBool("is_dev"),
                    ExtraNote = r.GetStringOrNull("extra_note"),
                });
            }
        }
        return sets;
    }

    // ---------------------------------------------------------------- 版数チェック

    public void SaveVersionChecks(Guid runId, IEnumerable<VersionCheckResult> results)
    {
        using var conn = factory.Create();
        using var tx = conn.BeginTransaction();
        foreach (var v in results)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO dbo.t_version_check
                        (run_id, package_name, old_version, new_version, released_on, status_name, message)
                    VALUES (@run, @pkg, @old, @new, @rel, @st, @msg)
                    """;
                cmd.Parameters.AddWithValue("@run", runId);
                cmd.Parameters.AddWithValue("@pkg", v.PackageName);
                cmd.Parameters.AddWithValue("@old", (object?)v.OldVersion ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@new", (object?)v.NewVersion ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@rel", v.ReleasedOn.HasValue
                    ? v.ReleasedOn.Value.ToDateTime(TimeOnly.MinValue) : DBNull.Value);
                cmd.Parameters.AddWithValue("@st", v.StatusName);
                cmd.Parameters.AddWithValue("@msg", (object?)v.Message ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    UPDATE dbo.m_library
                    SET    checked_version = @new, checked_at = SYSDATETIME(), check_status = @st
                    WHERE  package_name = @pkg
                    """;
                cmd.Parameters.AddWithValue("@new", (object?)v.NewVersion ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@st", v.StatusName);
                cmd.Parameters.AddWithValue("@pkg", v.PackageName);
                cmd.ExecuteNonQuery();
            }
        }
        tx.Commit();
    }

    public List<(DateTime CheckedAt, Guid RunId, int Total, int Updated)> GetVersionCheckRuns()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT MIN(checked_at) AS at, run_id, COUNT(*) AS total,
                   SUM(CASE WHEN status_name = N'新しい版あり' THEN 1 ELSE 0 END) AS upd
            FROM   dbo.t_version_check
            GROUP BY run_id
            ORDER BY at DESC
            """;
        var list = new List<(DateTime, Guid, int, int)>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) { list.Add((r.GetDateTime(0), r.GetGuid(1), r.GetInt32(2), r.GetInt32(3))); }
        return list;
    }

    // ---------------------------------------------------------------- 取込ログ

    public List<(DateTime Started, DateTime? Finished, string Result, string? Detail, string? File)> GetImportLogs(int top = 20)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT TOP ({top}) started_at, finished_at, result_name, detail, source_file
            FROM   dbo.t_import_log ORDER BY log_id DESC
            """;
        var list = new List<(DateTime, DateTime?, string, string?, string?)>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add((r.GetDateTime(0),
                      r.IsDBNull(1) ? null : r.GetDateTime(1),
                      r.GetString(2),
                      r.IsDBNull(3) ? null : r.GetString(3),
                      r.IsDBNull(4) ? null : r.GetString(4)));
        }
        return list;
    }

    private static string EscapeLike(string s) =>
        s.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
}
