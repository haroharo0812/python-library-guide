using PyLibGuide.Core.Data;

namespace PyLibGuide.Tests;

/// <summary>テストで使う実ファイルの場所。</summary>
internal static class TestPaths
{
    /// <summary>実物のパラメータシート。見つからない場合は null（該当テストは Skip する）。</summary>
    internal static string? ParameterSheet { get; } =
        AppSettings.FindUpwards(AppContext.BaseDirectory, AppSettings.DefaultSheetFileName);

    internal static string? SchemaSql { get; } =
        AppSettings.FindUpwards(AppContext.BaseDirectory, Path.Combine("db", "01_schema.sql"));

    /// <summary>DB を使うテストを動かしてよいか（接続できるときだけ true）。</summary>
    internal static bool DatabaseAvailable { get; } = ProbeDatabase();

    internal static AppSettings Settings { get; } = new();

    private static bool ProbeDatabase()
    {
        try
        {
            var factory = new SqlConnectionFactory(new AppSettings().ConnectionString);
            var (ok, _) = factory.TestConnection();
            return ok;
        }
        catch
        {
            return false;
        }
    }
}
