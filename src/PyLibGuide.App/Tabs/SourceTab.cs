using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.Services;

namespace PyLibGuide.App.Tabs;

/// <summary>⑦ 出典一覧（74 件）。URL を開く／HTTP 疎通をやり直す。</summary>
internal sealed class SourceTab : TabBase
{
    private readonly ComboBox _category = new();
    private readonly TextBox _keyword = new();
    private readonly Button _open = UiTheme.PrimaryButton("ブラウザで開く", 130);
    private readonly Button _check = UiTheme.PrimaryButton("疎通を確認", 110);
    private readonly Button _cancel = UiTheme.PrimaryButton("中止", 80);
    private readonly ProgressBar _progress = new();
    private readonly Label _count = new();
    private readonly DataGridView _grid = new();

    private List<SourceRow> _all = [];
    private List<SourceRow> _rows = [];
    private CancellationTokenSource? _cts;

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10),
            BackColor = Color.White,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        bar.Controls.Add(NewLabel("分類"));
        _category.Width = 170;
        _category.DropDownStyle = ComboBoxStyle.DropDownList;
        _category.SelectedIndexChanged += (_, _) => ApplyFilter();
        bar.Controls.Add(_category);

        bar.Controls.Add(NewLabel("検索"));
        _keyword.Width = 250;
        _keyword.Font = UiTheme.Base;
        _keyword.PlaceholderText = "タイトル・URL";
        _keyword.TextChanged += (_, _) => ApplyFilter();
        bar.Controls.Add(_keyword);

        _open.Margin = new Padding(14, 1, 4, 0);
        _open.Click += (_, _) => OpenSelected();
        bar.Controls.Add(_open);

        _check.Margin = new Padding(4, 1, 4, 0);
        _check.Click += async (_, _) => await CheckAsync();
        bar.Controls.Add(_check);

        _cancel.Margin = new Padding(4, 1, 4, 0);
        _cancel.Enabled = false;
        _cancel.Click += (_, _) => _cts?.Cancel();
        bar.Controls.Add(_cancel);

        _count.AutoSize = true;
        _count.Margin = new Padding(14, 7, 0, 0);
        _count.Font = UiTheme.Bold;
        _count.ForeColor = UiTheme.Navy;
        bar.Controls.Add(_count);

        root.Controls.Add(bar, 0, 0);

        _progress.Dock = DockStyle.Fill;
        _progress.Style = ProgressBarStyle.Continuous;
        _progress.Margin = new Padding(0, 2, 0, 2);
        root.Controls.Add(_progress, 0, 1);

        UiTheme.Style(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(NewCol("no", "No", 46));
        _grid.Columns.Add(NewCol("cat", "分類", 130));
        _grid.Columns.Add(NewCol("title", "タイトル", 430));
        _grid.Columns.Add(NewCol("url", "URL", 560));
        _grid.Columns.Add(NewCol("orig", "調査時", 90));
        _grid.Columns.Add(NewCol("now", "再確認", 130));
        _grid.Columns["url"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) { OpenSelected(); } };
        _grid.CellFormatting += OnCellFormatting;
        root.Controls.Add(_grid, 0, 2);
    }

    private static Label NewLabel(string text) => new()
    {
        Text = text, AutoSize = true, Margin = new Padding(6, 7, 3, 0), Font = UiTheme.Base,
    };

    private static DataGridViewTextBoxColumn NewCol(string name, string header, int width) => new()
    {
        Name = name, HeaderText = header, Width = width, SortMode = DataGridViewColumnSortMode.Automatic,
    };

    protected override void LoadData()
    {
        _all = Services.Repository.GetSources();

        var selected = _category.SelectedItem as string;
        _category.Items.Clear();
        _category.Items.Add("(すべて)");
        foreach (var c in _all.Select(s => s.CategoryName).Distinct()) { _category.Items.Add(c); }
        _category.SelectedIndex = selected is not null && _category.Items.Contains(selected)
            ? _category.Items.IndexOf(selected) : 0;

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (!Loaded) { return; }
        var kw = _keyword.Text.Trim();
        _rows = [.. _all.Where(s =>
            (_category.SelectedIndex <= 0 || s.CategoryName == (string)_category.SelectedItem!)
            && (kw.Length == 0
                || s.Title.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || s.Url.Contains(kw, StringComparison.OrdinalIgnoreCase)))];

        _grid.Rows.Clear();
        foreach (var s in _rows)
        {
            _grid.Rows.Add(s.SeqNo, s.CategoryName, s.Title, s.Url,
                s.CheckedNote ?? "—",
                s.LastStatus is null ? "" : $"{s.LastStatus}（{s.LastChecked:MM-dd HH:mm}）");
        }
        _count.Text = $"{_rows.Count} / {_all.Count} 件";
    }

    private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _rows.Count) { return; }
        if (_grid.Columns[e.ColumnIndex].Name != "now") { return; }
        var status = _rows[e.RowIndex].LastStatus;
        if (status is null) { return; }
        e.CellStyle!.Font = UiTheme.Bold;
        e.CellStyle.ForeColor = LinkChecker.IsSuccess(status) ? UiTheme.Ok : UiTheme.Danger;
    }

    private void OpenSelected()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _rows.Count) { return; }
        var url = _rows[_grid.CurrentRow.Index].Url;
        try
        {
            // 既定のブラウザで開く
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "ブラウザを開けませんでした");
        }
    }

    private async Task CheckAsync()
    {
        if (_rows.Count == 0) { return; }
        var ok = MessageBox.Show(this,
            $"表示中の {_rows.Count} 件について HTTP 疎通を確認します。続行しますか。",
            "疎通確認", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (ok != DialogResult.OK) { return; }

        _cts = new CancellationTokenSource();
        _check.Enabled = false;
        _cancel.Enabled = true;
        _progress.Value = 0;
        _progress.Maximum = _rows.Count;

        var done = 0;
        try
        {
            using var checker = Services.CreateLinkChecker();
            var gate = new SemaphoreSlim(6);
            var targets = _rows.ToList();

            var tasks = targets.Select(async (src, index) =>
            {
                await gate.WaitAsync(_cts.Token).ConfigureAwait(false);
                try
                {
                    var status = await checker.CheckAsync(src.Url, _cts.Token).ConfigureAwait(false);
                    Services.Repository.UpdateSourceStatus(src.SourceId, status);
                    var n = Interlocked.Increment(ref done);
                    BeginInvoke(() =>
                    {
                        if (index < _grid.Rows.Count)
                        {
                            _grid.Rows[index].Cells["now"].Value =
                                status is null ? "到達できず" : $"{status}（{DateTime.Now:MM-dd HH:mm}）";
                            _grid.Rows[index].Cells["now"].Style.Font = UiTheme.Bold;
                            _grid.Rows[index].Cells["now"].Style.ForeColor =
                                LinkChecker.IsSuccess(status) ? UiTheme.Ok : UiTheme.Danger;
                        }
                        _progress.Value = Math.Min(n, _progress.Maximum);
                        _count.Text = $"確認中… {n} / {targets.Count}";
                    });
                }
                finally
                {
                    gate.Release();
                }
            }).ToList();

            await Task.WhenAll(tasks).ConfigureAwait(true);
            LoadData();
            MessageBox.Show(this, $"{done} 件の疎通確認が完了しました。", "疎通確認",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            _count.Text = $"中止しました（{done} 件まで実行）";
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "疎通確認に失敗しました");
        }
        finally
        {
            _check.Enabled = true;
            _cancel.Enabled = false;
            _cts?.Dispose();
            _cts = null;
        }
    }
}
