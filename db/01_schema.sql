/* ===========================================================
   Python 最新ライブラリ調査 ビューア  スキーマ定義
   対象 : SQL Server 2022 Express (.\SQLEXPRESS)
   実行 : sqlcmd -S .\SQLEXPRESS -E -f 65001 -i db\01_schema.sql
   備考 : 冪等。既存データは 02_reset.sql で消す。
   =========================================================== */
SET NOCOUNT ON;
GO

IF DB_ID(N'PyLibGuideDb') IS NULL
BEGIN
    CREATE DATABASE [PyLibGuideDb];
END
GO

/* SQL Server Express は新しい DB を AUTO_CLOSE ON で作る。使っていない間に DB が閉じ、
   アプリを起動するたびに開き直して数秒遅れるので OFF にする（既にある DB にも効く） */
IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'PyLibGuideDb' AND is_auto_close_on = 1)
    ALTER DATABASE [PyLibGuideDb] SET AUTO_CLOSE OFF;
GO

ALTER DATABASE [PyLibGuideDb] SET RECOVERY SIMPLE WITH NO_WAIT;
GO

USE [PyLibGuideDb];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* -----------------------------------------------------------
   m_survey : 調査そのもののメタ情報（1 行のみ）
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_survey', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_survey
    (
        survey_id        int            NOT NULL CONSTRAINT PK_m_survey PRIMARY KEY,
        doc_no           nvarchar(50)   NOT NULL,
        doc_version      nvarchar(20)   NOT NULL,
        issued_on        date           NOT NULL,
        base_date        date           NOT NULL,
        target_env       nvarchar(200)  NOT NULL,
        confidentiality  nvarchar(50)   NOT NULL,
        library_count    int            NOT NULL CONSTRAINT DF_m_survey_lib DEFAULT(0),
        source_count     int            NOT NULL CONSTRAINT DF_m_survey_src DEFAULT(0),
        imported_at      datetime2(0)   NOT NULL CONSTRAINT DF_m_survey_imp DEFAULT(SYSDATETIME()),
        source_file      nvarchar(500)  NULL
    );
END
GO

/* -----------------------------------------------------------
   m_category : ライブラリの分類（29 件）
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_category', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_category
    (
        category_id   int            NOT NULL CONSTRAINT PK_m_category PRIMARY KEY IDENTITY(1,1),
        category_name nvarchar(100)  NOT NULL CONSTRAINT UQ_m_category_name UNIQUE,
        sort_no       int            NOT NULL CONSTRAINT DF_m_category_sort DEFAULT(0)
    );
END
GO

/* -----------------------------------------------------------
   m_library : ライブラリ一覧（472 件）
   ※ Excel「10_ライブラリ一覧」の型付き表現
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_library', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_library
    (
        library_id      int            NOT NULL CONSTRAINT PK_m_library PRIMARY KEY IDENTITY(1,1),
        seq_no          int            NOT NULL,
        package_name    nvarchar(120)  NOT NULL CONSTRAINT UQ_m_library_pkg UNIQUE,
        category_id     int            NOT NULL CONSTRAINT FK_m_library_cat REFERENCES dbo.m_category(category_id),
        latest_version  nvarchar(60)   NOT NULL,
        released_on     date           NULL,
        requires_python nvarchar(120)  NULL,
        license_name    nvarchar(200)  NULL,
        windows_note    nvarchar(60)   NOT NULL CONSTRAINT DF_m_library_win DEFAULT(N'—'),
        is_stale        bit            NOT NULL CONSTRAINT DF_m_library_stale DEFAULT(0),
        description     nvarchar(1000) NULL,
        /* PyPI 再取得で更新される列 */
        checked_version nvarchar(60)   NULL,
        checked_at      datetime2(0)   NULL,
        check_status    nvarchar(30)   NULL
    );
    CREATE INDEX IX_m_library_cat  ON dbo.m_library(category_id) INCLUDE(package_name);
    CREATE INDEX IX_m_library_win  ON dbo.m_library(windows_note);
    CREATE INDEX IX_m_library_rel  ON dbo.m_library(released_on);
