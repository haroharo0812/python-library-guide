namespace PyLibGuide.Core.Models;

/// <summary>仕様の公開元（データソース）。</summary>
public sealed class SpecSource
{
    public string SourceCode { get; init; } = "";
    public string SourceName { get; init; } = "";
    public string Publisher { get; init; } = "";
    public string BaseUrl { get; init; } = "";
    public string TargetName { get; init; } = "";
    public string? Description { get; init; }
    public bool IsEnabled { get; init; } = true;
    public int SortNo { get; init; }
    public DateTime? LastFetchedAt { get; init; }
    public int? LastStatus { get; init; }
    public string? LastNote { get; init; }

    public override string ToString() => $"{SourceName}（{TargetName}）";
}

/// <summary>公開元の種別コード。</summary>
public static class SpecSourceCode
{
    public const string PyPi = "pypi";
    public const string EndOfLife = "eol";
    public const string PythonOrg = "pyorg";
    public const string Peps = "peps";

    public static readonly string[] All = [PyPi, EndOfLife, PythonOrg, Peps];
}

public static class SpecTargetKind
{
    public const string Library = "ライブラリ";
    public const string Runtime = "ランタイム";
    public const string Pep = "PEP";
}

public static class SpecChangeKind
{
    public const string New = "新規";
    public const string Changed = "変更";
}

/// <summary>検出した 1 件の差分。</summary>
public sealed class SpecChange
{
    public long ChangeId { get; init; }
    public long FetchId { get; init; }
    public string SourceCode { get; init; } = "";
    public string TargetKind { get; init; } = "";
    public string TargetKey { get; init; } = "";
    public string FieldName { get; init; } = "";
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }
    public string ChangeKind { get; init; } = SpecChangeKind.Changed;
    public DateTime? AppliedAt { get; init; }

    public bool IsApplied => AppliedAt is not null;
}

/// <summary>1 回の取得の結果。</summary>
public sealed class SpecFetchResult
{
    public long FetchId { get; set; }
    public Guid RunId { get; init; }
    public string SourceCode { get; init; } = "";
    public DateTime StartedAt { get; init; }
    public DateTime? FinishedAt { get; set; }
    public int? HttpStatus { get; set; }
    public long? ByteCount { get; set; }
    public int ItemCount { get; set; }
    public string? SnapshotPath { get; set; }
    public string ResultName { get; set; } = "";
    public string? Message { get; set; }
    public List<SpecChange> Changes { get; } = [];

    /// <summary>実際に t_spec_change へ保存した件数。中止・失敗時は 0。</summary>
    public int PersistedChangeCount { get; set; }

    public const string Success = "成功";

    /// <summary>一部を取得できなかった。差分なしと取りこぼしを取り違えないための区分。</summary>
    public const string Partial = "一部失敗";
    public const string Failed = "失敗";
    public const string Skipped = "中止";
}

/// <summary>PEP の現況。</summary>
public sealed class PepRow
{
    public int PepNo { get; init; }
    public string? Title { get; init; }
    public string? StatusName { get; init; }
    public string? PepType { get; init; }
    public string? PythonVersion { get; init; }
    public string? PepUrl { get; init; }
    public bool InSources { get; init; }
    public DateTime? CheckedAt { get; init; }
}
