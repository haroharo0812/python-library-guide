using System.ComponentModel;
using System.Windows.Forms;
using PyLibGuide.App.Controls;
using PyLibGuide.Core;

namespace PyLibGuide.App.Tabs;

/// <summary>各タブの共通処理。</summary>
internal abstract class TabBase : UserControl
{
    protected SurveyServices Services { get; private set; } = null!;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Loaded { get; private set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string TabTitle { get; init; } = "";

    internal void Attach(SurveyServices services)
    {
        Services = services;
        Dock = DockStyle.Fill;
        BackColor = System.Drawing.Color.White;
        Font = UiTheme.Base;
        BuildUi();
    }

    /// <summary>コントロールを組み立てる。データ読み込みは行わない。</summary>
    protected abstract void BuildUi();

    /// <summary>データを読み直す。タブを最初に開いたときと、明示的な再読込で呼ばれる。</summary>
    protected abstract void LoadData();

    /// <summary>初回表示時だけ読み込む。</summary>
    internal void EnsureLoaded()
    {
        if (Loaded) { return; }
        Loaded = true;
        SafeLoad();
    }

    internal void Reload()
    {
        Loaded = true;
        SafeLoad();
    }

    private void SafeLoad()
    {
        try
        {
            using var _ = new WaitCursorScope();
            LoadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                $"データの読み込みに失敗しました。{Environment.NewLine}{Environment.NewLine}{ex.Message}",
                "読み込みエラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected static void ShowError(IWin32Window owner, Exception ex, string title = "エラー")
    {
        MessageBox.Show(owner, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}

internal sealed class WaitCursorScope : IDisposable
{
    private readonly Cursor _previous = Cursor.Current ?? Cursors.Default;
    public WaitCursorScope() => Cursor.Current = Cursors.WaitCursor;
    public void Dispose() => Cursor.Current = _previous;
}
