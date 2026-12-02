using System.Collections.Generic;
using System.Linq;
using AllocGate.Config;
using AllocGate.Findings;
using IlScan.Graph;

namespace AllocGate.Reports;

/// <summary>The gate's decision for one finding.</summary>
internal enum FindingStatus
{
    /// <summary>No allow-list rule allows the finding. It fails the gate.</summary>
    Failed,

    /// <summary>An allow-list rule allows the finding.</summary>
    Allowed,

    /// <summary>A class-library site on an exception path. The walk does not judge it (see the README).</summary>
    ExceptionPath,

    /// <summary>A class-library box that the next instruction only tests for null or unboxes again. The walk does not judge it.</summary>
    TransientBox,
}

/// <summary>How hot paths reach a method: every entry point that reaches it, the smallest depth, and one shortest chain.</summary>
internal sealed record FindingReach(IReadOnlyList<string> EntryPoints, int Depth, string Chain);

internal sealed record JudgedFinding(Finding Finding, FindingReach Reach, FindingStatus Status, int RuleIndex);

/// <summary>One hot-path entry point: from the configuration, or the group of methods marked [HotPath].</summary>
internal sealed record EntryPointSummary(string Id, string Label, string Source, IReadOnlyList<string> Roots, int ReachedScanned, int ReachedClassLibrary);

/// <summary>Calls that the walk did not follow, grouped by reason and target.</summary>
internal sealed record UnfollowedGroup(UnfollowedReason Reason, string Target, string TargetAssembly, int CallSites, string ExampleChain);

/// <summary>An allow-list rule with the number of findings that it allowed. A rule with none is stale.</summary>
internal sealed record RuleUse(int Index, AllowRule Rule, int Matches)
{
    public bool IsStale => Matches == 0;
}

internal sealed record AssemblyInput(string Name, string Path, string Sha256);

internal sealed record SetLastErrorReport(SetLastErrorCall Call, FindingReach Reach);

/// <summary>An SDK call with how hot paths reach its caller. The gate lists it and does not judge it.</summary>
internal sealed record SdkCallReport(SdkCall Call, FindingReach Reach);

/// <summary>
/// Everything the reports show. The gate passes when no finding fails, no rule is stale, and every PlayFab adapter assembly
/// that the profile needs was built. BoundFiles counts the files whose SHA-256 the gate checked against a build result.
/// SDK calls never fail the gate: the gate does not scan the SDK, and a separate measurement covers its garbage.
/// </summary>
internal sealed record GateResult(
    string ConfigPath,
    string? ConfigDescription,
    string AllowListPath,
    string? AllowListDescription,
    string? BuildResultPath,
    IReadOnlyList<AssemblyInput> Assemblies,
    IReadOnlyList<UnbuiltAssembly> UnbuiltAssemblies,
    IReadOnlyList<string> SdkAssemblies,
    string ClassLibrary,
    int? BoundFiles,
    IReadOnlyList<EntryPointSummary> EntryPoints,
    IReadOnlyList<JudgedFinding> Findings,
    IReadOnlyList<RuleUse> Rules,
    IReadOnlyList<SetLastErrorReport> SetLastErrorCalls,
    IReadOnlyList<SdkCallReport> SdkCalls,
    IReadOnlyList<UnfollowedGroup> Unfollowed,
    IReadOnlyList<PInvokeDeclaration> Declarations)
{
    public int FailedCount => Findings.Count(finding => finding.Status == FindingStatus.Failed);

    public int StaleRuleCount => Rules.Count(rule => rule.IsStale);

    /// <summary>The PlayFab adapter assemblies that failed to build or were blocked. A skipped assembly does not count.</summary>
    public int FailedBuildCount => UnbuiltAssemblies.Count(assembly => assembly.FailsGate);

    public bool Passed => FailedCount == 0 && StaleRuleCount == 0 && FailedBuildCount == 0;
}
