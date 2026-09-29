using System.Drawing;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core.Models;

namespace PyLibGuide.App.Tabs;

/// <summary>① 調査の全体像。件数・分類別内訳・要対応事項をひと目で分かるようにする。</summary>
internal sealed class DashboardTab : TabBase
{
    private readonly FlowLayoutPanel _tiles = new();
    private readonly Label _surveyLabel = new();
    private readonly BarChart _categoryChart = new();
    private readonly BarChart _yearChart = new();
    private readonly BarChart _pythonChart = new();
    private readonly DataGridView _actionGrid = new();

    protected override void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(12),
            BackColor = Color.White,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));   // 調査情報
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));   // KPI タイル
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));    // グラフ
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));    // 要対応事項
        Controls.Add(root);

        // --- 調査情報 ---
        _surveyLabel.Dock = DockStyle.Fill;
        _surveyLabel.Font = UiTheme.Base;
        _surveyLabel.ForeColor = UiTheme.Gray;
        _surveyLabel.TextAlign = ContentAlignment.MiddleLeft;
        var header = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.SubBg, Padding = new Padding(12, 6, 12, 6) };
        header.Controls.Add(_surveyLabel);
        root.Controls.Add(header, 0, 0);

        // --- KPI タイル ---
        _tiles.Dock = DockStyle.Fill;
        _tiles.FlowDirection = FlowDirection.LeftToRight;
        _tiles.WrapContents = false;
        _tiles.AutoScroll = true;
        _tiles.Padding = new Padding(0, 8, 0, 8);
        root.Controls.Add(_tiles, 0, 1);

        // --- グラフ ---
        var charts = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.White,
        };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));

        _categoryChart.Dock = DockStyle.Fill;
        _categoryChart.ChartTitle = "分類別の件数（29 分類）";
        _categoryChart.Margin = new Padding(0, 0, 8, 0);

        _yearChart.Dock = DockStyle.Fill;
        _yearChart.ChartTitle = "最終リリース年の分布";
        _yearChart.Margin = new Padding(0, 0, 8, 0);

        _pythonChart.Dock = DockStyle.Fill;
        _pythonChart.ChartTitle = "対応 Python の記載（上位 12）";

        charts.Controls.Add(_categoryChart, 0, 0);
        charts.Controls.Add(_yearChart, 1, 0);
        charts.Controls.Add(_pythonChart, 2, 0);
        root.Controls.Add(charts, 0, 2);

        // --- 要対応事項 ---
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.White };
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var caption = UiTheme.SectionLabel("要対応事項（報告書 第3章 表3-2）");
        caption.Dock = DockStyle.Fill;
        bottom.Controls.Add(caption, 0, 0);

        UiTheme.Style(_actionGrid);
        _actionGrid.Dock = DockStyle.Fill;
        _actionGrid.Columns.Add(NewCol("no", "No", 52));
        _actionGrid.Columns.Add(NewCol("item", "対応事項", 420));
        _actionGrid.Columns.Add(NewCol("due", "期限", 150));
        _actionGrid.Columns.Add(NewCol("scope", "影響範囲", 270));
        _actionGrid.Columns.Add(NewCol("effort", "工数の目安", 90));
        bottom.Controls.Add(_actionGrid, 0, 1);

        root.Controls.Add(bottom, 0, 3);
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
        var repo = Services.Repository;
        var survey = repo.GetSurvey();
        var libs = repo.GetLibraries();
        var categories = repo.GetCategorySummary();

        _surveyLabel.Text = survey is null
            ? "データが取り込まれていません。⑧ データ取込 タブから取り込んでください。"
            : $"文書番号 {survey.DocNo}　{survey.DocVersion}　発行 {survey.IssuedOn:yyyy-MM-dd}　"
              + $"調査基準日 {survey.BaseDate:yyyy-MM-dd}　対象環境 {survey.TargetEnv}　"
              + $"機密区分 {survey.Confidentiality}　（DB 取込 {survey.ImportedAt:yyyy-MM-dd HH:mm}）"
              + (survey.SpecUpdatedAt is null
                  ? ""
                  : $"{Environment.NewLine}※ 公開元からの差分を {survey.SpecUpdatedAt:yyyy-MM-dd HH:mm} に反映済みです。一部の内容は調査基準日時点のものではありません。");

        BuildTiles(libs, categories.Count);

        _categoryChart.SetData(categories.Select(c => (c.CategoryName, c.LibraryCount)));

        var years = repo.GetReleaseYearHistogram();
        _yearChart.SetData(years.Select(y => (
            y.Year.ToString(),
            y.Count,
            y.Year <= 2024 ? UiTheme.StaleText : UiTheme.Blue)));

        var pySpecs = repo.GetRequiresPythonHistogram().Take(12);
        _pythonChart.SetData(pySpecs.Select(p => (p.Spec, p.Count)));

        LoadActions();
    }

    private void BuildTiles(List<LibraryRow> libs, int categoryCount)
    {
        _tiles.Controls.Clear();
        AddTile("ライブラリ", libs.Count.ToString("N0"), "件", UiTheme.Navy);
        AddTile("分類", categoryCount.ToString(), "分類", UiTheme.Blue);
        AddTile("Windows 専用", libs.Count(l => l.WindowsNote == WindowsNote.WindowsOnly).ToString(), "件", UiTheme.WinOnlyText);
        AddTile("WSL/別環境推奨", libs.Count(l => l.WindowsNote == WindowsNote.WslRecommended).ToString(), "件", UiTheme.WslText);
        AddTile("外部依存/ビルド注意", libs.Count(l => l.WindowsNote == WindowsNote.ExternalDependency).ToString(), "件", UiTheme.ExtDepText);
        AddTile("更新 2 年以上前", libs.Count(l => l.IsStale).ToString(), "件", UiTheme.StaleText);
        AddTile("最新版と差異あり", libs.Count(l => l.VersionDiff == "差異あり").ToString(), "件", UiTheme.Danger);
        AddTile("未確認", libs.Count(l => l.VersionDiff == "未確認").ToString(), "件", UiTheme.Gray);
    }

    private void AddTile(string caption, string value, string unit, Color color)
    {
        var panel = new Panel
        {
            Width = 148,
            Height = 72,
            Margin = new Padding(0, 0, 8, 0),
            BackColor = UiTheme.SubBg,
            Padding = new Padding(10, 6, 10, 6),
        };
        var cap = new Label
        {
            Text = caption,
            Dock = DockStyle.Top,
            Height = 20,
            Font = UiTheme.Base,
            ForeColor = UiTheme.Gray,
            AutoEllipsis = true,
        };
        var val = new Label
        {
            Text = value + (string.IsNullOrEmpty(unit) ? "" : "  " + unit),
            Dock = DockStyle.Fill,
            Font = UiTheme.Big,
            ForeColor = color,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        // Dock=Fill は先に Add しないと Top のコントロールに隠れる
        panel.Controls.Add(val);
        panel.Controls.Add(cap);
        _tiles.Controls.Add(panel);
    }

    private void LoadActions()
    {
        _actionGrid.Rows.Clear();
        foreach (var a in ActionItems)
        {
            var i = _actionGrid.Rows.Add(a.No, a.Item, a.Due, a.Scope, a.Effort);
            if (a.Urgent)
            {
                _actionGrid.Rows[i].DefaultCellStyle.ForeColor = UiTheme.Danger;
                _actionGrid.Rows[i].DefaultCellStyle.Font = UiTheme.Bold;
            }
        }
    }

    private sealed record ActionItem(string No, string Item, string Due, string Scope, string Effort, bool Urgent);

    /// <summary>報告書 表3-2 の写し。出典は報告書側にあるため、ここでは一覧表示のみ行う。</summary>
    private static readonly ActionItem[] ActionItems =
    [
        new("A-1", "Python 3.10 を使用している環境の移行", "2026-10-31", "3.10 固定の本番環境", "中", true),
        new("A-2", "Python 3.15 の UTF-8 既定化への備え（全 open() への encoding 明示）", "2026-10-01 以降順次", "ファイル入出力を行う全コード", "大", true),
        new("A-3", "pandas 3.0 への移行（2.3 で警告解消後に実施）", "任意（3.0 適用時）", "pandas 利用コード全般", "大", false),
        new("A-4", "Windows 導入手順書の Python Install Manager 対応", "2027 年秋（3.16 提供開始）まで", "キッティング手順、開発環境構築手順", "小", false),
        new("A-5", "長いパス（LongPathsEnabled）の有効化", "即時", "全 Windows 端末", "小", true),
        new("A-6", "ロックファイルおよび脆弱性検査の CI 組み込み", "即時", "全プロジェクト", "中", false),
        new("A-7", "Python 3.12 を使用する科学計算系環境の移行検討", "2026-10（SPEC 0 打ち切り）", "NumPy / SciPy / scikit-learn 等の利用環境", "中", false),
    ];
}
