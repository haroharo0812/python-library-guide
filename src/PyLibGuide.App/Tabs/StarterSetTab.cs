using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.Services;

namespace PyLibGuide.App.Tabs;

/// <summary>⑥ 用途別スターターセット。導入コマンドを組み立ててコピーできるようにする。</summary>
internal sealed class StarterSetTab : TabBase
{
    private readonly ListBox _sets = new();
    private readonly Label _purpose = new();
    private readonly Label _remarks = new();
    private readonly DataGridView _items = new();
    private readonly RadioButton _uv = new() { Text = "uv", Checked = true, AutoSize = true };
    private readonly RadioButton _pip = new() { Text = "pip + venv", AutoSize = true };
    private readonly RadioButton _req = new() { Text = "requirements.txt", AutoSize = true };
    private readonly ComboBox _python = new();
    private readonly Button _copy = UiTheme.PrimaryButton("クリップボードへコピー", 180);
    private readonly Button _saveFile = UiTheme.PrimaryButton("ファイルに保存", 130);
    private readonly TextBox _command = new();

    private List<StarterSet> _list = [];

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(10),
            BackColor = Color.White,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);

        // 左：セット一覧
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var cap = UiTheme.SectionLabel("用途（報告書 第10章）");
        cap.Dock = DockStyle.Fill;
        left.Controls.Add(cap, 0, 0);
        _sets.Dock = DockStyle.Fill;
        _sets.Font = UiTheme.Base;
        _sets.IntegralHeight = false;
        _sets.BorderStyle = BorderStyle.FixedSingle;
        _sets.SelectedIndexChanged += (_, _) => ShowSet();
        left.Controls.Add(_sets, 0, 1);
        root.Controls.Add(left, 0, 0);

        // 右
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = new Padding(10, 0, 0, 0) };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 54));

        _purpose.Dock = DockStyle.Fill;
        _purpose.Font = UiTheme.Heading;
        _purpose.ForeColor = UiTheme.Navy;
        _purpose.AutoEllipsis = true;
        right.Controls.Add(_purpose, 0, 0);

        _remarks.Dock = DockStyle.Fill;
        _remarks.Font = UiTheme.Base;
        _remarks.ForeColor = UiTheme.Gray;
        right.Controls.Add(_remarks, 0, 1);

        UiTheme.Style(_items);
        _items.Dock = DockStyle.Fill;
        _items.Columns.Add(new DataGridViewTextBoxColumn { Name = "no", HeaderText = "No", Width = 44, SortMode = DataGridViewColumnSortMode.NotSortable });
        _items.Columns.Add(new DataGridViewTextBoxColumn { Name = "pkg", HeaderText = "パッケージ", Width = 200, SortMode = DataGridViewColumnSortMode.NotSortable });
        _items.Columns.Add(new DataGridViewTextBoxColumn { Name = "kind", HeaderText = "区分", Width = 90, SortMode = DataGridViewColumnSortMode.NotSortable });
        _items.Columns.Add(new DataGridViewTextBoxColumn { Name = "ver", HeaderText = "調査時の版数", Width = 110, SortMode = DataGridViewColumnSortMode.NotSortable });
        _items.Columns.Add(new DataGridViewTextBoxColumn { Name = "note", HeaderText = "備考", Width = 520, SortMode = DataGridViewColumnSortMode.NotSortable });
        _items.Columns["pkg"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _items.Columns["ver"]!.DefaultCellStyle.Font = UiTheme.Mono;
        right.Controls.Add(_items, 0, 2);

        // コマンド生成の操作列
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        bar.Controls.Add(new Label { Text = "出力形式", AutoSize = true, Margin = new Padding(0, 7, 6, 0), Font = UiTheme.Base });
        foreach (var rb in new[] { _uv, _pip, _req })
        {
            rb.Margin = new Padding(0, 6, 12, 0);
            rb.Font = UiTheme.Base;
            rb.CheckedChanged += (_, _) => BuildCommand();
            bar.Controls.Add(rb);
        }
        bar.Controls.Add(new Label { Text = "Python", AutoSize = true, Margin = new Padding(6, 7, 4, 0), Font = UiTheme.Base });
        _python.DropDownStyle = ComboBoxStyle.DropDownList;
        _python.Width = 80;
        _python.Items.AddRange(["3.14", "3.13", "3.12", "3.15"]);
        _python.SelectedIndex = 0;
        _python.SelectedIndexChanged += (_, _) => BuildCommand();
        bar.Controls.Add(_python);

        _copy.Margin = new Padding(14, 2, 6, 0);
        _copy.Click += (_, _) => CopyCommand();
        bar.Controls.Add(_copy);

        _saveFile.Margin = new Padding(0, 2, 0, 0);
        _saveFile.Click += (_, _) => SaveCommand();
        bar.Controls.Add(_saveFile);

        right.Controls.Add(bar, 0, 3);

        var cmdCap = UiTheme.SectionLabel("導入コマンド");
        cmdCap.Dock = DockStyle.Fill;
        right.Controls.Add(cmdCap, 0, 4);

        _command.Dock = DockStyle.Fill;
        _command.Multiline = true;
        _command.ReadOnly = true;
        _command.ScrollBars = ScrollBars.Both;
        _command.WordWrap = false;
        _command.Font = UiTheme.Mono;
        _command.BackColor = Color.FromArgb(0xF2, 0xF2, 0xF2);
        _command.BorderStyle = BorderStyle.FixedSingle;
        right.Controls.Add(_command, 0, 5);

        root.Controls.Add(right, 1, 0);
    }

    protected override void LoadData()
    {
        _list = Services.Repository.GetStarterSets();
        _sets.BeginUpdate();
        _sets.Items.Clear();
        foreach (var s in _list) { _sets.Items.Add($"{s.SetCode}　{s.Purpose}"); }
        _sets.EndUpdate();
        if (_sets.Items.Count > 0) { _sets.SelectedIndex = 0; }
    }

    private void ShowSet()
    {
        if (_sets.SelectedIndex < 0 || _sets.SelectedIndex >= _list.Count) { return; }
        var set = _list[_sets.SelectedIndex];

        _purpose.Text = $"{set.SetCode}：{set.Purpose}　（GPU {set.GpuNote}）";
        _remarks.Text = set.Remarks ?? "";

        // 調査時の版数を突き合わせる
        var libs = Services.Repository.GetLibraries()
            .ToDictionary(l => l.PackageName, StringComparer.OrdinalIgnoreCase);

        _items.Rows.Clear();
        foreach (var item in set.Items)
        {
            var baseName = item.PackageName.Split('[')[0];
            libs.TryGetValue(baseName, out var lib);
            var kind = item.ExtraNote is not null ? "別途作業" : item.IsDev ? "開発用" : "実行時";
            var note = item.ExtraNote ?? lib?.Description ?? "（一覧に未収録）";
            var i = _items.Rows.Add(item.ItemNo, item.PackageName, kind, lib?.LatestVersion ?? "—", note);
            if (item.ExtraNote is not null)
            {
                _items.Rows[i].DefaultCellStyle.ForeColor = UiTheme.Warn;
            }
            else if (lib is not null && lib.WindowsNote != WindowsNote.None)
            {
                var (back, fore) = UiTheme.NoteColors(lib.WindowsNote);
                _items.Rows[i].Cells["pkg"].Style.BackColor = back;
                _items.Rows[i].Cells["pkg"].Style.ForeColor = fore;
            }
        }

        BuildCommand();
    }

    private void BuildCommand()
    {
        if (_sets.SelectedIndex < 0 || _sets.SelectedIndex >= _list.Count) { return; }
        var set = _list[_sets.SelectedIndex];
        var tool = _uv.Checked ? CommandBuilder.Tool.Uv
                 : _pip.Checked ? CommandBuilder.Tool.Pip
                 : CommandBuilder.Tool.Requirements;
        _command.Text = CommandBuilder.Build(set, tool, (string)_python.SelectedItem!)
                                      .Replace("\n", Environment.NewLine);
    }

    private void CopyCommand()
    {
        if (string.IsNullOrEmpty(_command.Text)) { return; }
        try
        {
            Clipboard.SetText(_command.Text);
            MessageBox.Show(this, "クリップボードへコピーしました。", "コピー",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "コピーに失敗しました");
        }
    }

    private void SaveCommand()
    {
        if (_sets.SelectedIndex < 0) { return; }
        var set = _list[_sets.SelectedIndex];
        var isReq = _req.Checked;
        using var dlg = new SaveFileDialog
        {
            Title = "導入コマンドを保存",
            Filter = isReq ? "テキスト (*.txt)|*.txt" : "コマンド (*.txt;*.ps1)|*.txt;*.ps1",
            FileName = isReq ? "requirements.txt" : $"setup_{set.SetCode}.txt",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) { return; }
        try
        {
            // requirements.txt は UTF-8 (BOM なし)、コマンドは BOM 付きで PowerShell の文字化けを防ぐ
            var enc = isReq
                ? new System.Text.UTF8Encoding(false)
                : new System.Text.UTF8Encoding(true);
            File.WriteAllText(dlg.FileName, _command.Text, enc);
            MessageBox.Show(this, $"保存しました。{Environment.NewLine}{dlg.FileName}", "保存",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "保存に失敗しました");
        }
    }
}