END
GO

/* -----------------------------------------------------------
   m_runtime : Python ランタイム一覧（7 件）
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_runtime', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_runtime
    (
        runtime_id     int            NOT NULL CONSTRAINT PK_m_runtime PRIMARY KEY IDENTITY(1,1),
        series         nvarchar(20)   NOT NULL CONSTRAINT UQ_m_runtime_series UNIQUE,
        latest_patch   nvarchar(40)   NULL,
        first_release  nvarchar(40)   NULL,
        bugfix_end     nvarchar(40)   NULL,
        eol            nvarchar(40)   NULL,
        status_name    nvarchar(60)   NULL,
        spec0_drop     nvarchar(60)   NULL,
        free_threaded  nvarchar(60)   NULL,
        remarks        nvarchar(600)  NULL,
        confidence     nvarchar(20)   NULL,
        sort_no        int            NOT NULL CONSTRAINT DF_m_runtime_sort DEFAULT(0)
    );
END
GO

/* -----------------------------------------------------------
   m_source : 出典一覧（74 件）
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_source', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_source
    (
        source_id     int            NOT NULL CONSTRAINT PK_m_source PRIMARY KEY IDENTITY(1,1),
        seq_no        int            NOT NULL,
        category_name nvarchar(60)   NOT NULL,
        title         nvarchar(300)  NOT NULL,
        url           nvarchar(500)  NOT NULL,
        checked_note  nvarchar(60)   NULL,
        last_status   int            NULL,
        last_checked  datetime2(0)   NULL
    );
    CREATE INDEX IX_m_source_cat ON dbo.m_source(category_name);
END
GO

/* -----------------------------------------------------------
   m_sheet / m_sheet_column / t_sheet_cell
   Excel の各シートを汎用に保持する（パラメータ参照タブ用）
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_sheet', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_sheet
    (
        sheet_id    int            NOT NULL CONSTRAINT PK_m_sheet PRIMARY KEY IDENTITY(1,1),
        sheet_name  nvarchar(80)   NOT NULL CONSTRAINT UQ_m_sheet_name UNIQUE,
        sheet_title nvarchar(200)  NULL,
        sheet_note  nvarchar(600)  NULL,
        row_count   int            NOT NULL CONSTRAINT DF_m_sheet_rows DEFAULT(0),
        sort_no     int            NOT NULL CONSTRAINT DF_m_sheet_sort DEFAULT(0)
    );
END
GO

IF OBJECT_ID(N'dbo.m_sheet_column', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_sheet_column
    (
        sheet_id    int            NOT NULL CONSTRAINT FK_m_sheet_column_sheet REFERENCES dbo.m_sheet(sheet_id),
        col_no      int            NOT NULL,
        header_name nvarchar(120)  NOT NULL,
        width_hint  int            NOT NULL CONSTRAINT DF_m_sheet_column_w DEFAULT(120),
        CONSTRAINT PK_m_sheet_column PRIMARY KEY (sheet_id, col_no)
    );
END
GO

IF OBJECT_ID(N'dbo.t_sheet_cell', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.t_sheet_cell
    (
        sheet_id   int            NOT NULL,
        row_no     int            NOT NULL,
        col_no     int            NOT NULL,
        cell_value nvarchar(2000) NULL,
        CONSTRAINT PK_t_sheet_cell PRIMARY KEY (sheet_id, row_no, col_no),
        CONSTRAINT FK_t_sheet_cell_sheet FOREIGN KEY (sheet_id) REFERENCES dbo.m_sheet(sheet_id)
    );
END
GO

/* -----------------------------------------------------------
   m_starter_set / m_starter_item : 用途別スターターセット
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.m_starter_set', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_starter_set
    (
        set_id       int            NOT NULL CONSTRAINT PK_m_starter_set PRIMARY KEY IDENTITY(1,1),
        set_code     nvarchar(10)   NOT NULL CONSTRAINT UQ_m_starter_set_code UNIQUE,
        purpose      nvarchar(120)  NOT NULL,
        gpu_note     nvarchar(40)   NULL,
        remarks      nvarchar(600)  NULL,
        sort_no      int            NOT NULL CONSTRAINT DF_m_starter_set_sort DEFAULT(0)
    );
END
GO

IF OBJECT_ID(N'dbo.m_starter_item', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.m_starter_item
    (
        set_id       int            NOT NULL CONSTRAINT FK_m_starter_item_set REFERENCES dbo.m_starter_set(set_id),
        item_no      int            NOT NULL,
        package_name nvarchar(120)  NOT NULL,
        is_dev       bit            NOT NULL CONSTRAINT DF_m_starter_item_dev DEFAULT(0),
        extra_note   nvarchar(300)  NULL,
        CONSTRAINT PK_m_starter_item PRIMARY KEY (set_id, item_no)
    );
END
GO

/* -----------------------------------------------------------
   t_version_check : PyPI 最新版チェックの履歴
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.t_version_check', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.t_version_check
    (
        check_id     bigint         NOT NULL CONSTRAINT PK_t_version_check PRIMARY KEY IDENTITY(1,1),
        run_id       uniqueidentifier NOT NULL,
        checked_at   datetime2(0)   NOT NULL CONSTRAINT DF_t_version_check_at DEFAULT(SYSDATETIME()),
        package_name nvarchar(120)  NOT NULL,
        old_version  nvarchar(60)   NULL,
        new_version  nvarchar(60)   NULL,
        released_on  date           NULL,
        status_name  nvarchar(30)   NOT NULL,
        message      nvarchar(500)  NULL
    );
    CREATE INDEX IX_t_version_check_run ON dbo.t_version_check(run_id, package_name);
END
GO

/* -----------------------------------------------------------
   t_import_log : 取込の実行ログ
   ----------------------------------------------------------- */
