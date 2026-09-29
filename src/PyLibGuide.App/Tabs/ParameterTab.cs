using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.Services;

namespace PyLibGuide.App.Tabs;

/// <summary>③ パラメータ参照。Excel の各シートをそのまま引ける。</summary>
internal sealed class ParameterTab : TabBase
{
    private readonly ListBox _sheets = new();
    private readonly Label _title = new();
    private readonly Label _note = new();
    private readonly TextBox _keyword = new();
    private readonly Label _count = new();
    private readonly Button _csv = UiTheme.PrimaryButton("CSV 出力", 100);
    private readonly DataGridView _grid = new();
    private readonly RichTextBox _cellDetail = new();

    private List<SheetInfo> _sheetList = [];
    private SheetData? _current;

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
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);

        // 左：シート一覧
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var leftCap = UiTheme.SectionLabel("シート");
        leftCap.Dock = DockStyle.Fill;
        left.Controls.Add(leftCap, 0, 0);

        _sheets.Dock = DockStyle.Fill;
        _sheets.Font = UiTheme.Base;
        _sheets.IntegralHeight = false;
        _sheets.BorderStyle = BorderStyle.FixedSingle;
        _sheets.SelectedIndexChanged += (_, _) => LoadSheet();
        left.Controls.Add(_sheets, 0, 1);
        root.Controls.Add(left, 0, 0);

        // 右：内容
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(10, 0, 0, 0) };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _title.Dock = DockStyle.Fill;
        _title.Font = UiTheme.Heading;
        _title.ForeColor = UiTheme.Navy;
        _title.AutoEllipsis = true;
        right.Controls.Add(_title, 0, 0);

        _note.Dock = DockStyle.Fill;
        _note.Font = UiTheme.Base;
        _note.ForeColor = UiTheme.Gray;
        right.Controls.Add(_note, 0, 1);

        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        bar.Controls.Add(new Label { Text = "絞り込み", AutoSize = true, Margin = new Padding(0, 7, 4, 0), Font = UiTheme.Base });
        _keyword.Width = 260;
        _keyword.Font = UiTheme.Base;
        _keyword.PlaceholderText = "行に含まれる文字で絞り込む";
        _keyword.TextChanged += (_, _) => LoadSheet(keepSelection: true);
        bar.Controls.Add(_keyword);
        _csv.Margin = new Padding(10, 0, 0, 0);
        _csv.Click += (_, _) => ExportCsv();
        bar.Controls.Add(_csv);
        _count.AutoSize = true;
        _count.Margin = new Padding(12, 7, 0, 0);
        _count.Font = UiTheme.Bold;
        _count.ForeColor = UiTheme.Navy;
        bar.Controls.Add(_count);
        right.Controls.Add(bar, 0, 2);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.HandleCreated += (_, _) =>
        {
            try
            {
                var target = (int)(split.Height * 0.68);
                var min = split.Panel1MinSize + 1;
                var max = split.Height - split.Panel2MinSize - split.SplitterWidth - 1;
                if (max > min) { split.SplitterDistance = Math.Clamp(target, min, max); }
            }
            catch (InvalidOperationException) { }
        };

        UiTheme.Style(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.SelectionChanged += (_, _) => ShowCellDetail();
        split.Panel1.Controls.Add(_grid);

        _cellDetail.Dock = DockStyle.Fill;
        _cellDetail.ReadOnly = true;
        _cellDetail.BorderStyle = BorderStyle.FixedSingle;
        _cellDetail.BackColor = Color.White;
        _cellDetail.Font = UiTheme.Base;
        _cellDetail.DetectUrls = false;
        split.Panel2.Controls.Add(_cellDetail);

        right.Controls.Add(split, 0, 3);
        root.Controls.Add(right, 1, 0);
    }

    protected override void LoadData()
    {
        _sheetList = Services.Repository.GetSheets();
        _sheets.BeginUpdate();
        _sheets.Items.Clear();
        foreach (var s in _sheetList)
        {
            _sheets.Items.Add($"{s.SheetName}（{s.RowCount}）");
        }
        _sheets.EndUpdate();
        if (_sheets.Items.Count > 0) { _sheets.SelectedIndex = 0; }
    }

    private void LoadSheet(bool keepSelection = false)
    {
        if (_sheets.SelectedIndex < 0 || _sheets.SelectedIndex >= _sheetList.Count) { return; }
        var info = _sheetList[_sheets.SelectedIndex];
        try
        {
            using var _ = new WaitCursorScope();
            _current = Services.Repository.GetSheetData(info, _keyword.Text);

            _title.Text = info.SheetTitle ?? info.SheetName;
            _note.Text = info.SheetNote ?? "";

            _grid.SuspendLayout();
            _grid.Rows.Clear();
            _grid.Columns.Clear();
            for (var i = 0; i < _current.Headers.Count; i++)
            {
                _grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = "c" + i,
                    HeaderText = _current.Headers[i],
                    Width = i < _current.WidthHints.Count ? _current.WidthHints[i] : 140,
                    SortMode = DataGridViewColumnSortMode.Automatic,
                    DefaultCellStyle = new DataGridViewCellStyle { WrapMode = DataGridViewTriState.False },
                });
            }
            foreach (var row in _current.Rows)
            {
                _grid.Rows.Add([.. row.Select(object (v) => v ?? string.Empty)]);
            }
            _grid.ResumeLayout();

            _count.Text = $"{_current.Rows.Count:N0} / {info.RowCount:N0} 行";
            if (!keepSelection) { _cellDetail.Clear(); }
            ShowCellDetail();
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "シートの読み込みに失敗しました");
        }
    }

    private void ShowCellDetail()
    {
        if (_current is null || _grid.CurrentRow is null
            || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _current.Rows.Count)
        {
            _cellDetail.Clear();
            return;
        }

        var row = _current.Rows[_grid.CurrentRow.Index];
        _cellDetail.Clear();
        for (var i = 0; i < _current.Headers.Count; i++)
        {
            var value = i < row.Length ? row[i] : null;
            if (string.IsNullOrWhiteSpace(value)) { continue; }

            _cellDetail.SelectionFont = UiTheme.Bold;
            _cellDetail.SelectionColor = UiTheme.Blue;
            _cellDetail.AppendText(_current.Headers[i] + Environment.NewLine);

            _cellDetail.SelectionFont = UiTheme.Base;
            _cellDetail.SelectionColor = Color.Black;
            _cellDetail.AppendText("　" + value + Environment.NewLine + Environment.NewLine);
        }
    }

    private void ExportCsv()
    {
        if (_current is null) { return; }
        using var dlg = new SaveFileDialog
        {
            Title = "シートを CSV で保存",
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"{_current.Info.SheetName}_{DateTime.Now:yyyyMMdd}.csv",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) { return; }
        try
        {
            CsvExporter.Write(dlg.FileName, _current.Headers, _current.Rows.Select(r => r.AsEnumerable()));
            MessageBox.Show(this, $"{_current.Rows.Count:N0} 行を書き出しました。{Environment.NewLine}{dlg.FileName}",
                "CSV 出力", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "CSV 出力に失敗しました");
        }
    }
}
