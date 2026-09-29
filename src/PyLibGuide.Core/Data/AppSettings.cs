using System.Text.Json;

namespace PyLibGuide.Core.Data;

public sealed class AppSettings
{
    public string ConnectionString { get; set; } =
        @"Server=.\SQLEXPRESS;Database=PyLibGuideDb;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=60;";

    public string MasterConnectionString { get; set; } =
        @"Server=.\SQLEXPRESS;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=60;";

    /// <summary>パラメータシート(.xlsx)。空なら実行ファイル位置から既定名を探す。</summary>
    public string ParameterSheetPath { get; set; } = "";

    public string ReportDocxPath { get; set; } = "";
    public string ReportHtmlPath { get; set; } = "";

    /// <summary>公開元から取得した生データの保存先。空ならリポジトリ直下の data\snapshots。</summary>
    public string SnapshotDirectory { get; set; } = "";

    public string PyPiBaseUrl { get; set; } = "https://pypi.org/pypi";

    /// <summary>
    /// HTTP のタイムアウト（秒）。
    /// PyPI の JSON は全リリース履歴を含むため、regex で 7MB・35 秒、uv で 4.8MB・30 秒に達する。
    /// 30 秒では取りこぼすので既定を長めにしている。
    /// </summary>
    public int HttpTimeoutSeconds { get; set; } = 120;
    public string SurveyBaseDate { get; set; } = "2026-09-19";

    public const string DefaultSheetFileName = "Python最新ライブラリ_パラメータシート_v1.0.xlsx";
    public const string DefaultDocxFileName = "Python最新ライブラリ調査報告書_v1.0.docx";
    public const string DefaultHtmlFileName = "index.html";

    public DateOnly BaseDate =>
        DateOnly.TryParse(SurveyBaseDate, out var d) ? d : new DateOnly(2026, 9, 19);

    public static AppSettings Load(string? baseDirectory = null)
    {
        var dir = baseDirectory ?? AppContext.BaseDirectory;
        var path = Path.Combine(dir, "appsettings.json");
        AppSettings settings;
        if (File.Exists(path))
        {
            var json = File.ReadAllText(path);
            settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOpt) ?? new AppSettings();
        }
        else
        {
            settings = new AppSettings();
        }
        settings.ResolvePaths(dir);
        return settings;
    }

    private static readonly JsonSerializerOptions JsonOpt = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>未設定のファイルパスを、実行ファイル位置から上位へ遡って解決する。</summary>
    internal void ResolvePaths(string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(ParameterSheetPath))
        {
            ParameterSheetPath = FindUpwards(baseDirectory, DefaultSheetFileName) ?? "";
        }
        if (string.IsNullOrWhiteSpace(ReportDocxPath))
        {
            ReportDocxPath = FindUpwards(baseDirectory, DefaultDocxFileName) ?? "";
        }
        if (string.IsNullOrWhiteSpace(ReportHtmlPath))
        {
            ReportHtmlPath = FindUpwards(baseDirectory, DefaultHtmlFileName) ?? "";
        }
    }

    /// <summary>baseDirectory から親を 8 段まで遡って fileName を探す。</summary>
    public static string? FindUpwards(string baseDirectory, string fileName)
    {
        var dir = new DirectoryInfo(baseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, fileName);
            if (File.Exists(candidate)) { return candidate; }
        }
        return null;
    }
}
