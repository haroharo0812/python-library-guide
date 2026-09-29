using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Models;

namespace PyLibGuide.App.Tabs;

/// <summary>④ Python ランタイムの現況。サポート期限を帯で描いて残り期間を見えるようにする。</summary>
internal sealed class RuntimeTab : TabBase
{
    private readonly DataGridView _grid = new();
    private readonly EolTimeline _timeline = new();
    private readonly RichTextBox _detail = new();
    private List<RuntimeRow> _rows = [];

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10),
            BackColor = Color.White,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        Controls.Add(root);

        var cap1 = UiTheme.SectionLabel("サポート期限（調査基準日を基準にした残り期間）");
        cap1.Dock = DockStyle.Fill;
        root.Controls.Add(cap1, 0, 0);

        _timeline.Dock = DockStyle.Fill;
        root.Controls.Add(_timeline, 0, 1);

        var cap2 = UiTheme.SectionLabel("ランタイム一覧");
        cap2.Dock = DockStyle.Fill;
        root.Controls.Add(cap2, 0, 2);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
        split.HandleCreated += (_, _) =>
        {
            try
            {
                var target = (int)(split.Width * 0.63);
                var min = split.Panel1MinSize + 1;
                var max = split.Width - split.Panel2MinSize - split.SplitterWidth - 1;
                if (max > min) { split.SplitterDistance = Math.Clamp(target, min, max); }
            }
            catch (InvalidOperationException) { }
        };

        UiTheme.Style(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(NewCol("series", "系列", 60));
        _grid.Columns.Add(NewCol("patch", "最新パッチ", 100));
        _grid.Columns.Add(NewCol("first", "初回リリース", 110));
        _grid.Columns.Add(NewCol("bugfix", "バグ修正終了", 100));
        _grid.Columns.Add(NewCol("eol", "EOL", 100));
        _grid.Columns.Add(NewCol("status", "状態", 130));
        _grid.Columns.Add(NewCol("spec0", "SPEC 0 打ち切り", 120));
        _grid.Columns.Add(NewCol("ft", "フリースレッド版", 130));
        _grid.Columns["series"]!.DefaultCellStyle.Font = UiTheme.Bold;
        _grid.SelectionChanged += (_, _) => ShowDetail();
        _grid.CellFormatting += OnCellFormatting;
        split.Panel1.Controls.Add(_grid);

        _detail.Dock = DockStyle.Fill;
        _detail.ReadOnly = true;
        _detail.BorderStyle = BorderStyle.FixedSingle;
        _detail.BackColor = Color.White;
        _detail.Font = UiTheme.Base;
        _detail.DetectUrls = false;
        split.Panel2.Controls.Add(_detail);

        root.Controls.Add(split, 0, 3);
    }

    private static DataGridViewTextBoxColumn NewCol(string name, string header, int width) => new()
    {
        Name = name,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.NotSortable,
    };

    protected override void LoadData()
    {
        _rows = Services.Repository.GetRuntimes();
        _grid.Rows.Clear();
        foreach (var r in _rows)
        {
            _grid.Rows.Add(r.Series, r.LatestPatch ?? "—", r.FirstRelease ?? "—", r.BugfixEnd ?? "—",
                           r.Eol ?? "—", r.StatusName ?? "", r.Spec0Drop ?? "—", r.FreeThreaded ?? "—");
        }
        _timeline.SetData(_rows, Services.Settings.BaseDate);
        ShowDetail();
    }

    private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _rows.Count) { return; }
        var r = _rows[e.RowIndex];
        var name = _grid.Columns[e.ColumnIndex].Name;

        if (name is "eol" or "status")
        {
            var days = EolTimeline.DaysUntil(r.Eol, Services.Settings.BaseDate);
            if (days is not null && days <= 60)
            {
                e.CellStyle!.ForeColor = UiTheme.Danger;
                e.CellStyle.Font = UiTheme.Bold;
            }
            else if (r.StatusName?.Contains("推奨") == true)
            {
                e.CellStyle!.ForeColor = UiTheme.Ok;
                e.CellStyle.Font = UiTheme.Bold;
            }
        }
    }

    private void ShowDetail()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _rows.Count)
        {
            _detail.Clear();
            return;
        }
        var r = _rows[_grid.CurrentRow.Index];
        var baseDate = Services.Settings.BaseDate;

        _detail.Clear();
        _detail.SelectionFont = UiTheme.Heading;
        _detail.SelectionColor = UiTheme.Navy;
        _detail.AppendText($"Python {r.Series}{Environment.NewLine}{Environment.NewLine}");

        Pair("状態", r.StatusName ?? "—");
        Pair("最新パッチ", r.LatestPatch ?? "—");
        Pair("初回リリース", r.FirstRelease ?? "—");
        Pair("バグ修正終了", r.BugfixEnd ?? "—");

        var days = EolTimeline.DaysUntil(r.Eol, baseDate);
        var eolText = r.Eol ?? "—";
        if (days is not null)
        {
            eolText += days.Value >= 0
                ? $"（調査基準日から あと {days.Value:N0} 日）"
                : $"（調査基準日時点で {Math.Abs(days.Value):N0} 日 経過済み）";
        }
        Pair("EOL", eolText);
        Pair("SPEC 0 打ち切り", r.Spec0Drop ?? "—");
        Pair("フリースレッド版", r.FreeThreaded ?? "—");
        Pair("確度", r.Confidence ?? "—");

        _detail.SelectionFont = UiTheme.SubHeading;
        _detail.SelectionColor = UiTheme.Blue;
        _detail.AppendText(Environment.NewLine + "選定上の位置付け" + Environment.NewLine);
        _detail.SelectionFont = UiTheme.Base;
        _detail.SelectionColor = Color.Black;
        _detail.AppendText(r.Remarks ?? "—");

        void Pair(string k, string v)
        {
            _detail.SelectionFont = UiTheme.Bold;
            _detail.SelectionColor = UiTheme.Gray;
            _detail.AppendText($"{k}　");
            _detail.SelectionFont = UiTheme.Base;
            _detail.SelectionColor = Color.Black;
            _detail.AppendText(v + Environment.NewLine);
        }
    }
}

