using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PyLibGuide.App.Controls;

/// <summary>
/// 依存を増やさないための簡易横棒グラフ。
/// 値ラベルと件数を右に出し、項目が多い場合はスクロールさせる。
/// </summary>
internal sealed class BarChart : Panel
{
    private readonly List<(string Label, int Value, Color Color)> _items = [];
    private string _title = string.Empty;

    public BarChart()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;
        Font = UiTheme.Base;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string ChartTitle
    {
        get => _title;
        set { _title = value ?? string.Empty; Invalidate(); }
    }

    internal void SetData(IEnumerable<(string Label, int Value)> data, Color? color = null)
    {
        _items.Clear();
        var c = color ?? UiTheme.Blue;
        foreach (var (label, value) in data)
        {
            _items.Add((label, value, c));
        }
        LayoutRows();
        Invalidate();
    }

    internal void SetData(IEnumerable<(string Label, int Value, Color Color)> data)
    {
        _items.Clear();
        _items.AddRange(data);
        LayoutRows();
        Invalidate();
    }

    private const int RowHeight = 22;
    private const int TitleHeight = 26;
    private const int LabelWidth = 190;
    private const int ValueWidth = 56;

    private void LayoutRows()
    {
        // AutoScroll のためのダミー領域を確保する
        AutoScrollMinSize = new Size(0, TitleHeight + _items.Count * RowHeight + 8);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);

        var y = 4;
        if (!string.IsNullOrEmpty(_title))
        {
            using var titleFont = UiTheme.SubHeading;
            using var titleBrush = new SolidBrush(UiTheme.Navy);
            g.DrawString(_title, titleFont, titleBrush, 8, y);
            y += TitleHeight;
        }

        if (_items.Count == 0)
        {
            using var f = UiTheme.Base;
            using var b = new SolidBrush(UiTheme.Gray);
            g.DrawString("データがありません。", f, b, 8, y + 4);
            return;
        }

        var max = Math.Max(1, _items.Max(i => i.Value));
        var barArea = Math.Max(60, ClientSize.Width - LabelWidth - ValueWidth - 24);

        using var font = UiTheme.Base;
        using var textBrush = new SolidBrush(Color.Black);
        using var grayBrush = new SolidBrush(UiTheme.Gray);

        foreach (var (label, value, color) in _items)
        {
            var rowRect = new Rectangle(8, y, ClientSize.Width - 16, RowHeight);

            // 項目名（長い場合は末尾を省略）
            var text = Truncate(g, label, font, LabelWidth - 6);
            g.DrawString(text, font, textBrush, 8, y + 3);

            // 棒
            var w = (int)Math.Round(barArea * (value / (double)max));
            if (w > 0)
            {
                var bar = new Rectangle(LabelWidth, y + 4, w, RowHeight - 9);
                using var brush = new SolidBrush(color);
                g.FillRectangle(brush, bar);
            }

            // 値
            g.DrawString(value.ToString("N0"), font, grayBrush, LabelWidth + barArea + 8, y + 3);

            y += RowHeight;
        }
    }

    private static string Truncate(Graphics g, string text, Font font, int maxWidth)
    {
        if (g.MeasureString(text, font).Width <= maxWidth) { return text; }
        var s = text;
        while (s.Length > 1 && g.MeasureString(s + "…", font).Width > maxWidth)
        {
            s = s[..^1];
        }
        return s + "…";
    }
}
