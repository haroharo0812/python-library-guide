using Microsoft.Data.SqlClient;
using PyLibGuide.Core.Data;
using PyLibGuide.Core.Import;
using PyLibGuide.Core.PyPi;

namespace PyLibGuide.Core;

/// <summary>画面から使う入口をひとまとめにしたもの。</summary>
public sealed class SurveyServices
{
    public AppSettings Settings { get; }
    public SqlConnectionFactory Factory { get; }
    public SurveyRepository Repository { get; }
    public SpecRepository SpecRepository { get; }

    public SurveyServices(AppSettings? settings = null)
    {
        Settings = settings ?? AppSettings.Load();
        Factory = new SqlConnectionFactory(Settings.ConnectionString);
        Repository = new SurveyRepository(Factory);
        SpecRepository = new SpecRepository(Factory);
    }

    public SpecUpdate.SpecUpdateService CreateSpecUpdateService() =>
        new(SpecRepository, Repository, Settings);

    public ParameterSheetImporter CreateImporter() => new(Factory);

    public PyPiClient CreatePyPiClient() =>
        new(Settings.PyPiBaseUrl, Settings.HttpTimeoutSeconds);

    public Services.LinkChecker CreateLinkChecker() =>
        new(Settings.HttpTimeoutSeconds);

    /// <summary>
    /// データベースが無ければ作り、スキーマを適用する。
    /// 同じフォルダに 02_ 以降の追加スキーマがあれば続けて流す。
    /// </summary>
    public string EnsureDatabase(string schemaSqlPath)
    {
        if (!File.Exists(schemaSqlPath))
        {
            throw new FileNotFoundException($"スキーマ定義が見つかりません: {schemaSqlPath}", schemaSqlPath);
        }

        var builder = new SqlConnectionStringBuilder(Settings.ConnectionString);
        var dbName = builder.InitialCatalog;

        // master へ繋いでデータベースを作る
        using (var master = new SqlConnection(Settings.MasterConnectionString))
        {
            master.Open();
            using var cmd = master.CreateCommand();
            cmd.CommandText = $"IF DB_ID(N'{dbName.Replace("'", "''")}') IS NULL CREATE DATABASE [{dbName.Replace("]", "]]")}]";
            cmd.ExecuteNonQuery();

            // SQL Server Express は新しい DB を AUTO_CLOSE ON で作る。使っていない間に DB が閉じ、
            // 起動のたびに開き直して数秒遅れるので OFF にする（既にある DB にも効く）
            using var autoClose = master.CreateCommand();
            autoClose.CommandText = "IF EXISTS (SELECT 1 FROM sys.databases WHERE name = @n AND is_auto_close_on = 1) BEGIN DECLARE @off nvarchar(400) = N'ALTER DATABASE ' + QUOTENAME(@n) + N' SET AUTO_CLOSE OFF'; EXEC (@off); END";
            autoClose.Parameters.AddWithValue("@n", dbName);
            autoClose.ExecuteNonQuery();
        }

        // 01_ に続けて、同じフォルダの 02_ 以降も番号順に流す
        var folder = Path.GetDirectoryName(Path.GetFullPath(schemaSqlPath))!;
        var scripts = Directory.GetFiles(folder, "*.sql")
                               .OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal)
                               .ToList();
        if (!scripts.Contains(Path.GetFullPath(schemaSqlPath)))
        {
            scripts.Insert(0, Path.GetFullPath(schemaSqlPath));
        }

        using var conn = Factory.Create();
        var applied = 0;
        foreach (var script in scripts)
        {
            foreach (var batch in SplitBatches(File.ReadAllText(script)))
            {
                var text = batch.Trim();
                if (text.Length == 0) { continue; }
                // USE 文は対象 DB へ繋いでいるので読み飛ばす
                if (text.StartsWith("USE ", StringComparison.OrdinalIgnoreCase)) { continue; }
                if (text.StartsWith("IF DB_ID", StringComparison.OrdinalIgnoreCase)) { continue; }
                if (text.StartsWith("ALTER DATABASE", StringComparison.OrdinalIgnoreCase)) { continue; }

                using var cmd = conn.CreateCommand();
                cmd.CommandText = text;
                cmd.CommandTimeout = 120;
                cmd.ExecuteNonQuery();
                applied++;
            }
        }
        return $"データベース {dbName} を準備しました（スクリプト {scripts.Count} 本・バッチ {applied} 件）。";
    }

    /// <summary>GO 行でスクリプトを分割する。</summary>
    internal static List<string> SplitBatches(string script)
    {
        var batches = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var line in script.Split('\n'))
        {
            if (line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase))
            {
                batches.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.AppendLine(line.TrimEnd('\r'));
            }
        }
        if (current.Length > 0) { batches.Add(current.ToString()); }
        return batches;
    }
}
