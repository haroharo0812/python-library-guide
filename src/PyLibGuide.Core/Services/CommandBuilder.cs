using System.Text;
using PyLibGuide.Core.Models;

namespace PyLibGuide.Core.Services;

/// <summary>スターターセットから導入コマンド文字列を組み立てる。</summary>
public static class CommandBuilder
{
    public enum Tool { Uv, Pip, Requirements }

    public static string Build(StarterSet set, Tool tool, string pythonVersion = "3.14")
    {
        ArgumentNullException.ThrowIfNull(set);

        var runtime = set.Items.Where(i => !i.IsDev && i.ExtraNote is null)
                               .Select(i => i.PackageName).ToArray();
        var dev = set.Items.Where(i => i.IsDev).Select(i => i.PackageName).ToArray();
        var extras = set.Items.Where(i => i.ExtraNote is not null)
                              .Select(i => i.ExtraNote!).ToArray();

        var sb = new StringBuilder();
        sb.AppendLine($"# {set.SetCode}：{set.Purpose}");

        switch (tool)
        {
            case Tool.Uv:
                sb.AppendLine($"uv init myapp");
                sb.AppendLine($"cd myapp");
                sb.AppendLine($"uv python pin {pythonVersion}");
                sb.AppendLine("uv add " + Join(runtime));
                if (dev.Length > 0) { sb.AppendLine("uv add --dev " + Join(dev)); }
                sb.AppendLine("uv run python -c \"print('ok')\"");
                break;

            case Tool.Pip:
                sb.AppendLine($"py -{pythonVersion} -m venv .venv");
                sb.AppendLine(@".\.venv\Scripts\Activate.ps1");
                sb.AppendLine("python -m pip install --upgrade pip");
                sb.AppendLine("pip install " + Join(runtime));
                if (dev.Length > 0) { sb.AppendLine("pip install " + Join(dev)); }
                break;

            case Tool.Requirements:
                foreach (var p in runtime) { sb.AppendLine(p); }
                if (dev.Length > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("# --- 開発用 ---");
                    foreach (var p in dev) { sb.AppendLine(p); }
                }
                break;
        }

        if (extras.Length > 0 && tool != Tool.Requirements)
        {
            sb.AppendLine();
            foreach (var e in extras) { sb.AppendLine("# " + e); }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>空白を含むパッケージ指定は引用符で囲む（fastapi[standard] など）。</summary>
    private static string Join(IEnumerable<string> packages) =>
        string.Join(' ', packages.Select(p => p.Contains('[') || p.Contains(' ') ? $"\"{p}\"" : p));
}
