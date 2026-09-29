using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.App.Tabs;
using PyLibGuide.Core;

namespace PyLibGuide.App;

internal sealed class MainForm : Form
{
    private readonly SurveyServices _services;
    private readonly TabControl _tabs = new();
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusDb = new();
    private readonly ToolStripStatusLabel _statusCount = new();
    private readonly ToolStripStatusLabel _statusBase = new();

    private readonly DashboardTab _dashboard = new() { TabTitle = "① ダッシュボード" };
    private readonly LibraryTab _library = new() { TabTitle = "② ライブラリ一覧" };
    private readonly ParameterTab _parameter = new() { TabTitle = "③ パラメータ参照" };
    private readonly RuntimeTab _runtime = new() { TabTitle = "④ ランタイム／EOL" };
    private readonly VersionCheckTab _versionCheck = new() { TabTitle = "⑤ 最新版チェック" };
    private readonly StarterSetTab _starter = new() { TabTitle = "⑥ スターターセット" };
    private readonly SourceTab _source = new() { TabTitle = "⑦ 出典一覧" };
    private readonly ImportTab _import = new() { TabTitle = "⑧ データ取込" };
    private readonly SpecUpdateTab _specUpdate = new() { TabTitle = "⑨ 仕様更新" };

    private TabBase[] AllTabs =>
        [_dashboard, _library, _parameter, _runtime, _versionCheck, _starter, _source, _import, _specUpdate];

    internal MainForm(SurveyServices services)
    {
        _services = services;

        Text = "Python 最新ライブラリ調査ビューア";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1100, 700);
        ClientSize = new Size(1500, 940);
        Font = UiTheme.Base;
        BackColor = Color.White;

        BuildMenu();
        BuildTabs();
        BuildStatus();

