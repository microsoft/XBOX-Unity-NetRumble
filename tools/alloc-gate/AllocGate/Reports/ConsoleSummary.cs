using System;
using System.Linq;
using AllocGate.Config;
using AllocGate.Findings;

namespace AllocGate.Reports;

/// <summary>Prints the headline numbers, so the build log carries them.</summary>
internal static class ConsoleSummary
{
    public static void Print(GateResult result, string markdownPath, string jsonPath)
    {
        foreach (UnbuiltAssembly assembly in result.UnbuiltAssemblies)
        {
            Console.WriteLine(OneLine($"Not built{(assembly.FailsGate ? " (fails the gate)" : string.Empty)}: {assembly.Name} ({assembly.Status}). {assembly.Reason}"));
        }

        foreach (EntryPointSummary entryPoint in result.EntryPoints)
        {
            Console.WriteLine($"Entry point {entryPoint.Id} ({entryPoint.Source}): roots={entryPoint.Roots.Count}, "
                + $"reached methods: scanned={entryPoint.ReachedScanned}, class library={entryPoint.ReachedClassLibrary}");
        }

        foreach (FindingOrigin origin in Enum.GetValues<FindingOrigin>())
        {
            Console.WriteLine($"{origin}: failed={Count(result, origin, FindingStatus.Failed)}, allowed={Count(result, origin, FindingStatus.Allowed)}, "
                + $"not judged={Count(result, origin, FindingStatus.ExceptionPath) + Count(result, origin, FindingStatus.TransientBox)}");
        }

        Console.WriteLine($"Stale rules: {result.StaleRuleCount}. SDK calls (listed, not judged): {result.SdkCalls.Count}. "
            + $"Unfollowed call sites: {result.Unfollowed.Sum(group => group.CallSites)}.");
        Console.WriteLine($"Reports: {markdownPath} and {jsonPath}");
        Console.WriteLine(result.Passed
            ? "ALLOCATION GATE: PASS"
            : $"ALLOCATION GATE: FAIL ({result.FailedCount} failing findings, {result.StaleRuleCount} stale rules, {result.FailedBuildCount} The PlayFab adapter assemblies not built)");
    }

    private static int Count(GateResult result, FindingOrigin origin, FindingStatus status) =>
        result.Findings.Count(finding => finding.Finding.Origin == origin && finding.Status == status);

    /// <summary>The build result's text comes from package files, so control characters become spaces before it reaches the log.</summary>
    private static string OneLine(string text) => new(text.Select(character => char.IsControl(character) ? ' ' : character).ToArray());
}
