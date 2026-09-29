using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Data;

namespace PyLibGuide.App.Tabs;

/// <summary>⑧ データ取込。DB 準備とパラメータシートの取り込み、原典ファイルを開く導線。</summary>
internal sealed class ImportTab : TabBase
{
    private readonly TextBox _sheetPath = new();
    private readonly Button _browse = UiTheme.PrimaryButton("参照…", 80);
    private readonly Button _prepare = UiTheme.PrimaryButton("① データベースを準備", 180);
    private readonly Button _import = UiTheme.PrimaryButton("② パラメータシートを取り込む", 220);
    private readonly Button _openXlsx = UiTheme.PrimaryButton("パラメータシートを開く", 180);
    private readonly Button _openDocx = UiTheme.PrimaryButton("報告書(Word)を開く", 160);
    private readonly Button _openHtml = UiTheme.PrimaryButton("報告書(HTML)を開く", 160);
    private readonly Label _connection = new();
    private readonly RichTextBox _log = new();
    private readonly DataGridView _history = new();

    internal event EventHandler? Imported;

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(12),
            BackColor = Color.White,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));   // 接続状態
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));   // ファイル
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));   // 取込ボタン
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));   // 原典を開く
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));   // ログ見出し
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));    // ログ
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));    // 履歴
        Controls.Add(root);

        // 接続状態
        var connPanel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.SubBg, Padding = new Padding(10, 6, 10, 6) };
        _connection.Dock = DockStyle.Fill;
        _connection.Font = UiTheme.Base;
        _connection.TextAlign = ContentAlignment.MiddleLeft;
        connPanel.Controls.Add(_connection);
        root.Controls.Add(connPanel, 0, 0);

        // ファイル選択
        var fileBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        fileBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        fileBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fileBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        fileBar.Controls.Add(new Label
        {
            Text = "パラメータシート",
            Dock = DockStyle.Fill,
            Font = UiTheme.Base,
            TextAlign = ContentAlignment.MiddleLeft,
        }, 0, 0);
        _sheetPath.Dock = DockStyle.Fill;
        _sheetPath.Font = UiTheme.Base;
        fileBar.Controls.Add(_sheetPath, 1, 0);
        _browse.Dock = DockStyle.Fill;
        _browse.Click += (_, _) => Browse();
        fileBar.Controls.Add(_browse, 2, 0);
        root.Controls.Add(fileBar, 0, 1);

        // 取込ボタン
        var actionBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        _prepare.Margin = new Padding(0, 6, 8, 0);
        _prepare.Click += (_, _) => PrepareDatabase();
        actionBar.Controls.Add(_prepare);
        _import.Margin = new Padding(0, 6, 8, 0);
        _import.Click += (_, _) => RunImport();
        actionBar.Controls.Add(_import);
        root.Controls.Add(actionBar, 0, 2);

        // 原典を開く
        var openBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        _openXlsx.Margin = new Padding(0, 4, 8, 0);
        _openXlsx.Click += (_, _) => OpenFile(Services.Settings.ParameterSheetPath, "パラメータシート");
        openBar.Controls.Add(_openXlsx);
        _openDocx.Margin = new Padding(0, 4, 8, 0);
        _openDocx.Click += (_, _) => OpenFile(Services.Settings.ReportDocxPath, "報告書(Word)");
        openBar.Controls.Add(_openDocx);
        _openHtml.Margin = new Padding(0, 4, 8, 0);
        _openHtml.Click += (_, _) => OpenFile(Services.Settings.ReportHtmlPath, "報告書(HTML)");
        openBar.Controls.Add(_openHtml);
        root.Controls.Add(openBar, 0, 3);

        var logCap = UiTheme.SectionLabel("実行ログ");
        logCap.Dock = DockStyle.Fill;
        root.Controls.Add(logCap, 0, 4);

        _log.Dock = DockStyle.Fill;
        _log.ReadOnly = true;
        _log.BorderStyle = BorderStyle.FixedSingle;
        _log.BackColor = Color.White;
        _log.Font = UiTheme.Mono;
        _log.DetectUrls = false;
        root.Controls.Add(_log, 0, 5);

        var historyPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        historyPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        historyPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var hCap = UiTheme.SectionLabel("取込履歴");
        hCap.Dock = DockStyle.Fill;
        historyPanel.Controls.Add(hCap, 0, 0);

        UiTheme.Style(_history);
        _history.Dock = DockStyle.Fill;
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "start", HeaderText = "開始", Width = 140, SortMode = DataGridViewColumnSortMode.NotSortable });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "end", HeaderText = "終了", Width = 140, SortMode = DataGridViewColumnSortMode.NotSortable });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "result", HeaderText = "結果", Width = 70, SortMode = DataGridViewColumnSortMode.NotSortable });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "detail", HeaderText = "内容", Width = 560, SortMode = DataGridViewColumnSortMode.NotSortable });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "file", HeaderText = "取込元", Width = 420, SortMode = DataGridViewColumnSortMode.NotSortable });
        historyPanel.Controls.Add(_history, 0, 1);
        root.Controls.Add(historyPanel, 0, 6);
    }

    protected override void LoadData()
    {
        _sheetPath.Text = Services.Settings.ParameterSheetPath;

        var (ok, msg) = Services.Factory.TestConnection();
        _connection.Text = msg;
        _connection.ForeColor = ok ? UiTheme.Ok : UiTheme.Danger;

        _openXlsx.Enabled = File.Exists(Services.Settings.ParameterSheetPath);
        _openDocx.Enabled = File.Exists(Services.Settings.ReportDocxPath);
        _openHtml.Enabled = File.Exists(Services.Settings.ReportHtmlPath);

        LoadHistory();
    }

    private void LoadHistory()
    {
        _history.Rows.Clear();
        try
        {
            foreach (var (started, finished, result, detail, file) in Services.Repository.GetImportLogs())
            {
                var i = _history.Rows.Add(
                    started.ToString("yyyy-MM-dd HH:mm:ss"),
                    finished?.ToString("yyyy-MM-dd HH:mm:ss") ?? "",
                    result,
                    detail ?? "",
                    file ?? "");
                if (result != "成功")
                {
                    _history.Rows[i].DefaultCellStyle.ForeColor = UiTheme.Danger;
                }
            }
        }
        catch (Exception ex)
        {
            Log("取込履歴を読めませんでした: " + ex.Message);
        }
    }

    private void Browse()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "パラメータシートを選択",
            Filter = "Excel ブック (*.xlsx)|*.xlsx|すべてのファイル (*.*)|*.*",
            FileName = Path.GetFileName(_sheetPath.Text),
            InitialDirectory = SafeDirectory(_sheetPath.Text),
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _sheetPath.Text = dlg.FileName;
            Services.Settings.ParameterSheetPath = dlg.FileName;
            _openXlsx.Enabled = true;
        }
    }

    private static string SafeDirectory(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            return Directory.Exists(dir) ? dir! : Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        }
        catch
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        }
    }

    private void PrepareDatabase()
    {
        try
        {
            using var _ = new WaitCursorScope();
            var schema = AppSettings.FindUpwards(AppContext.BaseDirectory, Path.Combine("db", "01_schema.sql"));
            if (schema is null)
            {
                Log("db\\01_schema.sql が見つかりません。リポジトリ直下から実行してください。");
                return;
            }
            Log("スキーマ: " + schema);
            Log(Services.EnsureDatabase(schema));
            LoadData();
        }
        catch (Exception ex)
        {
            Log("失敗: " + ex.Message);
            ShowError(this, ex, "データベースの準備に失敗しました");
        }
    }

    private void RunImport()
    {
        var path = _sheetPath.Text.Trim();
        if (!File.Exists(path))
        {
            MessageBox.Show(this, "パラメータシートが見つかりません。パスを確認してください。",
                "取込", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var ok = MessageBox.Show(this,
            "取込は全件入れ替えです。現在のデータ（PyPI 再取得の結果を含む）は消えます。続行しますか。",
            "取込", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
        if (ok != DialogResult.OK) { return; }

        try
        {
            using var _ = new WaitCursorScope();
            _import.Enabled = false;
            Log("---- 取込開始 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ----");
            Log("取込元: " + path);

            var importer = Services.CreateImporter();
            importer.Progress = m => Log("  " + m);
            var result = importer.Import(path);

            Log($"完了（{result.Elapsed.TotalSeconds:F1} 秒）");
            Log($"  分類 {result.CategoryCount} / ライブラリ {result.LibraryCount} / ランタイム {result.RuntimeCount}");
            Log($"  出典 {result.SourceCount} / シート {result.SheetCount} / セル {result.CellCount:N0}");

            Services.Settings.ParameterSheetPath = path;
            LoadData();
            Imported?.Invoke(this, EventArgs.Empty);

            MessageBox.Show(this,
                $"取込が完了しました。{Environment.NewLine}ライブラリ {result.LibraryCount:N0} 件 / シート {result.SheetCount} 枚",
                "取込", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("失敗: " + ex.Message);
            ShowError(this, ex, "取込に失敗しました");
        }
        finally
        {
            _import.Enabled = true;
        }
    }

    private void OpenFile(string path, string label)
    {
        if (!File.Exists(path))
        {
            MessageBox.Show(this, $"{label} が見つかりません。{Environment.NewLine}{path}",
                "ファイルを開く", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError(this, ex, $"{label} を開けませんでした");
        }
    }

    private void Log(string message)
    {
        _log.AppendText(message + Environment.NewLine);
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }
}
