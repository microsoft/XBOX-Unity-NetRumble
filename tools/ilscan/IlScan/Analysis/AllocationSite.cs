using System.Collections.Immutable;
using IlScan.Debugging;
using IlScan.Metadata;

namespace IlScan.Analysis;

/// <summary>What the classifier found for one IL instruction.</summary>
public readonly record struct AllocationFinding(string Category, string Operand, string Note, string OnceReason);

/// <summary>One allocating IL instruction in a scanned method.</summary>
public sealed record AllocationSite(
    MethodDefinitionRef Method,
    int ILOffset,
    string OpCode,
    string Category,
    string Operand,
    string Note,
    string OnceReason,
    SourceLocation? Location)
{
    public bool Once => OnceReason.Length > 0;
}

/// <summary>A <c>constrained.</c> callvirt that the classifier cannot decide, with the type comparisons that it could not make.</summary>
public sealed record UnresolvedBox(MethodTarget Target, ImmutableArray<UnresolvedComparison> Comparisons);

/// <summary>
/// One type comparison that the classifier could not make at a <c>constrained.</c> callvirt, so the call has no site: it
/// possibly does not box.
/// </summary>
public sealed record UnresolvedComparisonSite(MethodDefinitionRef Method, int ILOffset, MethodTarget Target, UnresolvedComparison Comparison, SourceLocation? Location);
