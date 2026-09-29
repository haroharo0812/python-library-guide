using System.Drawing;
using System.Windows.Forms;

namespace PyLibGuide.App.Controls;

/// <summary>画面全体で使う配色と共通の見た目。報告書(Word/HTML)と同じ配色に揃える。</summary>
internal static class UiTheme
{
    internal static readonly Color Navy = Color.FromArgb(0x1F, 0x38, 0x64);
    internal static readonly Color Blue = Color.FromArgb(0x2E, 0x5C, 0x9A);
    internal static readonly Color HeadBg = Color.FromArgb(0xDC, 0xE4, 0xF0);
    internal static readonly Color SubBg = Color.FromArgb(0xED, 0xF1, 0xF7);
    internal static readonly Color Zebra = Color.FromArgb(0xF5, 0xF7, 0xFA);
    internal static readonly Color Line = Color.FromArgb(0xAA, 0xB4, 0xC4);
    internal static readonly Color Gray = Color.FromArgb(0x59, 0x59, 0x59);

    internal static readonly Color WinOnly = Color.FromArgb(0xE3, 0xEC, 0xFA);
    internal static readonly Color WinOnlyText = Color.FromArgb(0x1C, 0x4F, 0x92);
    internal static readonly Color Wsl = Color.FromArgb(0xFD, 0xEE, 0xE0);
    internal static readonly Color WslText = Color.FromArgb(0x8A, 0x4B, 0x12);
    internal static readonly Color ExtDep = Color.FromArgb(0xFD, 0xF2, 0xD6);
    internal static readonly Color ExtDepText = Color.FromArgb(0x7A, 0x5A, 0x00);
    internal static readonly Color StaleBg = Color.FromArgb(0xF0, 0xF1, 0xF3);
    internal static readonly Color StaleText = Color.FromArgb(0x63, 0x6B, 0x76);

    internal static readonly Color Ok = Color.FromArgb(0x1F, 0x5B, 0x2C);
    internal static readonly Color Warn = Color.FromArgb(0xC9, 0x8A, 0x1B);
    internal static readonly Color Danger = Color.FromArgb(0xB0, 0x3A, 0x2E);

    internal static Font Base => new("Yu Gothic UI", 9F);
    internal static Font Bold => new("Yu Gothic UI", 9F, FontStyle.Bold);
    internal static Font Heading => new("Yu Gothic UI", 13F, FontStyle.Bold);
    internal static Font SubHeading => new("Yu Gothic UI", 10.5F, FontStyle.Bold);
    internal static Font Mono => new("Consolas", 9F);
    internal static Font Big => new("Yu Gothic UI", 20F, FontStyle.Bold);

    /// <summary>一覧表の共通設定。</summary>
    internal static void Style(DataGridView grid)
    {
        grid.BackgroundColor = Color.White;
        grid.BorderStyle = BorderStyle.FixedSingle;
        grid.GridColor = Color.FromArgb(0xD3, 0xDA, 0xE4);
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = HeadBg;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Navy;
        grid.ColumnHeadersDefaultCellStyle.Font = Bold;
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = 30;
        grid.AlternatingRowsDefaultCellStyle.BackColor = Zebra;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0xCB, 0xDA, 0xF0);
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        grid.DefaultCellStyle.Font = Base;
        grid.RowHeadersVisible = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.ReadOnly = true;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.RowTemplate.Height = 22;
        grid.ScrollBars = ScrollBars.Both;
    }

    /// <summary>
    /// 見出しラベル。Dock=Fill で使う前提のため AutoSize は切る。
    /// （AutoSize のままだと行高に対して上下が切れて文字が欠ける）
    /// </summary>
    internal static Label SectionLabel(string text) => new()
    {
        Text = text,
        Font = SubHeading,
        ForeColor = Blue,
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0),
        Padding = new Padding(0),
    };

    internal static Button PrimaryButton(string text, int width = 130) => new()
    {
        Text = text,
        Width = width,
        Height = 28,
        FlatStyle = FlatStyle.System,
        Font = Base,
        UseVisualStyleBackColor = true,
    };

    /// <summary>Windows 留意区分に対応する背景色と文字色。</summary>
    internal static (Color Back, Color Fore) NoteColors(string? note) => note switch
    {
        "Windows専用" => (WinOnly, WinOnlyText),
        "WSL/別環境推奨" => (Wsl, WslText),
        "外部依存/ビルド注意" => (ExtDep, ExtDepText),
        _ => (Color.Empty, Color.Empty),
    };
}
