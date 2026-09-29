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

    public SurveyServices(AppSettings? settings = null)
    {
        Settings = settings ?? AppSettings.Load();
        Factory = new SqlConnectionFactory(Settings.ConnectionString);
        Repository = new SurveyRepository(Factory);
    }

    public ParameterSheetImporter CreateImporter() => new(Factory);

    public PyPiClient CreatePyPiClient() =>
        new(Settings.PyPiBaseUrl, Settings.HttpTimeoutSeconds);

    public Services.LinkChecker CreateLinkChecker() =>
        new(Settings.HttpTimeoutSeconds);

    /// <summary>データベースが無ければ作り、スキーマを適用する。</summary>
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
        }

        // スキーマを GO 単位で流す（USE 文は対象 DB へ繋いでいるので読み飛ばす）
        var script = File.ReadAllText(schemaSqlPath);
        var batches = SplitBatches(script);
        using var conn = Factory.Create();
        var applied = 0;
        foreach (var batch in batches)
        {
            var text = batch.Trim();
            if (text.Length == 0) { continue; }
            if (text.StartsWith("USE ", StringComparison.OrdinalIgnoreCase)) { continue; }
            if (text.StartsWith("IF DB_ID", StringComparison.OrdinalIgnoreCase)) { continue; }
            if (text.StartsWith("ALTER DATABASE", StringComparison.OrdinalIgnoreCase)) { continue; }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = text;
            cmd.CommandTimeout = 120;
            cmd.ExecuteNonQuery();
            applied++;
        }
        return $"データベース {dbName} を準備しました（バッチ {applied} 件）。";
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
