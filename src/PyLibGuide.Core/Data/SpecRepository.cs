using Microsoft.Data.SqlClient;
using PyLibGuide.Core.Models;

namespace PyLibGuide.Core.Data;

/// <summary>公開元・取得履歴・差分・PEP を扱う。</summary>
public sealed class SpecRepository(SqlConnectionFactory factory)
{
    /// <summary>仕様更新機能のテーブルが作られているか。</summary>
    public bool IsReady()
    {
        try
        {
            using var conn = factory.Create();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.m_spec_source";
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }
        catch (SqlException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- 公開元

    public List<SpecSource> GetSources()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT source_code, source_name, publisher, base_url, target_name, description,
                   is_enabled, sort_no, last_fetched_at, last_status, last_note
            FROM   dbo.m_spec_source ORDER BY sort_no
            """;
        var list = new List<SpecSource>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new SpecSource
            {
                SourceCode = r.GetStringOrEmpty("source_code"),
                SourceName = r.GetStringOrEmpty("source_name"),
                Publisher = r.GetStringOrEmpty("publisher"),
                BaseUrl = r.GetStringOrEmpty("base_url"),
                TargetName = r.GetStringOrEmpty("target_name"),
                Description = r.GetStringOrNull("description"),
                IsEnabled = r.GetBool("is_enabled"),
                SortNo = r.GetInt("sort_no"),
                LastFetchedAt = r.GetDateTimeOrNull("last_fetched_at"),
                LastStatus = r.GetIntOrNull("last_status"),
                LastNote = r.GetStringOrNull("last_note"),
            });
        }
        return list;
    }

    public void UpdateSourceState(string sourceCode, int? status, string? note, bool touchFetchedAt)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = touchFetchedAt
            ? """
              UPDATE dbo.m_spec_source
              SET last_status = @s, last_note = @n, last_fetched_at = SYSDATETIME()
              WHERE source_code = @c
              """
            : """
              UPDATE dbo.m_spec_source
              SET last_status = @s, last_note = @n
              WHERE source_code = @c
              """;
        cmd.Parameters.AddWithValue("@s", (object?)status ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@n", (object?)Trim(note, 500) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@c", sourceCode);
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- 取得履歴

    public long BeginFetch(Guid runId, string sourceCode, DateTime startedAt)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.t_spec_fetch (run_id, source_code, started_at, result_name)
            OUTPUT INSERTED.fetch_id
            VALUES (@run, @code, @at, N'実行中')
            """;
        cmd.Parameters.AddWithValue("@run", runId);
        cmd.Parameters.AddWithValue("@code", sourceCode);
        cmd.Parameters.AddWithValue("@at", startedAt);
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    public void FinishFetch(SpecFetchResult result)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE dbo.t_spec_fetch
            SET finished_at = @fin, http_status = @st, byte_count = @bytes,
                item_count = @items, change_count = @changes,
                snapshot_path = @path, result_name = @result, message = @msg
            WHERE fetch_id = @id
            """;
        cmd.Parameters.AddWithValue("@fin", (object?)result.FinishedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@st", (object?)result.HttpStatus ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@bytes", (object?)result.ByteCount ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@items", result.ItemCount);
        cmd.Parameters.AddWithValue("@changes", result.PersistedChangeCount);
        cmd.Parameters.AddWithValue("@path", (object?)result.SnapshotPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@result", result.ResultName);
        cmd.Parameters.AddWithValue("@msg", (object?)Trim(result.Message, 1000) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@id", result.FetchId);
        cmd.ExecuteNonQuery();
    }

    public List<(long FetchId, string SourceCode, string SourceName, DateTime StartedAt,
                 string Result, int? Items, int Changes, int Pending)> GetFetchSummary(int top = 30)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT TOP ({top}) fetch_id, source_code, source_name, started_at,
                   result_name, item_count, change_count, pending_count
            FROM   dbo.v_spec_change_summary
            ORDER BY fetch_id DESC
            """;
        var list = new List<(long, string, string, DateTime, string, int?, int, int)>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add((r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetDateTime(3),
                      r.GetString(4),
                      r.IsDBNull(5) ? null : r.GetInt32(5),
                      r.IsDBNull(6) ? 0 : r.GetInt32(6),
                      r.IsDBNull(7) ? 0 : r.GetInt32(7)));
        }
        return list;
    }

    // ---------------------------------------------------------------- 差分

