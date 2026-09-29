using System.Data;
using Microsoft.Data.SqlClient;

namespace PyLibGuide.Core.Data;

public sealed class SqlConnectionFactory(string connectionString)
{
    public string ConnectionString { get; } = connectionString;

    public SqlConnection Create()
    {
        var conn = new SqlConnection(ConnectionString);
        conn.Open();
        return conn;
    }

    public async Task<SqlConnection> CreateAsync(CancellationToken ct = default)
    {
        var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        return conn;
    }

    /// <summary>接続できるか、対象データベースが存在するかを確かめる。</summary>
    public (bool Ok, string Message) TestConnection()
    {
        try
        {
            using var conn = Create();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT DB_NAME(), @@VERSION";
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                var db = r.GetString(0);
                var ver = r.GetString(1).Split('\n')[0].Trim();
                return (true, $"接続 OK　データベース={db}　{ver}");
            }
            return (true, "接続 OK");
        }
        catch (SqlException ex)
        {
            return (false, $"接続できません（{ex.Number}）: {ex.Message}");
        }
        catch (Exception ex)
        {
            return (false, $"接続できません: {ex.Message}");
        }
    }
}

public static class DataReaderExtensions
{
    public static string GetStringOrEmpty(this IDataRecord r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? string.Empty : r.GetString(i);
    }

    public static string? GetStringOrNull(this IDataRecord r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : r.GetString(i);
    }

    public static int GetInt(this IDataRecord r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i));
    }

    public static int? GetIntOrNull(this IDataRecord r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));
    }

    public static bool GetBool(this IDataRecord r, string name)
    {
        var i = r.GetOrdinal(name);
        return !r.IsDBNull(i) && Convert.ToBoolean(r.GetValue(i));
    }

    public static DateOnly? GetDateOrNull(this IDataRecord r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : DateOnly.FromDateTime(Convert.ToDateTime(r.GetValue(i)));
    }

    public static DateTime? GetDateTimeOrNull(this IDataRecord r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i));
    }
}
