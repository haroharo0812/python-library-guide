/* ===========================================================
   最新仕様の取得・更新 機能のスキーマ
   実行 : sqlcmd -S .\SQLEXPRESS -E -f 65001 -i db\02_spec_update.sql
   備考 : 冪等。01_schema.sql の後に流す。
   =========================================================== */
SET NOCOUNT ON;
GO

USE [PyLibGuideDb];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* -----------------------------------------------------------
   m_survey に「仕様更新の反映日時」を足す。
   反映後の内容を調査基準日時点の内容と取り違えないようにするため。
   ----------------------------------------------------------- */
IF COL_LENGTH(N'dbo.m_survey', N'spec_updated_at') IS NULL
BEGIN
    ALTER TABLE dbo.m_survey ADD spec_updated_at datetime2(0) NULL;
END
GO

/* -----------------------------------------------------------
   m_spec_source : 公開元（データソース）マスタ
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_spec_source', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_spec_source
    (
        source_code     nvarchar(20)   NOT NULL CONSTRAINT PK_m_spec_source PRIMARY KEY,
        source_name     nvarchar(120)  NOT NULL,
        publisher       nvarchar(120)  NOT NULL,
        base_url        nvarchar(500)  NOT NULL,
        target_name     nvarchar(120)  NOT NULL,
        description     nvarchar(600)  NULL,
        is_enabled      bit            NOT NULL CONSTRAINT DF_m_spec_source_en DEFAULT(1),
        sort_no         int            NOT NULL CONSTRAINT DF_m_spec_source_sort DEFAULT(0),
        last_fetched_at datetime2(0)   NULL,
        last_status     int            NULL,
        last_note       nvarchar(500)  NULL
    );
END
GO

/* -----------------------------------------------------------
   t_spec_fetch : 取得履歴（1 回の「取得」＝1 行）
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.t_spec_fetch', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.t_spec_fetch
    (
        fetch_id      bigint         NOT NULL CONSTRAINT PK_t_spec_fetch PRIMARY KEY IDENTITY(1,1),
        run_id        uniqueidentifier NOT NULL,
        source_code   nvarchar(20)   NOT NULL CONSTRAINT FK_t_spec_fetch_src REFERENCES dbo.m_spec_source(source_code),
        started_at    datetime2(0)   NOT NULL CONSTRAINT DF_t_spec_fetch_at DEFAULT(SYSDATETIME()),
        finished_at   datetime2(0)   NULL,
        http_status   int            NULL,
        byte_count    bigint         NULL,
        item_count    int            NULL,
        change_count  int            NULL,
        snapshot_path nvarchar(500)  NULL,
        result_name   nvarchar(30)   NOT NULL,
        message       nvarchar(1000) NULL
    );
    CREATE INDEX IX_t_spec_fetch_run ON dbo.t_spec_fetch(run_id);
END
GO

/* -----------------------------------------------------------
   t_spec_change : 検出した差分（適用は利用者が選ぶ）
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.t_spec_change', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.t_spec_change
    (
        change_id   bigint         NOT NULL CONSTRAINT PK_t_spec_change PRIMARY KEY IDENTITY(1,1),
        fetch_id    bigint         NOT NULL CONSTRAINT FK_t_spec_change_fetch REFERENCES dbo.t_spec_fetch(fetch_id),
        source_code nvarchar(20)   NOT NULL,
        target_kind nvarchar(30)   NOT NULL,   /* ライブラリ / ランタイム / PEP */
        target_key  nvarchar(120)  NOT NULL,   /* パッケージ名・系列・PEP 番号 */
        field_name  nvarchar(60)   NOT NULL,
        old_value   nvarchar(500)  NULL,
        new_value   nvarchar(500)  NULL,
        change_kind nvarchar(20)   NOT NULL,   /* 新規 / 変更 */
        applied_at  datetime2(0)   NULL
    );
    CREATE INDEX IX_t_spec_change_fetch ON dbo.t_spec_change(fetch_id);
END
GO

/* -----------------------------------------------------------
   m_pep : 調査が参照している PEP の現況
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_pep', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_pep
    (
        pep_no         int            NOT NULL CONSTRAINT PK_m_pep PRIMARY KEY,
        title          nvarchar(300)  NULL,
        status_name    nvarchar(40)   NULL,
        pep_type       nvarchar(40)   NULL,
        python_version nvarchar(60)   NULL,
        pep_url        nvarchar(300)  NULL,
        in_sources     bit            NOT NULL CONSTRAINT DF_m_pep_insrc DEFAULT(0),
        checked_at     datetime2(0)   NULL
    );
END
GO

/* -----------------------------------------------------------
   公開元マスタの初期投入（冪等）
   ----------------------------------------------------------- */
MERGE dbo.m_spec_source AS t
USING (VALUES
    (N'pypi',  N'PyPI JSON API',              N'Python Software Foundation',
     N'https://pypi.org/pypi/{package}/json', N'ライブラリ一覧（472 件）',
     N'各パッケージの最新版・公開日・対応 Python・ライセンスを取得する。調査時と同じ取得方法。', 1),
    (N'eol',   N'endoflife.date API',         N'endoflife.date',
     N'https://endoflife.date/api/python.json', N'Python ランタイム（7 件）',
     N'Python 各系列の最新パッチ・初回リリース・バグ修正終了・EOL を取得する。', 2),
    (N'pyorg', N'python.org Downloads API',   N'Python Software Foundation',
     N'https://www.python.org/api/v2/downloads/release/?is_published=true', N'Python ランタイム（最新パッチの裏取り）',
     N'公開済みリリースの一覧。endoflife.date の最新パッチと突き合わせる。', 3),
    (N'peps',  N'PEPs API',                   N'Python Software Foundation',
     N'https://peps.python.org/api/peps.json', N'PEP の現況',
     N'報告書が参照している PEP の状態（Final / Accepted 等）と対象 Python バージョンを取得する。', 4)
) AS s (source_code, source_name, publisher, base_url, target_name, description, sort_no)
ON t.source_code = s.source_code
WHEN MATCHED THEN UPDATE SET
    t.source_name = s.source_name,
    t.publisher   = s.publisher,
    t.base_url    = s.base_url,
    t.target_name = s.target_name,
    t.description = s.description,
    t.sort_no     = s.sort_no
WHEN NOT MATCHED THEN
    INSERT (source_code, source_name, publisher, base_url, target_name, description, sort_no)
    VALUES (s.source_code, s.source_name, s.publisher, s.base_url, s.target_name, s.description, s.sort_no);
GO

/* 未適用の差分を数えるビュー */
CREATE OR ALTER VIEW dbo.v_spec_change_summary AS
SELECT  f.fetch_id,
        f.run_id,
        f.source_code,
        s.source_name,
        f.started_at,
        f.result_name,
        f.item_count,
        COUNT(c.change_id)                                            AS change_count,
        SUM(CASE WHEN c.applied_at IS NULL THEN 1 ELSE 0 END)         AS pending_count
FROM    dbo.t_spec_fetch f
        INNER JOIN dbo.m_spec_source s ON s.source_code = f.source_code
        LEFT JOIN dbo.t_spec_change c ON c.fetch_id = f.fetch_id
GROUP BY f.fetch_id, f.run_id, f.source_code, s.source_name, f.started_at, f.result_name, f.item_count;
GO

PRINT N'仕様更新機能のスキーマ作成完了';
GO