    public void InsertChanges(long fetchId, string sourceCode, IEnumerable<SpecChange> changes)
    {
        using var conn = factory.Create();
        using var tx = conn.BeginTransaction();
        foreach (var c in changes)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO dbo.t_spec_change
                    (fetch_id, source_code, target_kind, target_key, field_name,
                     old_value, new_value, change_kind)
                VALUES (@f, @s, @k, @key, @field, @old, @new, @kind)
                """;
            cmd.Parameters.AddWithValue("@f", fetchId);
            cmd.Parameters.AddWithValue("@s", sourceCode);
            cmd.Parameters.AddWithValue("@k", c.TargetKind);
            cmd.Parameters.AddWithValue("@key", Trim(c.TargetKey, 120) ?? "");
            cmd.Parameters.AddWithValue("@field", c.FieldName);
            cmd.Parameters.AddWithValue("@old", (object?)Trim(c.OldValue, 500) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@new", (object?)Trim(c.NewValue, 500) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@kind", c.ChangeKind);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    /// <summary>未適用の差分を取り出す。fetchId 指定時はその取得分だけ。</summary>
    public List<SpecChange> GetChanges(long? fetchId = null, bool pendingOnly = true)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT change_id, fetch_id, source_code, target_kind, target_key,
                   field_name, old_value, new_value, change_kind, applied_at
            FROM   dbo.t_spec_change
            WHERE  1 = 1
                   {(fetchId is null ? "" : "AND fetch_id = @f")}
                   {(pendingOnly ? "AND applied_at IS NULL" : "")}
            ORDER BY target_kind, target_key, field_name
            """;
        if (fetchId is not null) { cmd.Parameters.AddWithValue("@f", fetchId.Value); }

        var list = new List<SpecChange>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new SpecChange
            {
                ChangeId = r.GetInt64(0),
                FetchId = r.GetInt64(1),
                SourceCode = r.GetString(2),
                TargetKind = r.GetString(3),
                TargetKey = r.GetString(4),
                FieldName = r.GetString(5),
                OldValue = r.IsDBNull(6) ? null : r.GetString(6),
                NewValue = r.IsDBNull(7) ? null : r.GetString(7),
                ChangeKind = r.GetString(8),
                AppliedAt = r.IsDBNull(9) ? null : r.GetDateTime(9),
            });
        }
        return list;
    }

    /// <summary>1 回の取得で出た差分を破棄する（反映済みのものは残す）。</summary>
    public int DiscardChanges(long fetchId)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM dbo.t_spec_change WHERE fetch_id = @f AND applied_at IS NULL";
        cmd.Parameters.AddWithValue("@f", fetchId);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>差分をマスタへ反映する。反映できた件数を返す。</summary>
    public int ApplyChanges(IEnumerable<SpecChange> changes)
    {
        var applied = 0;
        using var conn = factory.Create();
        using var tx = conn.BeginTransaction();
        try
        {
            foreach (var c in changes.Where(c => !c.IsApplied))
            {
                if (ApplyOne(conn, tx, c))
                {
                    MarkApplied(conn, tx, c.ChangeId);
                    applied++;
                }
            }
            if (applied > 0) { TouchSpecUpdatedAt(conn, tx); }
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
        return applied;
    }

    private static bool ApplyOne(SqlConnection conn, SqlTransaction tx, SpecChange c) => c.TargetKind switch
    {
        SpecTargetKind.Runtime => ApplyRuntime(conn, tx, c),
        SpecTargetKind.Library => ApplyLibrary(conn, tx, c),
        SpecTargetKind.Pep => ApplyPep(conn, tx, c),
        _ => false,
    };

    private static readonly Dictionary<string, string> RuntimeColumns = new(StringComparer.Ordinal)
    {
        ["最新パッチ"] = "latest_patch",
        ["初回リリース"] = "first_release",
        ["バグ修正終了"] = "bugfix_end",
        ["EOL"] = "eol",
    };

    private static bool ApplyRuntime(SqlConnection conn, SqlTransaction tx, SpecChange c)
    {
        if (!RuntimeColumns.TryGetValue(c.FieldName, out var column)) { return false; }
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        // 列名は上の辞書でしか決まらないため、文字列連結でも外部入力は入らない
        cmd.CommandText = $"UPDATE dbo.m_runtime SET [{column}] = @v WHERE series = @k";
        cmd.Parameters.AddWithValue("@v", (object?)c.NewValue ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@k", c.TargetKey);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static readonly Dictionary<string, string> LibraryColumns = new(StringComparer.Ordinal)
    {
        ["最新版"] = "latest_version",
        ["公開日"] = "released_on",
        ["対応Python"] = "requires_python",
        ["ライセンス"] = "license_name",
    };

    private static bool ApplyLibrary(SqlConnection conn, SqlTransaction tx, SpecChange c)
    {
        if (!LibraryColumns.TryGetValue(c.FieldName, out var column)) { return false; }
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"UPDATE dbo.m_library SET [{column}] = @v WHERE package_name = @k";

        object value = DBNull.Value;
        if (!string.IsNullOrWhiteSpace(c.NewValue))
        {
            value = column == "released_on" && DateOnly.TryParse(c.NewValue, out var d)
                ? d.ToDateTime(TimeOnly.MinValue)
                : c.NewValue;
        }
        cmd.Parameters.AddWithValue("@v", value);
        cmd.Parameters.AddWithValue("@k", c.TargetKey);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static bool ApplyPep(SqlConnection conn, SqlTransaction tx, SpecChange c)
    {
        if (!int.TryParse(c.TargetKey, out var pepNo)) { return false; }
        var column = c.FieldName switch
        {
            "状態" => "status_name",
            "対象Python" => "python_version",
            "表題" => "title",
            "種別" => "pep_type",
            _ => null,
        };
        if (column is null) { return false; }

        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"UPDATE dbo.m_pep SET [{column}] = @v, checked_at = SYSDATETIME() WHERE pep_no = @k";
        cmd.Parameters.AddWithValue("@v", (object?)c.NewValue ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@k", pepNo);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>反映した時刻を残す。画面で「調査時点の値ではない」と示すために使う。</summary>
    private static void TouchSpecUpdatedAt(SqlConnection conn, SqlTransaction tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE dbo.m_survey SET spec_updated_at = SYSDATETIME() WHERE survey_id = 1";
        cmd.ExecuteNonQuery();
    }

    private static void MarkApplied(SqlConnection conn, SqlTransaction tx, long changeId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE dbo.t_spec_change SET applied_at = SYSDATETIME() WHERE change_id = @id";
        cmd.Parameters.AddWithValue("@id", changeId);
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- PEP

    public List<PepRow> GetPeps()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT pep_no, title, status_name, pep_type, python_version, pep_url, in_sources, checked_at
            FROM   dbo.m_pep ORDER BY pep_no
            """;
        var list = new List<PepRow>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new PepRow
            {
                PepNo = r.GetInt32(0),
                Title = r.IsDBNull(1) ? null : r.GetString(1),
                StatusName = r.IsDBNull(2) ? null : r.GetString(2),
                PepType = r.IsDBNull(3) ? null : r.GetString(3),
                PythonVersion = r.IsDBNull(4) ? null : r.GetString(4),
                PepUrl = r.IsDBNull(5) ? null : r.GetString(5),
                InSources = !r.IsDBNull(6) && r.GetBoolean(6),
                CheckedAt = r.IsDBNull(7) ? null : r.GetDateTime(7),
            });
        }
        return list;
    }

    /// <summary>PEP を登録する（既存は checked_at のみ更新。値の更新は差分の適用で行う）。</summary>
    public void InsertPepIfMissing(PepRow pep)
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            MERGE dbo.m_pep AS t
            USING (SELECT @no AS pep_no) AS s ON t.pep_no = s.pep_no
            WHEN MATCHED THEN UPDATE SET t.checked_at = SYSDATETIME(), t.in_sources = @insrc, t.pep_url = @url
            WHEN NOT MATCHED THEN
                INSERT (pep_no, title, status_name, pep_type, python_version, pep_url, in_sources, checked_at)
                VALUES (@no, @title, @status, @type, @pv, @url, @insrc, SYSDATETIME());
            """;
        cmd.Parameters.AddWithValue("@no", pep.PepNo);
        cmd.Parameters.AddWithValue("@title", (object?)Trim(pep.Title, 300) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@status", (object?)Trim(pep.StatusName, 40) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@type", (object?)Trim(pep.PepType, 40) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@pv", (object?)Trim(pep.PythonVersion, 60) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@url", (object?)Trim(pep.PepUrl, 300) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@insrc", pep.InSources);
        cmd.ExecuteNonQuery();
    }

    /// <summary>PEP 参照を拾うために、DB 内の文章をまとめて取り出す。</summary>
    public List<string> GetAllText()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT cell_value FROM dbo.t_sheet_cell WHERE cell_value IS NOT NULL
            UNION ALL SELECT remarks FROM dbo.m_runtime WHERE remarks IS NOT NULL
            UNION ALL SELECT description FROM dbo.m_library WHERE description IS NOT NULL
            UNION ALL SELECT title FROM dbo.m_source
            UNION ALL SELECT url FROM dbo.m_source
            """;
        var list = new List<string>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) { if (!r.IsDBNull(0)) { list.Add(r.GetString(0)); } }
        return list;
    }

    /// <summary>出典一覧に URL が載っている PEP 番号。</summary>
    public HashSet<int> GetPepNumbersInSources()
    {
        using var conn = factory.Create();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT url FROM dbo.m_source WHERE url LIKE N'%peps.python.org/pep-%'";
        var urls = new List<string>();
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read()) { urls.Add(r.GetString(0)); }
        }
        return [.. SpecUpdate.PepParser.ExtractReferences(urls)];
    }

    private static string? Trim(string? value, int max)
    {
        if (value is null) { return null; }
        var v = value.Trim();
        if (v.Length == 0) { return null; }
        return v.Length <= max ? v : v[..max];
    }
}
