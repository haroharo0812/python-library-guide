using System.Windows.Forms;
using PyLibGuide.Core;
using PyLibGuide.Core.Data;

namespace PyLibGuide.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        AppSettings settings;
        try
        {
            settings = AppSettings.Load();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"appsettings.json を読めませんでした。{Environment.NewLine}{ex.Message}",
                "起動エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        var services = new SurveyServices(settings);

        // 画面確認用：全タブを順に開いて PNG 保存し、そのまま終了する
        var shotsIndex = Array.FindIndex(args, a => a.Equals("--shots", StringComparison.OrdinalIgnoreCase));
        if (shotsIndex >= 0)
        {
            var dir = shotsIndex + 1 < args.Length
                ? args[shotsIndex + 1]
                : Path.Combine(AppContext.BaseDirectory, "shots");
            return RunCapture(services, dir);
        }

        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) { ShowFatal(ex); }
        };

        Application.Run(new MainForm(services));
        return 0;
    }

    private static int RunCapture(SurveyServices services, string directory)
    {
        try
        {
            using var form = new MainForm(services);
            form.Show();
            Application.DoEvents();
            form.CaptureAllTabs(directory);
            form.Close();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 9;
        }
    }

    private static void ShowFatal(Exception ex)
    {
        MessageBox.Show(
            $"予期しないエラーが発生しました。{Environment.NewLine}{Environment.NewLine}{ex.Message}",
            "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
