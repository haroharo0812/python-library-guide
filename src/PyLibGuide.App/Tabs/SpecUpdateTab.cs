using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.SpecUpdate;

namespace PyLibGuide.App.Tabs;

/// <summary>
/// ⑨ 仕様更新。公開元から最新仕様をダウンロードし、いまの内容との差分を出して反映する。
/// 取得と反映は分けてあり、差分を確認してから DB へ書き込む。
/// </summary>
internal sealed class SpecUpdateTab : TabBase
{
    private readonly DataGridView _sources = new();
    private readonly Button _probe = UiTheme.PrimaryButton("接続確認", 100);
    private readonly Button _fetch = UiTheme.PrimaryButton("選択した公開元から取得", 190);
    private readonly Button _fetchAll = UiTheme.PrimaryButton("すべて取得", 110);
    private readonly Button _cancel = UiTheme.PrimaryButton("中止", 80);
    private readonly Button _apply = UiTheme.PrimaryButton("差分を反映", 120);
    private readonly Button _openFolder = UiTheme.PrimaryButton("保存先を開く", 120);
    private readonly ProgressBar _progress = new();
    private readonly Label _status = new();
    private readonly Label _summary = new();
    private readonly DataGridView _changes = new();
    private readonly ComboBox _kindFilter = new();
    private readonly CheckBox _pendingOnly = new();

    private List<SpecSource> _sourceList = [];
    private List<SpecChange> _changeList = [];
    private CancellationTokenSource? _cts;

