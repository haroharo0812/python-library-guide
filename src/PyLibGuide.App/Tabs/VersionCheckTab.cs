using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Data;
using PyLibGuide.Core.Models;

namespace PyLibGuide.App.Tabs;

/// <summary>
/// ⑤ 最新版チェック。調査時の版数と、いまの PyPI の版数を突き合わせる。
/// 調査結果が今も通用するかを確かめるためのタブ。
/// </summary>
internal sealed class VersionCheckTab : TabBase
{
    private readonly ComboBox _target = new();
    private readonly NumericUpDown _parallel = new();
    private readonly Button _run = UiTheme.PrimaryButton("照会を開始", 120);
    private readonly Button _cancel = UiTheme.PrimaryButton("中止", 80);
    private readonly Button _save = UiTheme.PrimaryButton("結果を保存", 110);
    private readonly ProgressBar _progress = new();
    private readonly Label _status = new();
    private readonly Label _summary = new();
    private readonly DataGridView _grid = new();

    private CancellationTokenSource? _cts;
    private readonly List<VersionCheckResult> _results = [];
    private Guid _runId = Guid.Empty;

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10),
            BackColor = Color.White,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        // 説明
        var note = new Label
        {
            Dock = DockStyle.Fill,
            Font = UiTheme.Base,
            ForeColor = UiTheme.Gray,
            Text = "調査時（2026-09-19）の版数と、現在の PyPI 公式 JSON API の版数を突き合わせます。"
                 + Environment.NewLine
                 + "インターネット接続が必要です。社内プロキシ環境では HTTPS_PROXY 環境変数の設定が要ります。",
        };
        var notePanel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.SubBg, Padding = new Padding(10, 6, 10, 6) };
        notePanel.Controls.Add(note);
        root.Controls.Add(notePanel, 0, 0);

        // 操作
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        bar.Controls.Add(NewLabel("対象"));
        _target.Width = 260;
        _target.DropDownStyle = ComboBoxStyle.DropDownList;
        bar.Controls.Add(_target);

        bar.Controls.Add(NewLabel("同時実行数"));
        _parallel.Minimum = 1;
        _parallel.Maximum = 16;
        _parallel.Value = 8;
        _parallel.Width = 55;
        _parallel.Font = UiTheme.Base;
        _parallel.Margin = new Padding(3, 3, 3, 3);
        bar.Controls.Add(_parallel);

        _run.Margin = new Padding(14, 1, 4, 0);
        _run.Click += async (_, _) => await RunAsync();
        bar.Controls.Add(_run);

        _cancel.Margin = new Padding(4, 1, 4, 0);
        _cancel.Enabled = false;
        _cancel.Click += (_, _) => _cts?.Cancel();
        bar.Controls.Add(_cancel);

        _save.Margin = new Padding(4, 1, 4, 0);
        _save.Enabled = false;
        _save.Click += (_, _) => SaveResults();
        bar.Controls.Add(_save);

        root.Controls.Add(bar, 0, 1);

        _progress.Dock = DockStyle.Fill;
        _progress.Style = ProgressBarStyle.Continuous;
        _progress.Margin = new Padding(0, 2, 0, 2);
        root.Controls.Add(_progress, 0, 2);

        var statusPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        _status.Dock = DockStyle.Fill;
        _status.Font = UiTheme.Base;
        _status.ForeColor = UiTheme.Gray;
        _summary.Dock = DockStyle.Fill;
        _summary.Font = UiTheme.Bold;
        _summary.ForeColor = UiTheme.Navy;
        statusPanel.Controls.Add(_status, 0, 0);
        statusPanel.Controls.Add(_summary, 1, 0);
        root.Controls.Add(statusPanel, 0, 3);

        UiTheme.Style(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(NewCol("pkg", "パッケージ名", 190));
        _grid.Columns.Add(NewCol("old", "調査時の版数", 120));
        _grid.Columns.Add(NewCol("new", "現在の版数", 120));
        _grid.Columns.Add(NewCol("rel", "現在版の公開日", 120));
        _grid.Columns.Add(NewCol("st", "判定", 120));
        _grid.Columns.Add(NewCol("msg", "備考", 460));
        _grid.Columns["pkg"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _grid.Columns["old"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _grid.Columns["new"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _grid.CellFormatting += OnCellFormatting;
        root.Controls.Add(_grid, 0, 4);
    }

    private static Label NewLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(6, 6, 3, 0),
        Font = UiTheme.Base,
    };

    private static DataGridViewTextBoxColumn NewCol(string name, string header, int width) => new()
    {
        Name = name,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.Automatic,
    };

    protected override void LoadData()
    {
        var selected = _target.SelectedIndex;
        _target.Items.Clear();
        _target.Items.Add("主要ライブラリのみ（30 件・短時間）");
        _target.Items.Add("全 472 件");
        foreach (var c in Services.Repository.GetCategoryNames())
        {
            _target.Items.Add("分類：" + c);
        }
        _target.SelectedIndex = selected >= 0 && selected < _target.Items.Count ? selected : 0;

        var runs = Services.Repository.GetVersionCheckRuns();
        _status.Text = runs.Count == 0
            ? "まだ照会していません。"
            : $"直近の照会 {runs[0].CheckedAt:yyyy-MM-dd HH:mm}　{runs[0].Total} 件中 {runs[0].Updated} 件に新しい版";
    }

    /// <summary>「主要ライブラリ」の定義。報告書で章立てして扱ったものから選ぶ。</summary>
    private static readonly string[] KeyPackages =
    [
        "pip", "uv", "poetry", "setuptools",
        "numpy", "pandas", "polars", "pyarrow", "duckdb", "scipy",
        "matplotlib", "plotly",
        "scikit-learn", "lightgbm", "xgboost", "optuna", "mlflow",
        "torch", "transformers", "tensorflow", "onnxruntime",
        "anthropic", "openai", "langgraph", "mcp",
        "django", "fastapi", "flask", "streamlit",
        "pytest", "ruff", "mypy",
    ];

    private List<LibraryRow> ResolveTargets()
    {
        var repo = Services.Repository;
        return _target.SelectedIndex switch
        {
            0 => [.. repo.GetLibraries().Where(l => KeyPackages.Contains(l.PackageName, StringComparer.OrdinalIgnoreCase))],
            1 => repo.GetLibraries(),
            _ => repo.GetLibraries(new LibraryFilter
            {
                CategoryName = ((string)_target.SelectedItem!)["分類：".Length..],
            }),
        };
    }

    private async Task RunAsync()
    {
        List<LibraryRow> targets;
        try
        {
            targets = ResolveTargets();
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "対象の取得に失敗しました");
            return;
        }

        if (targets.Count == 0)
        {
            MessageBox.Show(this, "対象がありません。", "最新版チェック", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (targets.Count > 100)
        {
            var ok = MessageBox.Show(this,
                $"{targets.Count:N0} 件を PyPI へ照会します。数分かかる場合があります。続行しますか。",
                "最新版チェック", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (ok != DialogResult.OK) { return; }
        }

        _cts = new CancellationTokenSource();
        SetRunning(true);
        _results.Clear();
        _grid.Rows.Clear();
        _progress.Value = 0;
        _progress.Maximum = targets.Count;
        _runId = Guid.NewGuid();

        var done = 0;
        try
        {
            using var client = Services.CreatePyPiClient();
            var gate = new SemaphoreSlim((int)_parallel.Value);

            var tasks = targets.Select(async lib =>
            {
                await gate.WaitAsync(_cts.Token).ConfigureAwait(false);
                try
                {
                    var result = await client.CheckAsync(lib.PackageName, lib.LatestVersion, _cts.Token)
                                             .ConfigureAwait(false);
                    var n = Interlocked.Increment(ref done);
                    // UI 更新は必ず UI スレッドへ戻す
                    BeginInvoke(() => AddResult(result, n, targets.Count));
                    return result;
                }
                finally
                {
                    gate.Release();
                }
            }).ToList();

            var all = await Task.WhenAll(tasks).ConfigureAwait(true);
            _results.AddRange(all.Where(r => !_results.Any(x => x.PackageName == r.PackageName)));
            UpdateSummary();
            _save.Enabled = _results.Count > 0;
            _status.Text = $"照会完了　{_results.Count:N0} 件";
        }
        catch (OperationCanceledException)
        {
            _status.Text = $"中止しました（{done:N0} 件まで実行）";
            _save.Enabled = _results.Count > 0;
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "照会に失敗しました");
        }
        finally
        {
            SetRunning(false);
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void AddResult(VersionCheckResult r, int done, int total)
    {
        if (!_results.Any(x => x.PackageName == r.PackageName)) { _results.Add(r); }

        _grid.Rows.Add(
            r.PackageName,
            r.OldVersion ?? "—",
            r.NewVersion ?? "—",
            r.ReleasedOn?.ToString("yyyy-MM-dd") ?? "—",
            r.StatusName,
            r.Message ?? "");

        _progress.Value = Math.Min(done, _progress.Maximum);
        _status.Text = $"照会中… {done:N0} / {total:N0}";
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var same = _results.Count(r => r.StatusName == CheckStatus.Same);
        var upd = _results.Count(r => r.StatusName == CheckStatus.Updated);
        var old = _results.Count(r => r.StatusName == CheckStatus.Older);
        var ng = _results.Count(r => r.StatusName is CheckStatus.NotFound or CheckStatus.Error);
        _summary.Text = $"一致 {same}　新しい版あり {upd}　調査時より古い {old}　取得できず {ng}";
    }

    private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count) { return; }
        if (_grid.Columns[e.ColumnIndex].Name != "st") { return; }

        var value = _grid.Rows[e.RowIndex].Cells["st"].Value as string;
        e.CellStyle!.Font = UiTheme.Bold;
        e.CellStyle.ForeColor = value switch
        {
            CheckStatus.Same => UiTheme.Ok,
            CheckStatus.Updated => UiTheme.Danger,
            CheckStatus.Older => UiTheme.Warn,
            _ => UiTheme.Gray,
        };
    }

    private void SetRunning(bool running)
    {
        _run.Enabled = !running;
        _cancel.Enabled = running;
        _target.Enabled = !running;
        _parallel.Enabled = !running;
        if (running) { _save.Enabled = false; }
    }

    private void SaveResults()
    {
        try
        {
            using var _ = new WaitCursorScope();
            Services.Repository.SaveVersionChecks(_runId, _results);
            MessageBox.Show(this,
                $"{_results.Count:N0} 件の照会結果を保存しました。{Environment.NewLine}"
                + "② ライブラリ一覧 の「再取得」列と「差異ありのみ」絞り込みに反映されます。",
                "保存", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _save.Enabled = false;
            LoadData();
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "保存に失敗しました");
        }
    }
}