        Shown += (_, _) => OnShownFirst();
    }

    private void BuildTabs()
    {
        _tabs.Dock = DockStyle.Fill;
        _tabs.Font = UiTheme.Base;
        _tabs.Padding = new Point(14, 5);

        foreach (var tab in AllTabs)
        {
            tab.Attach(_services);
            var page = new TabPage(tab.TabTitle) { BackColor = Color.White, Padding = new Padding(0) };
            page.Controls.Add(tab);
            _tabs.TabPages.Add(page);
        }

        _tabs.SelectedIndexChanged += (_, _) => CurrentTab()?.EnsureLoaded();
        _import.Imported += (_, _) => ReloadAll();
        _specUpdate.Applied += (_, _) => ReloadAll();

        // Dock=Fill は Top/Bottom より先に Add する
        Controls.Add(_tabs);
    }

    private void BuildMenu()
    {
        var menu = new MenuStrip { Font = UiTheme.Base };

        var file = new ToolStripMenuItem("ファイル(&F)");
        file.DropDownItems.Add(NewItem("報告書(Word)を開く", () => OpenPath(_services.Settings.ReportDocxPath, "報告書(Word)")));
        file.DropDownItems.Add(NewItem("報告書(HTML)を開く", () => OpenPath(_services.Settings.ReportHtmlPath, "報告書(HTML)")));
        file.DropDownItems.Add(NewItem("パラメータシートを開く", () => OpenPath(_services.Settings.ParameterSheetPath, "パラメータシート")));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(NewItem("終了(&X)", Close));
        menu.Items.Add(file);

        var data = new ToolStripMenuItem("データ(&D)");
        data.DropDownItems.Add(NewItem("すべて再読み込み(&R)", ReloadAll, Keys.F5));
        data.DropDownItems.Add(NewItem("データ取込タブを開く", () => _tabs.SelectedIndex = 7));
        data.DropDownItems.Add(NewItem("仕様更新タブを開く", () => _tabs.SelectedIndex = 8));
        menu.Items.Add(data);

        var help = new ToolStripMenuItem("ヘルプ(&H)");
        help.DropDownItems.Add(NewItem("このアプリについて(&A)", ShowAbout));
        menu.Items.Add(help);

        MainMenuStrip = menu;
        Controls.Add(menu);
    }

    private static ToolStripMenuItem NewItem(string text, Action action, Keys shortcut = Keys.None)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += (_, _) => action();
        if (shortcut != Keys.None)
        {
            item.ShortcutKeys = shortcut;
            item.ShowShortcutKeys = true;
        }
        return item;
    }

    private void BuildStatus()
    {
        _status.Font = UiTheme.Base;
        _statusDb.Spring = false;
        _statusCount.Spring = true;
        _statusCount.TextAlign = ContentAlignment.MiddleLeft;
        _status.Items.AddRange([_statusDb, _statusCount, _statusBase]);
        Controls.Add(_status);
    }

    private TabBase? CurrentTab() =>
        _tabs.SelectedIndex >= 0 && _tabs.SelectedIndex < AllTabs.Length ? AllTabs[_tabs.SelectedIndex] : null;

    private void OnShownFirst()
    {
        UpdateStatus();

        if (!_services.Repository.HasData())
        {
            _tabs.SelectedIndex = 7;   // データが無ければ取込タブから始める
            _import.EnsureLoaded();
            MessageBox.Show(this,
                "データが取り込まれていません。" + Environment.NewLine + Environment.NewLine
                + "⑧ データ取込 タブで「① データベースを準備」→「② パラメータシートを取り込む」の順に実行してください。",
                "初回セットアップ", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _dashboard.EnsureLoaded();
    }

    private void ReloadAll()
    {
        foreach (var tab in AllTabs)
        {
            if (tab.Loaded) { tab.Reload(); }
        }
        CurrentTab()?.EnsureLoaded();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var (ok, msg) = _services.Factory.TestConnection();
        _statusDb.Text = ok ? "DB 接続 OK" : "DB 未接続";
        _statusDb.ForeColor = ok ? UiTheme.Ok : UiTheme.Danger;

        try
        {
            var survey = _services.Repository.GetSurvey();
            _statusCount.Text = survey is null
                ? msg
                : $"{survey.DocNo}　{survey.DocVersion}　ライブラリ {survey.LibraryCount:N0} 件 / 出典 {survey.SourceCount} 件";
            _statusBase.Text = survey is null
                ? ""
                : survey.SpecUpdatedAt is null
                    ? $"調査基準日 {survey.BaseDate:yyyy-MM-dd}"
                    : $"調査基準日 {survey.BaseDate:yyyy-MM-dd}　仕様更新 {survey.SpecUpdatedAt:yyyy-MM-dd HH:mm} 反映済";
            _statusBase.ForeColor = survey?.SpecUpdatedAt is null ? System.Drawing.Color.Black : UiTheme.Warn;
        }
        catch (Exception ex)
        {
            _statusCount.Text = ex.Message;
            _statusBase.Text = "";
        }
    }

    private void OpenPath(string path, string label)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            MessageBox.Show(this, $"{label} が見つかりません。{Environment.NewLine}{path}",
                "ファイルを開く", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "ファイルを開く", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            "Python 最新ライブラリ調査ビューア" + Environment.NewLine + Environment.NewLine
            + "報告書「Python 最新ライブラリ調査報告書（PY-SRV-2026-001）」および" + Environment.NewLine
            + "別紙パラメータシートの内容を参照するためのアプリケーションです。" + Environment.NewLine + Environment.NewLine
            + "データ源: " + (_services.Settings.ParameterSheetPath is { Length: > 0 } p ? p : "(未設定)") + Environment.NewLine
            + "接続先  : " + _services.Settings.ConnectionString,
            "このアプリについて", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>
    /// 各タブを順に表示して PNG に保存する（--shots 用）。
    /// 別プロセスから UI Automation を当てると不安定なので、自プロセス内で撮る。
    /// </summary>
    internal void CaptureAllTabs(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);

        for (var i = 0; i < _tabs.TabPages.Count; i++)
        {
            _tabs.SelectedIndex = i;
            AllTabs[i].EnsureLoaded();

            // レイアウトと描画が終わるまでメッセージを処理させる
            for (var n = 0; n < 6; n++)
            {
                Application.DoEvents();
                Thread.Sleep(120);
            }
            Refresh();
            Application.DoEvents();

            using var bmp = new Bitmap(Width, Height);
            DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
            var name = $"{i + 1:00}_{SafeName(AllTabs[i].TabTitle)}.png";
            bmp.Save(Path.Combine(outputDirectory, name), ImageFormat.Png);
            Console.WriteLine($"saved {name}");
        }
    }

    private static string SafeName(string title)
    {
        var s = title;
        foreach (var c in Path.GetInvalidFileNameChars()) { s = s.Replace(c, '_'); }
        // 丸数字（①〜⑳）はファイル名から落とす。連番は呼び出し側で付けている。
        s = new string([.. s.Where(c => c is < '①' or > '⑳')]);
        return s.Replace("／", "-").Replace(" ", "").Trim();
    }
}