    internal event EventHandler? Applied;

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(10),
            BackColor = Color.White,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));    // 説明
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));    // 見出し
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));   // 公開元
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));    // 操作
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));    // 進捗
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));    // 差分の操作
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));    // 差分
        Controls.Add(root);

        // --- 説明 ---
        var notePanel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.SubBg, Padding = new Padding(10, 5, 10, 5) };
        notePanel.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Font = UiTheme.Base,
            ForeColor = UiTheme.Gray,
            Text = "各仕様の公開元から最新の内容をダウンロードし、いま保持している調査結果との差分を出します。"
                 + Environment.NewLine
                 + "取得した生データはファイルに残ります。差分は内容を確認したうえで［差分を反映］で DB へ書き込みます。",
        });
        root.Controls.Add(notePanel, 0, 0);

        // --- 公開元 ---
        var cap1 = UiTheme.SectionLabel("公開元（データソース）");
        cap1.Dock = DockStyle.Fill;
        root.Controls.Add(cap1, 0, 1);

        UiTheme.Style(_sources);
        _sources.Dock = DockStyle.Fill;
        _sources.MultiSelect = true;
        _sources.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _sources.Columns.Add(NewCol("code", "コード", 62));
        _sources.Columns.Add(NewCol("name", "公開元", 190));
        _sources.Columns.Add(NewCol("pub", "発行者", 190));
        _sources.Columns.Add(NewCol("target", "更新対象", 210));
        _sources.Columns.Add(NewCol("url", "URL", 380));
        _sources.Columns.Add(NewCol("last", "最終取得", 130));
        _sources.Columns.Add(NewCol("state", "状態", 190));
        _sources.Columns["url"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _sources.CellFormatting += OnSourceFormatting;
        _sources.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) { OpenSourceUrl(); } };
        root.Controls.Add(_sources, 0, 2);

        // --- 操作 ---
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        _probe.Margin = new Padding(0, 6, 6, 0);
        _probe.Click += async (_, _) => await ProbeAsync();
        bar.Controls.Add(_probe);

        _fetch.Margin = new Padding(0, 6, 6, 0);
        _fetch.Click += async (_, _) => await FetchAsync(selectedOnly: true);
        bar.Controls.Add(_fetch);

        _fetchAll.Margin = new Padding(0, 6, 6, 0);
        _fetchAll.Click += async (_, _) => await FetchAsync(selectedOnly: false);
        bar.Controls.Add(_fetchAll);

        _cancel.Margin = new Padding(0, 6, 16, 0);
        _cancel.Enabled = false;
        _cancel.Click += (_, _) => _cts?.Cancel();
        bar.Controls.Add(_cancel);

        _openFolder.Margin = new Padding(0, 6, 0, 0);
        _openFolder.Click += (_, _) => OpenSnapshotFolder();
        bar.Controls.Add(_openFolder);
        root.Controls.Add(bar, 0, 3);

        // --- 進捗 ---
        var progressPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        progressPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        progressPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        _progress.Dock = DockStyle.Fill;
        _progress.Style = ProgressBarStyle.Continuous;
        progressPanel.Controls.Add(_progress, 0, 0);
        _status.Dock = DockStyle.Fill;
        _status.Font = UiTheme.Base;
        _status.ForeColor = UiTheme.Gray;
        progressPanel.Controls.Add(_status, 0, 1);
        root.Controls.Add(progressPanel, 0, 4);

        // --- 差分の操作 ---
        var bar2 = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        bar2.Controls.Add(new Label { Text = "差分", AutoSize = true, Margin = new Padding(0, 7, 6, 0), Font = UiTheme.SubHeading, ForeColor = UiTheme.Blue });

        bar2.Controls.Add(new Label { Text = "種別", AutoSize = true, Margin = new Padding(10, 7, 4, 0), Font = UiTheme.Base });
        _kindFilter.DropDownStyle = ComboBoxStyle.DropDownList;
        _kindFilter.Width = 130;
        _kindFilter.Items.AddRange(["(すべて)", SpecTargetKind.Library, SpecTargetKind.Runtime, SpecTargetKind.Pep]);
        _kindFilter.SelectedIndex = 0;
        _kindFilter.SelectedIndexChanged += (_, _) => LoadChanges();
        bar2.Controls.Add(_kindFilter);

        _pendingOnly.Text = "未反映のみ";
        _pendingOnly.Checked = true;
        _pendingOnly.AutoSize = true;
        _pendingOnly.Margin = new Padding(12, 8, 12, 0);
        _pendingOnly.CheckedChanged += (_, _) => LoadChanges();
        bar2.Controls.Add(_pendingOnly);

        _apply.Margin = new Padding(0, 2, 12, 0);
        _apply.Click += (_, _) => ApplyChanges();
        bar2.Controls.Add(_apply);

        _summary.AutoSize = true;
        _summary.Margin = new Padding(6, 8, 0, 0);
        _summary.Font = UiTheme.Bold;
        _summary.ForeColor = UiTheme.Navy;
        bar2.Controls.Add(_summary);
        root.Controls.Add(bar2, 0, 5);

        // --- 差分一覧 ---
        UiTheme.Style(_changes);
        _changes.Dock = DockStyle.Fill;
        _changes.Columns.Add(NewCol("kind", "種別", 90));
        _changes.Columns.Add(NewCol("key", "対象", 200));
        _changes.Columns.Add(NewCol("field", "項目", 110));
        _changes.Columns.Add(NewCol("old", "いまの内容", 230));
        _changes.Columns.Add(NewCol("new", "公開元の内容", 230));
        _changes.Columns.Add(NewCol("chg", "区分", 70));
        _changes.Columns.Add(NewCol("src", "公開元", 80));
        _changes.Columns.Add(NewCol("applied", "反映", 130));
        _changes.Columns["key"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _changes.Columns["old"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _changes.Columns["new"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _changes.CellFormatting += OnChangeFormatting;
        root.Controls.Add(_changes, 0, 6);
    }

    private static DataGridViewTextBoxColumn NewCol(string name, string header, int width) => new()
    {
        Name = name,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.Automatic,
    };

    protected override void LoadData()
    {
        if (!Services.SpecRepository.IsReady())
        {
            _status.Text = "仕様更新機能のテーブルがありません。⑧ データ取込 で「① データベースを準備」を実行してください。";
            _status.ForeColor = UiTheme.Danger;
            SetEnabled(false);
            return;
        }
        SetEnabled(true);
        _status.ForeColor = UiTheme.Gray;

        _sourceList = Services.SpecRepository.GetSources();
        _sources.Rows.Clear();
        foreach (var s in _sourceList)
        {
            _sources.Rows.Add(
                s.SourceCode, s.SourceName, s.Publisher, s.TargetName, s.BaseUrl,
                s.LastFetchedAt?.ToString("yyyy-MM-dd HH:mm") ?? "—",
                s.LastNote ?? "");
        }
        if (_sources.Rows.Count > 0) { _sources.Rows[0].Selected = true; }

        LoadChanges();
    }

    private void SetEnabled(bool enabled)
    {
        _probe.Enabled = enabled;
        _fetch.Enabled = enabled;
        _fetchAll.Enabled = enabled;
        _apply.Enabled = enabled;
        _openFolder.Enabled = enabled;
    }

    private void LoadChanges()
    {
        if (!Loaded) { return; }
        try
        {
            _changeList = Services.SpecRepository.GetChanges(pendingOnly: _pendingOnly.Checked);
            if (_kindFilter.SelectedIndex > 0)
            {
                var kind = (string)_kindFilter.SelectedItem!;
                _changeList = [.. _changeList.Where(c => c.TargetKind == kind)];
            }

            _changes.SuspendLayout();
            _changes.Rows.Clear();
            foreach (var c in _changeList)
            {
                _changes.Rows.Add(
                    c.TargetKind, c.TargetKey, c.FieldName,
                    c.OldValue ?? "—", c.NewValue ?? "—",
                    c.ChangeKind, c.SourceCode,
                    c.AppliedAt?.ToString("yyyy-MM-dd HH:mm") ?? "");
            }
            _changes.ResumeLayout();

            var pending = _changeList.Count(c => !c.IsApplied);
            _summary.Text = $"{_changeList.Count:N0} 件　うち未反映 {pending:N0} 件";
            _apply.Enabled = pending > 0;
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "差分の読み込みに失敗しました");
        }
    }

    private void OnSourceFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _sourceList.Count) { return; }
        if (_sources.Columns[e.ColumnIndex].Name != "state") { return; }

        var s = _sourceList[e.RowIndex];
        if (s.LastStatus is null) { return; }
        e.CellStyle!.Font = UiTheme.Bold;
        e.CellStyle.ForeColor = s.LastStatus is >= 200 and < 400 ? UiTheme.Ok : UiTheme.Danger;
    }

    private void OnChangeFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _changeList.Count) { return; }
        var c = _changeList[e.RowIndex];
        var col = _changes.Columns[e.ColumnIndex].Name;

        if (col == "new")
        {
            e.CellStyle!.ForeColor = UiTheme.Danger;
            e.CellStyle.Font = UiTheme.Bold;
        }
        else if (col == "applied" && c.IsApplied)
        {
            e.CellStyle!.ForeColor = UiTheme.Ok;
        }
        else if (col == "chg" && c.ChangeKind == SpecChangeKind.New)
        {
            e.CellStyle!.ForeColor = UiTheme.Blue;
        }
    }

    // ---------------------------------------------------------------- 到達確認

    private async Task ProbeAsync()
    {
        SetRunning(true);
        _progress.Value = 0;
        _progress.Maximum = Math.Max(1, _sourceList.Count);
        try
        {
            var svc = Services.CreateSpecUpdateService();
            var done = 0;
            foreach (var s in _sourceList)
            {
                _status.Text = $"接続確認中… {s.SourceName}";
                var st = await svc.ProbeAsync(s);
                _progress.Value = Math.Min(++done, _progress.Maximum);
                _status.Text = $"{s.SourceName}: {(st is null ? "到達できません" : "HTTP " + st)}";
            }
            LoadData();
            _status.Text = $"{_sourceList.Count} 件の公開元を確認しました。";
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "接続確認に失敗しました");
        }
        finally
        {
            SetRunning(false);
        }
    }

    // ---------------------------------------------------------------- 取得

    private async Task FetchAsync(bool selectedOnly)
    {
        var targets = selectedOnly
            ? _sources.SelectedRows.Cast<DataGridViewRow>()
                      .Select(r => _sourceList[r.Index]).OrderBy(s => s.SortNo).ToList()
            : [.. _sourceList];

        if (targets.Count == 0)
        {
            MessageBox.Show(this, "公開元を選択してください。", "取得",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var heavy = targets.Any(t => t.SourceCode == SpecSourceCode.PyPi);
        var message = $"次の {targets.Count} 件の公開元から最新仕様を取得します。"
            + Environment.NewLine + Environment.NewLine
            + string.Join(Environment.NewLine, targets.Select(t => "・" + t.SourceName + "（" + t.TargetName + "）"))
            + Environment.NewLine + Environment.NewLine
            + (heavy ? "PyPI は 472 件を照会するため数分かかります。" + Environment.NewLine : "")
            + "この操作では DB のマスタは書き換えません（差分を出すだけです）。続行しますか。";

        if (MessageBox.Show(this, message, "取得", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        SetRunning(true);
        var runId = Guid.NewGuid();
        var totalChanges = 0;

        try
        {
            var svc = Services.CreateSpecUpdateService();
            foreach (var source in targets)
            {
                _progress.Style = ProgressBarStyle.Marquee;
                _status.Text = $"{source.SourceName} から取得しています…";

                var progress = new Progress<SpecUpdateService.Progress>(p =>
                {
                    _status.Text = p.Message;
                    if (p.Total > 1)
                    {
                        _progress.Style = ProgressBarStyle.Continuous;
                        _progress.Maximum = p.Total;
                        _progress.Value = Math.Min(p.Done, p.Total);
                    }
                });

                var result = await svc.FetchAsync(source, runId, progress, _cts.Token);
                totalChanges += result.PersistedChangeCount;

                _progress.Style = ProgressBarStyle.Continuous;
                _status.Text = $"{source.SourceName}: {result.ResultName}　{result.Message}";

                if (result.ResultName == SpecFetchResult.Failed)
                {
                    MessageBox.Show(this,
                        $"{source.SourceName} の取得に失敗しました。{Environment.NewLine}{Environment.NewLine}{result.Message}",
                        "取得", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else if (result.ResultName == SpecFetchResult.Partial)
                {
                    // 取りこぼしを「差分なし」と取り違えないよう、その場で知らせる
                    MessageBox.Show(this,
                        $"{source.SourceName} は一部を取得できませんでした。{Environment.NewLine}"
                        + $"取得できなかったものの差分は出ていません。{Environment.NewLine}{Environment.NewLine}{result.Message}",
                        "取得", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                if (_cts.IsCancellationRequested) { break; }
            }

            LoadData();
            _status.Text = _cts.IsCancellationRequested
                ? $"中止しました（差分 {totalChanges:N0} 件まで記録）"
                : $"取得が完了しました。差分 {totalChanges:N0} 件を検出しました。";

            if (!_cts.IsCancellationRequested)
            {
                MessageBox.Show(this,
                    totalChanges == 0
                        ? "差分はありませんでした。調査結果は公開元の内容と一致しています。"
                        : $"差分を {totalChanges:N0} 件検出しました。{Environment.NewLine}"
                          + "内容を確認したうえで［差分を反映］を実行してください。",
                    "取得", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "取得に失敗しました");
        }
        finally
        {
            _progress.Style = ProgressBarStyle.Continuous;
            SetRunning(false);
            _cts?.Dispose();
            _cts = null;
        }
    }

    // ---------------------------------------------------------------- 反映

    private void ApplyChanges()
    {
        var pending = _changeList.Where(c => !c.IsApplied).ToList();
        if (pending.Count == 0) { return; }

        var byKind = pending.GroupBy(c => c.TargetKind)
                            .Select(g => $"・{g.Key} {g.Count():N0} 件")
                            .ToList();

        var ok = MessageBox.Show(this,
            $"いま表示している未反映の差分 {pending.Count:N0} 件をマスタへ書き込みます。"
            + Environment.NewLine + Environment.NewLine
            + string.Join(Environment.NewLine, byKind)
            + Environment.NewLine + Environment.NewLine
            + "書き込み後は元に戻せません（⑧ データ取込 の再取込でパラメータシートの内容に戻せます）。続行しますか。",
            "差分の反映", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
        if (ok != DialogResult.OK) { return; }

        try
        {
            using var _ = new WaitCursorScope();
            var applied = Services.SpecRepository.ApplyChanges(pending);
            LoadData();
            Applied?.Invoke(this, EventArgs.Empty);

            MessageBox.Show(this,
                $"{applied:N0} 件を反映しました。"
                + (applied < pending.Count
                    ? Environment.NewLine + $"（{pending.Count - applied:N0} 件は対象が見つからず反映していません）"
                    : ""),
                "差分の反映", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "反映に失敗しました");
        }
    }

    // ---------------------------------------------------------------- 補助

    private void SetRunning(bool running)
    {
        _probe.Enabled = !running;
        _fetch.Enabled = !running;
        _fetchAll.Enabled = !running;
        _apply.Enabled = !running;
        _cancel.Enabled = running;
        _sources.Enabled = !running;
    }

    private void OpenSourceUrl()
    {
        if (_sources.CurrentRow is null || _sources.CurrentRow.Index >= _sourceList.Count) { return; }
        var url = SpecUpdateService.ProbeUrlOf(_sourceList[_sources.CurrentRow.Index]);
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "ブラウザを開けませんでした");
        }
    }

    private void OpenSnapshotFolder()
    {
        try
        {
            var dir = Services.CreateSpecUpdateService().SnapshotDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "保存先を開けませんでした");
        }
    }
}
