using Microsoft.Data.SqlClient;

namespace PyLibGuide.Core.Import;

/// <summary>
/// 用途別スターターセット（報告書 第10章 表10-1）の定義。
/// Excel には収録していないため、ここを唯一の出典としてマスタへ流し込む。
/// </summary>
public static class StarterSetSeed
{
    public sealed record SetDef(
        string Code, string Purpose, string Gpu, string Remarks,
        string[] Runtime, string[] Dev, string? Extra = null);

    public static readonly SetDef[] Sets =
    [
        new("A", "データ分析・レポート作成", "不要",
            "Excel と CSV が入力、図表と Excel が成果物という最も多い構成。pyarrow は pandas 3.0 において実質的に必須。",
            ["pandas", "pyarrow", "duckdb", "matplotlib", "seaborn", "plotly", "openpyxl", "xlsxwriter", "jupyterlab"],
            []),

        new("B", "業務自動化（Windows 特化）", "不要",
            "Excel / Outlook 操作、フォルダ監視、定期実行、ログ出力。配布は PyInstaller またはタスクスケジューラ登録による。",
            ["pywin32", "openpyxl", "pandas", "watchdog", "apscheduler", "loguru", "python-dotenv", "typer", "rich"],
            []),

        new("C", "Web API サーバ", "不要",
            "Windows での本番稼働は uvicorn による。httpx は FastAPI のテストクライアントとしても使用する。",
            ["fastapi[standard]", "sqlalchemy", "alembic", "psycopg", "pydantic-settings"],
            ["pytest", "pytest-asyncio", "httpx", "ruff", "mypy"]),

        new("D", "社内ダッシュボード", "不要",
            "streamlit run app.py のみで起動する。既存 DB を pyodbc で参照し、ブラウザ経由で配布する構成。",
            ["streamlit", "pandas", "duckdb", "plotly", "great-tables", "sqlalchemy", "pyodbc"],
            []),

        new("E", "生成 AI・RAG（クラウド API 利用）", "不要",
            "版数の更新が最も速い領域。uv.lock によるバージョン固定を必須とする。",
            ["anthropic", "openai", "langgraph", "langchain-core", "chromadb", "sentence-transformers",
             "markitdown", "pypdf", "streamlit", "python-dotenv"],
            []),

        new("F", "生成 AI（社外にデータを出さない構成）", "推奨",
            "Ollama 本体は公式インストーラで別途導入する。初回のモデル取得後はインターネット接続なしで動作する。",
            ["ollama", "lancedb", "sentence-transformers", "markitdown", "docling", "streamlit"],
            [], "Ollama 本体を公式インストーラで導入し、ollama pull でモデルを取得する。"),

        new("G", "機械学習（表形式データ）", "不要",
            "GPU なしで完結する。深層学習へ進む前に、まず本構成で精度を確認することを推奨する。",
            ["scikit-learn", "lightgbm", "xgboost", "optuna", "shap", "pandas", "pyarrow", "matplotlib", "mlflow"],
            []),

        new("H", "スクレイピング・ブラウザ自動化", "不要",
            "静的ページは httpx と BeautifulSoup、JavaScript 描画やログインを要するものは Playwright を用いる。",
            ["httpx", "beautifulsoup4", "lxml", "playwright", "tenacity", "pandas", "openpyxl", "loguru"],
            [], "playwright install chromium でブラウザ本体を取得する（初回のみ）。"),
    ];

    public static void Write(SqlConnection conn, SqlTransaction tx)
    {
        var sort = 0;
        foreach (var s in Sets)
        {
            int setId;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO dbo.m_starter_set (set_code, purpose, gpu_note, remarks, sort_no)
                    OUTPUT INSERTED.set_id
                    VALUES (@code, @purpose, @gpu, @remarks, @sort)
                    """;
                cmd.Parameters.AddWithValue("@code", s.Code);
                cmd.Parameters.AddWithValue("@purpose", s.Purpose);
                cmd.Parameters.AddWithValue("@gpu", s.Gpu);
                cmd.Parameters.AddWithValue("@remarks", s.Remarks);
                cmd.Parameters.AddWithValue("@sort", ++sort);
                setId = (int)cmd.ExecuteScalar()!;
            }

            var itemNo = 0;
            foreach (var pkg in s.Runtime) { InsertItem(conn, tx, setId, ++itemNo, pkg, false, null); }
            foreach (var pkg in s.Dev) { InsertItem(conn, tx, setId, ++itemNo, pkg, true, null); }
            if (s.Extra is not null) { InsertItem(conn, tx, setId, ++itemNo, "(別途作業)", false, s.Extra); }
        }
    }

    private static void InsertItem(SqlConnection conn, SqlTransaction tx,
                                   int setId, int itemNo, string pkg, bool isDev, string? note)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO dbo.m_starter_item (set_id, item_no, package_name, is_dev, extra_note)
            VALUES (@sid, @no, @pkg, @dev, @note)
            """;
        cmd.Parameters.AddWithValue("@sid", setId);
        cmd.Parameters.AddWithValue("@no", itemNo);
        cmd.Parameters.AddWithValue("@pkg", pkg);
        cmd.Parameters.AddWithValue("@dev", isDev);
        cmd.Parameters.AddWithValue("@note", (object?)note ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
}
