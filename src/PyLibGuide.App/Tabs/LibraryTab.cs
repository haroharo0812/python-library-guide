using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Data;
using PyLibGuide.Core.Models;
using PyLibGuide.Core.Services;

namespace PyLibGuide.App.Tabs;

/// <summary>② ライブラリ一覧（472 件）。絞り込み・並べ替え・詳細表示・CSV 出力。</summary>
internal sealed class LibraryTab : TabBase
{
    private readonly TextBox _keyword = new();
    private readonly ComboBox _category = new();
    private readonly ComboBox _windows = new();
    private readonly ComboBox _python = new();
    private readonly CheckBox _stale = new();
    private readonly CheckBox _diff = new();
    private readonly Button _clear = UiTheme.PrimaryButton("条件をクリア", 110);
    private readonly Button _csv = UiTheme.PrimaryButton("CSV 出力", 100);
    private readonly Label _count = new();
    private readonly DataGridView _grid = new();
    private readonly RichTextBox _detail = new();

    private List<LibraryRow> _rows = [];
    private bool _suppress;

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(10),
            BackColor = Color.White,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        root.Controls.Add(BuildFilterPanel(), 0, 0);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
        };
        // SplitterDistance は生成直後だと既定サイズの制約で例外になるため、表示後に割合で決める
        split.HandleCreated += (_, _) => TrySetSplitter(split, 0.62);
        root.Controls.Add(split, 0, 1);

        UiTheme.Style(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(Col("seq", "No", 46, DataGridViewContentAlignment.MiddleRight));
        _grid.Columns.Add(Col("pkg", "パッケージ名", 150));
        _grid.Columns.Add(Col("cat", "分類", 150));
        _grid.Columns.Add(Col("ver", "最新版", 84));
        _grid.Columns.Add(Col("rel", "公開日", 84, DataGridViewContentAlignment.MiddleCenter));
        _grid.Columns.Add(Col("py", "対応Python", 104));
        _grid.Columns.Add(Col("lic", "ライセンス", 116));
        _grid.Columns.Add(Col("win", "Windows留意", 118, DataGridViewContentAlignment.MiddleCenter));
        _grid.Columns.Add(Col("stale", "更新2年↑", 66, DataGridViewContentAlignment.MiddleCenter));
        _grid.Columns.Add(Col("chk", "再取得", 92, DataGridViewContentAlignment.MiddleCenter));
        _grid.Columns.Add(Col("desc", "用途・特徴", 560));
        _grid.Columns["pkg"]!.DefaultCellStyle.Font = UiTheme.Mono;
        _grid.Columns["ver"]!.DefaultCellStyle.Font = UiTheme.Mono;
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
    }

    private static void TrySetSplitter(SplitContainer split, double ratio)
    {
        try
        {
            var target = (int)(split.Height * ratio);
            var min = split.Panel1MinSize + 1;
            var max = split.Height - split.Panel2MinSize - split.SplitterWidth - 1;
            if (max > min) { split.SplitterDistance = Math.Clamp(target, min, max); }
        }
        catch (InvalidOperationException)
        {
            // まだサイズが決まっていない場合は既定のままにする
        }
    }

    private Control BuildFilterPanel()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.SubBg, Padding = new Padding(10, 8, 10, 8) };
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = false,
        };
        panel.Controls.Add(flow);

        flow.Controls.Add(NewLabel("検索"));
        _keyword.Width = 230;
        _keyword.Font = UiTheme.Base;
        _keyword.PlaceholderText = "パッケージ名・分類・用途・ライセンス";
        _keyword.TextChanged += (_, _) => Refresh_();
        flow.Controls.Add(_keyword);

        flow.Controls.Add(NewLabel("分類"));
        _category.Width = 200;
        _category.DropDownStyle = ComboBoxStyle.DropDownList;
        _category.SelectedIndexChanged += (_, _) => Refresh_();
        flow.Controls.Add(_category);

        flow.Controls.Add(NewLabel("Windows"));
        _windows.Width = 150;
        _windows.DropDownStyle = ComboBoxStyle.DropDownList;
        _windows.Items.Add("(すべて)");
        foreach (var n in WindowsNote.All) { _windows.Items.Add(n == WindowsNote.None ? "制約なし" : n); }
        _windows.SelectedIndex = 0;
        _windows.SelectedIndexChanged += (_, _) => Refresh_();
        flow.Controls.Add(_windows);

        flow.Controls.Add(NewLabel("Python"));
        _python.Width = 110;
        _python.DropDownStyle = ComboBoxStyle.DropDownList;
        _python.Items.AddRange(["(指定なし)", "3.10", "3.11", "3.12", "3.13", "3.14", "3.15"]);
        _python.SelectedIndex = 0;
        _python.SelectedIndexChanged += (_, _) => Refresh_();
        flow.Controls.Add(_python);

        _stale.Text = "更新2年以上前のみ";
        _stale.AutoSize = true;
        _stale.Margin = new Padding(12, 6, 6, 0);
        _stale.CheckedChanged += (_, _) => Refresh_();
        flow.Controls.Add(_stale);

        _diff.Text = "再取得で差異ありのみ";
        _diff.AutoSize = true;
        _diff.Margin = new Padding(6, 6, 6, 0);
        _diff.CheckedChanged += (_, _) => Refresh_();
        flow.Controls.Add(_diff);

        _clear.Margin = new Padding(12, 2, 6, 0);
        _clear.Click += (_, _) => ClearFilters();
        flow.Controls.Add(_clear);

        _csv.Margin = new Padding(6, 2, 6, 0);
        _csv.Click += (_, _) => ExportCsv();
        flow.Controls.Add(_csv);

        _count.AutoSize = true;
        _count.Margin = new Padding(12, 8, 0, 0);
        _count.Font = UiTheme.Bold;
        _count.ForeColor = UiTheme.Navy;
        flow.Controls.Add(_count);

        return panel;
    }

    private static Label NewLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(8, 7, 3, 0),
        Font = UiTheme.Base,
    };

    private static DataGridViewTextBoxColumn Col(string name, string header, int width,
        DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft) => new()
    {
        Name = name,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.Automatic,
        DefaultCellStyle = new DataGridViewCellStyle { Alignment = align },
    };

    protected override void LoadData()
    {
        _suppress = true;
        var current = _category.SelectedItem as string;
        _category.Items.Clear();
        _category.Items.Add("(すべて)");
        foreach (var c in Services.Repository.GetCategoryNames()) { _category.Items.Add(c); }
        _category.SelectedIndex = current is not null && _category.Items.Contains(current)
            ? _category.Items.IndexOf(current) : 0;
        _suppress = false;

        Refresh_();
    }

    private void ClearFilters()
    {
        _suppress = true;
        _keyword.Text = "";
        _category.SelectedIndex = 0;
        _windows.SelectedIndex = 0;
        _python.SelectedIndex = 0;
        _stale.Checked = false;
        _diff.Checked = false;
        _suppress = false;
        Refresh_();
    }

    private void Refresh_()
    {
        if (_suppress || !Loaded) { return; }
        try
        {
            using var _ = new WaitCursorScope();
            var filter = new LibraryFilter
            {
                Keyword = _keyword.Text,
                CategoryName = _category.SelectedIndex > 0 ? _category.SelectedItem as string : null,
                WindowsNote = _windows.SelectedIndex > 0 ? WindowsNote.All[_windows.SelectedIndex - 1] : null,
                PythonSeries = _python.SelectedIndex > 0 ? _python.SelectedItem as string : null,
                StaleOnly = _stale.Checked,
                DiffOnly = _diff.Checked,
            };
            _rows = Services.Repository.GetLibraries(filter);
            BindGrid();
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "絞り込みに失敗しました");
        }
    }

    private void BindGrid()
    {
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var r in _rows)
        {
            _grid.Rows.Add(
                r.SeqNo,
                r.PackageName,
                r.CategoryName,
                r.LatestVersion,
                r.ReleasedOn?.ToString("yyyy-MM-dd") ?? "—",
                r.RequiresPython ?? "—",
                r.LicenseName ?? "—",
                r.WindowsNote,
                r.IsStale ? "○" : "",
                FormatCheck(r),
                r.Description ?? "");
        }
        _grid.ResumeLayout();
        _count.Text = $"{_rows.Count:N0} / 472 件";
        ShowDetail();
    }

    private static string FormatCheck(LibraryRow r) => r.VersionDiff switch
    {
        "未確認" => "",
        "一致" => "一致",
        _ => r.CheckedVersion ?? "差異あり",
    };

    private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _rows.Count) { return; }
        var row = _rows[e.RowIndex];

        if (_grid.Columns[e.ColumnIndex].Name == "win")
        {
            var (back, fore) = UiTheme.NoteColors(row.WindowsNote);
            if (back != Color.Empty)
            {
                e.CellStyle!.BackColor = back;
                e.CellStyle.ForeColor = fore;
                e.CellStyle.Font = UiTheme.Bold;
            }
        }
        else if (_grid.Columns[e.ColumnIndex].Name == "stale" && row.IsStale)
        {
            e.CellStyle!.BackColor = UiTheme.StaleBg;
            e.CellStyle.ForeColor = UiTheme.StaleText;
            e.CellStyle.Font = UiTheme.Bold;
        }
        else if (_grid.Columns[e.ColumnIndex].Name == "chk" && row.VersionDiff == "差異あり")
        {
            e.CellStyle!.ForeColor = UiTheme.Danger;
            e.CellStyle.Font = UiTheme.Bold;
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
        var days = r.DaysSinceRelease(baseDate);

        _detail.Clear();
        AppendHeading(r.PackageName + "  " + r.LatestVersion);
        AppendPair("分類", r.CategoryName);
        AppendPair("最新版", r.LatestVersion);
        AppendPair("公開日", r.ReleasedOn is null
            ? "—"
            : $"{r.ReleasedOn:yyyy-MM-dd}（調査基準日から {days:N0} 日前{(r.IsStale ? "・2 年以上更新なし" : "")}）");
        AppendPair("対応 Python", r.RequiresPython ?? "（記載なし＝制限なし）");
        AppendPair("ライセンス", r.LicenseName ?? "（PyPI のメタデータ未設定。LICENSE ファイルで確認のこと）");
        AppendPair("Windows 留意", r.WindowsNote == WindowsNote.None ? "制約なし（pip install のみで導入可）" : r.WindowsNote);
        AppendPair("用途・特徴", r.Description ?? "—");

        if (r.CheckedAt is not null)
        {
            AppendPair("PyPI 再取得", $"{r.CheckedVersion}（{r.CheckStatus}・{r.CheckedAt:yyyy-MM-dd HH:mm} 実行）");
        }

        // 導入コマンドの例
        AppendHeading2("導入コマンド");
        AppendMono($"uv add {r.PackageName}");
        AppendMono($"pip install {r.PackageName}");

        AppendHeading2("対応 Python の判定");
        foreach (var series in new[] { "3.10", "3.11", "3.12", "3.13", "3.14", "3.15" })
        {
            var ok = PythonSpec.Allows(r.RequiresPython, series);
            AppendMono($"  Python {series}  {(ok ? "○ 導入可" : "× 対象外")}");
        }
    }

    private void AppendHeading(string text)
    {
        _detail.SelectionFont = UiTheme.Heading;
        _detail.SelectionColor = UiTheme.Navy;
        _detail.AppendText(text + Environment.NewLine + Environment.NewLine);
    }

    private void AppendHeading2(string text)
    {
        _detail.SelectionFont = UiTheme.SubHeading;
        _detail.SelectionColor = UiTheme.Blue;
        _detail.AppendText(Environment.NewLine + text + Environment.NewLine);
    }

    private void AppendPair(string key, string value)
    {
        _detail.SelectionFont = UiTheme.Bold;
        _detail.SelectionColor = UiTheme.Gray;
        _detail.AppendText($"{key}　");
        _detail.SelectionFont = UiTheme.Base;
        _detail.SelectionColor = Color.Black;
        _detail.AppendText(value + Environment.NewLine);
    }

    private void AppendMono(string text)
    {
        _detail.SelectionFont = UiTheme.Mono;
        _detail.SelectionColor = Color.Black;
        _detail.AppendText(text + Environment.NewLine);
    }

    private void ExportCsv()
    {
        using var dlg = new SaveFileDialog
        {
            Title = "ライブラリ一覧を CSV で保存",
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"ライブラリ一覧_{DateTime.Now:yyyyMMdd}.csv",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) { return; }

        try
        {
            string[] headers =
            [
                "No", "パッケージ名", "分類", "最新版", "公開日", "対応Python",
                "ライセンス", "Windows留意", "更新2年以上前", "再取得結果", "用途・特徴",
            ];
            var rows = _rows.Select(r => new string?[]
            {
                r.SeqNo.ToString(), r.PackageName, r.CategoryName, r.LatestVersion,
                r.ReleasedOn?.ToString("yyyy-MM-dd"), r.RequiresPython, r.LicenseName,
                r.WindowsNote, r.IsStale ? "○" : "", FormatCheck(r), r.Description,
            });
            // Excel で開く前提のため BOM 付き UTF-8
            CsvExporter.Write(dlg.FileName, headers, rows);
            MessageBox.Show(this, $"{_rows.Count:N0} 件を書き出しました。{Environment.NewLine}{dlg.FileName}",
                "CSV 出力", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowError(this, ex, "CSV 出力に失敗しました");
        }
    }
}
