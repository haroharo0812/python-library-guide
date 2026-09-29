using System.Text;
using PyLibGuide.Core;
using PyLibGuide.Core.Data;

// 画面を出さずにデータ層だけを動かす確認用コマンド。
// 使い方:
//   PyLibGuide.UiSmoke schema <01_schema.sql>
//   PyLibGuide.UiSmoke import <パラメータシート.xlsx>
//   PyLibGuide.UiSmoke verify

Console.OutputEncoding = Encoding.UTF8;

var command = args.Length > 0 ? args[0].ToLowerInvariant() : "verify";
var settings = AppSettings.Load(AppContext.BaseDirectory);

// 実行ディレクトリに appsettings.json が無いので、既定値から探索し直す
if (string.IsNullOrWhiteSpace(settings.ParameterSheetPath))
{
    settings.ParameterSheetPath =
        AppSettings.FindUpwards(AppContext.BaseDirectory, AppSettings.DefaultSheetFileName) ?? "";
}

var services = new SurveyServices(settings);

try
{
    switch (command)
    {
        case "schema":
            {
                var path = args.Length > 1
                    ? args[1]
                    : AppSettings.FindUpwards(AppContext.BaseDirectory, Path.Combine("db", "01_schema.sql")) ?? "db/01_schema.sql";
                Console.WriteLine(services.EnsureDatabase(path));
                break;
            }

        case "import":
            {
                var path = args.Length > 1 ? args[1] : settings.ParameterSheetPath;
                if (string.IsNullOrWhiteSpace(path))
                {
                    Console.Error.WriteLine("パラメータシートのパスが分かりません。");
                    return 2;
                }
                Console.WriteLine($"取込元: {path}");
                var importer = services.CreateImporter();
                importer.Progress = m => Console.WriteLine("  " + m);
                var r = importer.Import(path);
                Console.WriteLine($"完了 {r.Elapsed.TotalSeconds:F1} 秒");
                Console.WriteLine($"  分類 {r.CategoryCount} / ライブラリ {r.LibraryCount} / ランタイム {r.RuntimeCount}");
                Console.WriteLine($"  出典 {r.SourceCount} / シート {r.SheetCount} / セル {r.CellCount}");
                break;
            }

        case "verify":
            {
                var repo = services.Repository;
                var (ok, msg) = services.Factory.TestConnection();
                Console.WriteLine(msg);
                if (!ok) { return 3; }

                var survey = repo.GetSurvey();
                Console.WriteLine(survey is null
                    ? "m_survey が空です（未取込）"
                    : $"調査 {survey.DocNo} {survey.DocVersion} 基準日={survey.BaseDate:yyyy-MM-dd} 取込={survey.ImportedAt:yyyy-MM-dd HH:mm}");

                var libs = repo.GetLibraries();
                Console.WriteLine($"ライブラリ {libs.Count} 件");
                Console.WriteLine($"  Windows専用        {libs.Count(l => l.WindowsNote == "Windows専用")}");
                Console.WriteLine($"  WSL/別環境推奨      {libs.Count(l => l.WindowsNote == "WSL/別環境推奨")}");
                Console.WriteLine($"  外部依存/ビルド注意 {libs.Count(l => l.WindowsNote == "外部依存/ビルド注意")}");
                Console.WriteLine($"  更新2年以上前       {libs.Count(l => l.IsStale)}");
                Console.WriteLine($"  公開日あり          {libs.Count(l => l.ReleasedOn is not null)}");
                Console.WriteLine($"  対応Python記載あり  {libs.Count(l => !string.IsNullOrEmpty(l.RequiresPython))}");

                Console.WriteLine($"分類 {repo.GetCategoryNames().Count} 件 / ランタイム {repo.GetRuntimes().Count} 件 / 出典 {repo.GetSources().Count} 件");

                var sheets = repo.GetSheets();
                Console.WriteLine($"汎用シート {sheets.Count} 枚");
                foreach (var s in sheets)
                {
                    var data = repo.GetSheetData(s);
                    Console.WriteLine($"  {s.SheetName,-24} 行={data.Rows.Count,4} 列={data.Headers.Count}");
                }

                var sets = repo.GetStarterSets();
                Console.WriteLine($"スターターセット {sets.Count} 種");
                foreach (var s in sets)
                {
                    Console.WriteLine($"  {s.SetCode} {s.Purpose,-34} 項目={s.Items.Count}");
                }

                // 代表的な整合確認
                var py311 = libs.Count(l => PyLibGuide.Core.Services.PythonSpec.Allows(l.RequiresPython, "3.11"));
                var py314 = libs.Count(l => PyLibGuide.Core.Services.PythonSpec.Allows(l.RequiresPython, "3.14"));
                Console.WriteLine($"Python 3.11 で入る {py311} 件 / 3.14 で入る {py314} 件");

                var numpy = libs.FirstOrDefault(l => l.PackageName == "numpy");
                Console.WriteLine(numpy is null
                    ? "  numpy が見つかりません"
                    : $"  numpy {numpy.LatestVersion} requires={numpy.RequiresPython} 公開={numpy.ReleasedOn}");
                break;
            }

        case "check":
            {
                // PyPI 照会の実動作確認。引数でパッケージ名を渡せる。
                var names = args.Length > 1
                    ? args[1..]
                    : ["pip", "numpy", "pandas", "torch", "anthropic", "存在しないパッケージ名XYZ"];
                using var client = services.CreatePyPiClient();
                var libs = services.Repository.GetLibraries()
                    .ToDictionary(l => l.PackageName, l => l.LatestVersion, StringComparer.OrdinalIgnoreCase);

                foreach (var name in names)
                {
                    libs.TryGetValue(name, out var surveyVersion);
                    var r = await client.CheckAsync(name, surveyVersion);
                    Console.WriteLine($"{r.PackageName,-26} 調査時={r.OldVersion ?? "—",-12} 現在={r.NewVersion ?? "—",-12} {r.StatusName}  {r.Message}");
                }
                break;
            }

        case "spec":
            {
                // spec probe / spec fetch <code> / spec apply [<code>] / spec peps
                var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "probe";
                var specRepo = services.SpecRepository;
                if (!specRepo.IsReady())
                {
                    Console.Error.WriteLine("仕様更新機能のテーブルがありません。db\\02_spec_update.sql を流してください。");
                    return 4;
                }
                var svc = services.CreateSpecUpdateService();
                var sources = specRepo.GetSources();

                if (sub == "probe")
                {
                    foreach (var s in sources)
                    {
                        var st = await svc.ProbeAsync(s);
                        Console.WriteLine($"{s.SourceCode,-6} {s.SourceName,-28} {(st is null ? "到達できず" : "HTTP " + st)}  {s.BaseUrl}");
                    }
                    break;
                }

                if (sub == "peps")
                {
                    foreach (var p in specRepo.GetPeps())
                    {
                        Console.WriteLine($"PEP {p.PepNo,-5} {p.StatusName,-12} py={p.PythonVersion ?? "—",-6} {(p.InSources ? "[出典]" : "      ")} {p.Title}");
                    }
                    break;
                }

                if (sub == "apply")
                {
                    var pending = specRepo.GetChanges(pendingOnly: true);
                    if (args.Length > 2)
                    {
                        pending = [.. pending.Where(c => c.SourceCode == args[2])];
                    }
                    Console.WriteLine($"未適用の差分 {pending.Count} 件を反映します。");
                    var n = specRepo.ApplyChanges(pending);
                    Console.WriteLine($"反映しました: {n} 件");
                    break;
                }

                // fetch
                var codes = args.Length > 2 ? args[2..] : [.. sources.Select(s => s.SourceCode)];
                var runId = Guid.NewGuid();
                foreach (var code in codes)
                {
                    var src = sources.FirstOrDefault(s => s.SourceCode == code);
                    if (src is null) { Console.Error.WriteLine($"不明な公開元: {code}"); continue; }

                    Console.WriteLine($"--- {src.SourceName} ({src.TargetName}) ---");
                    var last = "";
                    var progress = new Progress<PyLibGuide.Core.SpecUpdate.SpecUpdateService.Progress>(p =>
                    {
                        if (p.Total <= 1 || p.Done == p.Total || p.Message != last)
                        {
                            if (p.Total > 1 && p.Done % 100 != 0 && p.Done != p.Total) { return; }
                            Console.WriteLine("  " + p.Message);
                            last = p.Message;
                        }
                    });

                    var r = await svc.FetchAsync(src, runId, progress);
                    Console.WriteLine($"  結果={r.ResultName} HTTP={r.HttpStatus} {r.ByteCount:N0} bytes 項目={r.ItemCount:N0} 差分={r.Changes.Count:N0}");
                    if (r.SnapshotPath is not null) { Console.WriteLine($"  保存: {r.SnapshotPath}"); }
                    foreach (var c in r.Changes.Take(25))
                    {
                        Console.WriteLine($"    [{c.ChangeKind}] {c.TargetKind} {c.TargetKey} / {c.FieldName}: {c.OldValue ?? "—"} → {c.NewValue ?? "—"}");
                    }
                    if (r.Changes.Count > 25) { Console.WriteLine($"    ... 他 {r.Changes.Count - 25} 件"); }
                }
                break;
            }

        default:
            Console.Error.WriteLine($"不明なコマンド: {command}");
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"失敗: {ex.GetType().Name}: {ex.Message}");
    Console.Error.WriteLine(ex.StackTrace);
    return 9;
}

return 0;