/// <summary>初回リリース〜EOL を横帯で描く。</summary>
internal sealed class EolTimeline : Panel
{
    private List<RuntimeRow> _rows = [];
    private DateOnly _baseDate = new(2026, 9, 19);

    public EolTimeline()
    {
        DoubleBuffered = true;
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;
        Font = UiTheme.Base;
    }

    internal void SetData(List<RuntimeRow> rows, DateOnly baseDate)
    {
        _rows = rows;
        _baseDate = baseDate;
        Invalidate();
    }

    /// <summary>"2030-10-31" や "2031-10 頃" から基準日までの日数を求める。取れなければ null。</summary>
    internal static int? DaysUntil(string? text, DateOnly baseDate)
    {
        var d = ParseLooseDate(text);
        return d is null ? null : d.Value.DayNumber - baseDate.DayNumber;
    }

    /// <summary>年月日／年月のどちらでも受ける。「頃」「予定」などの付記は無視する。</summary>
    internal static DateOnly? ParseLooseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) { return null; }
        var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d{4})[-/年](\d{1,2})(?:[-/月](\d{1,2}))?");
        if (!m.Success) { return null; }
        var y = int.Parse(m.Groups[1].Value);
        var mo = int.Parse(m.Groups[2].Value);
        var d = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : DateTime.DaysInMonth(y, mo);
        if (y is < 1990 or > 2100 || mo is < 1 or > 12) { return null; }
        return new DateOnly(y, mo, Math.Clamp(d, 1, DateTime.DaysInMonth(y, mo)));
    }

    private const int RowHeight = 26;
    private const int LabelWidth = 64;
    private const int RightPad = 16;

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        if (_rows.Count == 0)
        {
            using var f0 = UiTheme.Base;
            using var b0 = new SolidBrush(UiTheme.Gray);
            g.DrawString("データがありません。", f0, b0, 8, 8);
            return;
        }

        var spans = _rows
            .Select(r => (Row: r, Start: ParseLooseDate(r.FirstRelease), End: ParseLooseDate(r.Eol)))
            .Where(x => x.Start is not null && x.End is not null)
            .ToList();
        if (spans.Count == 0) { return; }

        var minDate = spans.Min(s => s.Start!.Value);
        var maxDate = spans.Max(s => s.End!.Value);
        var totalDays = Math.Max(1, maxDate.DayNumber - minDate.DayNumber);
        var plotLeft = LabelWidth + 8;
        var plotWidth = Math.Max(80, ClientSize.Width - plotLeft - RightPad);

        using var font = UiTheme.Base;
        using var bold = UiTheme.Bold;
        using var black = new SolidBrush(Color.Black);
        using var gray = new SolidBrush(UiTheme.Gray);
        using var gridPen = new Pen(Color.FromArgb(0xE0, 0xE5, 0xEC));

        int X(DateOnly d) => plotLeft + (int)Math.Round(plotWidth * ((d.DayNumber - minDate.DayNumber) / (double)totalDays));

        // 年グリッド
        for (var y = minDate.Year; y <= maxDate.Year; y++)
        {
            var d = new DateOnly(y, 1, 1);
            if (d < minDate || d > maxDate) { continue; }
            var x = X(d);
            g.DrawLine(gridPen, x, 18, x, 18 + spans.Count * RowHeight);
            g.DrawString(y.ToString(), font, gray, x - 14, 1);
        }

        // 調査基準日
        var bx = X(_baseDate);
        using (var basePen = new Pen(UiTheme.Danger, 1.5f) { DashStyle = DashStyle.Dash })
        {
            g.DrawLine(basePen, bx, 18, bx, 18 + spans.Count * RowHeight);
        }

        var yTop = 18;
        foreach (var (row, start, end) in spans)
        {
            var barY = yTop + 5;
            var x1 = X(start!.Value);
            var x2 = X(end!.Value);
            var remaining = end.Value.DayNumber - _baseDate.DayNumber;

            // 系列名
            g.DrawString(row.Series, bold, black, 8, yTop + 4);

            // 全期間（薄い帯）
            using (var back = new SolidBrush(Color.FromArgb(0xE8, 0xED, 0xF4)))
            {
                g.FillRectangle(back, x1, barY, Math.Max(2, x2 - x1), RowHeight - 12);
            }
            // 経過済み部分
            var xNow = Math.Clamp(bx, x1, x2);
            var color = remaining switch
            {
                < 0 => UiTheme.StaleText,
                < 400 => UiTheme.Danger,
                < 1100 => UiTheme.Warn,
                _ => UiTheme.Ok,
            };
            using (var fill = new SolidBrush(color))
            {
                g.FillRectangle(fill, x1, barY, Math.Max(2, xNow - x1), RowHeight - 12);
            }

            // 残り日数
            var text = remaining >= 0 ? $"残り {remaining:N0} 日" : "終了済み";
            g.DrawString(text, font, gray, Math.Min(x2 + 6, ClientSize.Width - 80), yTop + 4);

            yTop += RowHeight;
        }
    }
}