IF OBJECT_ID(N'dbo.t_import_log', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.t_import_log
    (
        log_id      bigint         NOT NULL CONSTRAINT PK_t_import_log PRIMARY KEY IDENTITY(1,1),
        started_at  datetime2(0)   NOT NULL,
        finished_at datetime2(0)   NULL,
        source_file nvarchar(500)  NULL,
        result_name nvarchar(30)   NOT NULL,
        detail      nvarchar(2000) NULL
    );
END
GO

/* -----------------------------------------------------------
   ビュー : 一覧表示用（分類名を解決済み）
   ----------------------------------------------------------- */
CREATE OR ALTER VIEW dbo.v_library AS
SELECT  l.library_id,
        l.seq_no,
        l.package_name,
        c.category_name,
        l.latest_version,
        l.released_on,
        l.requires_python,
        l.license_name,
        l.windows_note,
        l.is_stale,
        l.description,
        l.checked_version,
        l.checked_at,
        l.check_status,
        CASE WHEN l.checked_version IS NULL THEN N'未確認'
             WHEN l.checked_version = l.latest_version THEN N'一致'
             ELSE N'差異あり' END AS version_diff
FROM    dbo.m_library l
        INNER JOIN dbo.m_category c ON c.category_id = l.category_id;
GO

/* 分類別の集計（ダッシュボード用） */
CREATE OR ALTER VIEW dbo.v_category_summary AS
SELECT  c.category_id,
        c.category_name,
        c.sort_no,
        COUNT(l.library_id)                                                   AS library_count,
        SUM(CASE WHEN l.windows_note = N'Windows専用'        THEN 1 ELSE 0 END) AS win_only_count,
        SUM(CASE WHEN l.windows_note = N'WSL/別環境推奨'      THEN 1 ELSE 0 END) AS wsl_count,
        SUM(CASE WHEN l.windows_note = N'外部依存/ビルド注意' THEN 1 ELSE 0 END) AS ext_dep_count,
        SUM(CASE WHEN l.is_stale = 1 THEN 1 ELSE 0 END)                        AS stale_count
FROM    dbo.m_category c
        LEFT JOIN dbo.m_library l ON l.category_id = c.category_id
GROUP BY c.category_id, c.category_name, c.sort_no;
GO

PRINT N'PyLibGuideDb スキーマ作成完了';
GO
