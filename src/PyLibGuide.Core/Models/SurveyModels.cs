namespace PyLibGuide.Core.Models;

/// <summary>Windows 上の留意区分。Excel「Windows留意」列の値をそのまま用いる。</summary>
public static class WindowsNote
{
    public const string None = "—";
    public const string WindowsOnly = "Windows専用";
    public const string WslRecommended = "WSL/別環境推奨";
    public const string ExternalDependency = "外部依存/ビルド注意";

    public static readonly string[] All = [None, WindowsOnly, WslRecommended, ExternalDependency];
}

/// <summary>PyPI 最新版チェックの結果区分。</summary>
public static class CheckStatus
{
    public const string Same = "一致";
    public const string Updated = "新しい版あり";
    public const string Older = "調査時より古い";
    public const string NotFound = "取得できず";
    public const string Error = "エラー";
}

public sealed class SurveyInfo
{
    public string DocNo { get; init; } = "";
    public string DocVersion { get; init; } = "";
    public DateOnly IssuedOn { get; init; }
    public DateOnly BaseDate { get; init; }
    public string TargetEnv { get; init; } = "";
    public string Confidentiality { get; init; } = "";
    public int LibraryCount { get; init; }
    public int SourceCount { get; init; }
    public DateTime ImportedAt { get; init; }
    public string? SourceFile { get; init; }

    /// <summary>公開元からの差分を反映した日時。未反映なら null。</summary>
    public DateTime? SpecUpdatedAt { get; init; }
}

public sealed class LibraryRow
{
    public int LibraryId { get; init; }
    public int SeqNo { get; init; }
    public string PackageName { get; init; } = "";
    public string CategoryName { get; init; } = "";
    public string LatestVersion { get; init; } = "";
    public DateOnly? ReleasedOn { get; init; }
    public string? RequiresPython { get; init; }
    public string? LicenseName { get; init; }
    public string WindowsNote { get; init; } = Models.WindowsNote.None;
    public bool IsStale { get; init; }
    public string? Description { get; init; }
    public string? CheckedVersion { get; init; }
    public DateTime? CheckedAt { get; init; }
    public string? CheckStatus { get; init; }
    public string VersionDiff { get; init; } = "";

    /// <summary>最終リリースからの経過日数。公開日が無い場合は null。</summary>
    public int? DaysSinceRelease(DateOnly asOf) =>
        ReleasedOn is null ? null : asOf.DayNumber - ReleasedOn.Value.DayNumber;
}

public sealed class CategorySummary
{
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = "";
    public int SortNo { get; init; }
    public int LibraryCount { get; init; }
    public int WinOnlyCount { get; init; }
    public int WslCount { get; init; }
    public int ExtDepCount { get; init; }
    public int StaleCount { get; init; }
}

public sealed class RuntimeRow
{
    public int RuntimeId { get; init; }
    public string Series { get; init; } = "";
    public string? LatestPatch { get; init; }
    public string? FirstRelease { get; init; }
    public string? BugfixEnd { get; init; }
    public string? Eol { get; init; }
    public string? StatusName { get; init; }
    public string? Spec0Drop { get; init; }
    public string? FreeThreaded { get; init; }
    public string? Remarks { get; init; }
    public string? Confidence { get; init; }
    public int SortNo { get; init; }
}

public sealed class SourceRow
{
    public int SourceId { get; init; }
    public int SeqNo { get; init; }
    public string CategoryName { get; init; } = "";
    public string Title { get; init; } = "";
    public string Url { get; init; } = "";
    public string? CheckedNote { get; init; }
    public int? LastStatus { get; init; }
    public DateTime? LastChecked { get; init; }
}

public sealed class SheetInfo
{
    public int SheetId { get; init; }
    public string SheetName { get; init; } = "";
    public string? SheetTitle { get; init; }
    public string? SheetNote { get; init; }
    public int RowCount { get; init; }
    public int SortNo { get; init; }
    public override string ToString() => SheetName;
}

public sealed class SheetData
{
    public SheetInfo Info { get; init; } = new();
    public IReadOnlyList<string> Headers { get; init; } = [];
    public IReadOnlyList<int> WidthHints { get; init; } = [];
    public IReadOnlyList<string?[]> Rows { get; init; } = [];
}

public sealed class StarterSet
{
    public int SetId { get; init; }
    public string SetCode { get; init; } = "";
    public string Purpose { get; init; } = "";
    public string? GpuNote { get; init; }
    public string? Remarks { get; init; }
    public int SortNo { get; init; }
    public List<StarterItem> Items { get; } = [];
    public override string ToString() => $"{SetCode}：{Purpose}";
}

public sealed class StarterItem
{
    public int ItemNo { get; init; }
    public string PackageName { get; init; } = "";
    public bool IsDev { get; init; }
    public string? ExtraNote { get; init; }
}

public sealed class VersionCheckResult
{
    public string PackageName { get; init; } = "";
    public string? OldVersion { get; init; }
    public string? NewVersion { get; init; }
    public DateOnly? ReleasedOn { get; init; }
    public string StatusName { get; init; } = "";
    public string? Message { get; init; }
}

public sealed class ImportResult
{
    public bool Succeeded { get; init; }
    public string SourceFile { get; init; } = "";
    public int CategoryCount { get; init; }
    public int LibraryCount { get; init; }
    public int RuntimeCount { get; init; }
    public int SourceCount { get; init; }
    public int SheetCount { get; init; }
    public int CellCount { get; init; }
    public TimeSpan Elapsed { get; init; }
    public string Detail { get; init; } = "";
}
