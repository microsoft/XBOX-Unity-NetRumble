using System.Collections.Generic;
using System.Linq;
using UnityBuild.Compilation;
using UnityBuild.Planning;

namespace UnityBuild.Reports;

/// <summary>
/// The pass rule, in one place: a profile passes when every assembly that it must compile compiles with zero errors,
/// no PlayFab adapter assembly has a warning, and no assembly of the warning rule has a warning. Analyzer warnings count
/// too. profiles.json names the PlayFab adapter assemblies and the assemblies of the warning rule.
/// </summary>
internal static class BuildVerdict
{
    // The failure reasons name this many warnings of the warning rule. The report lists all of them.
    private const int NamedRuleWarnings = 10;

    public static IReadOnlyList<string> FailureReasons(ProfilePlan plan, IReadOnlyList<CompileResult> results, IReadOnlyList<string> catalogProblems, WarningPolicy warnings)
    {
        var reasons = new List<string>();
        if (catalogProblems.Count > 0)
        {
            reasons.Add($"{catalogProblems.Count} project setup problem(s).");
        }
        if (plan.Problems.Count > 0)
        {
            reasons.Add($"{plan.Problems.Count} profile problem(s).");
        }
        if (plan.Blocked.Count > 0)
        {
            reasons.Add($"{plan.Blocked.Count} assembly(ies) cannot build: {string.Join(", ", plan.Blocked.Select(b => b.Definition.Name))}.");
        }
        List<string> failed = results.Where(r => r.Outcome == AssemblyOutcome.Failed).Select(r => r.Assembly.Name).ToList();
        if (failed.Count > 0)
        {
            reasons.Add($"{failed.Count} assembly(ies) failed to compile: {string.Join(", ", failed)}.");
        }
        List<string> notBuilt = results.Where(r => r.Outcome == AssemblyOutcome.NotBuilt).Select(r => r.Assembly.Name).ToList();
        if (notBuilt.Count > 0)
        {
            reasons.Add($"{notBuilt.Count} assembly(ies) were not built because a reference failed: {string.Join(", ", notBuilt)}.");
        }
        int kitWarnings = PlayFabAdapterWarnings(results, warnings).Count;
        if (kitWarnings > 0)
        {
            reasons.Add($"{kitWarnings} The PlayFab adapter warning(s). The PlayFab adapter must have zero warnings.");
        }
        IReadOnlyList<string> ruleWarnings = NamedRuleWarningList(results, warnings);
        if (ruleWarnings.Count > 0)
        {
            reasons.Add($"{ruleWarnings.Count} warning(s) in assemblies of the warning rule ({string.Join(", ", warnings.Rule.NamePrefixes)}). They must have zero warnings.");
            reasons.AddRange(ruleWarnings.Take(NamedRuleWarnings).Select(w => "Warning rule: " + w));
            if (ruleWarnings.Count > NamedRuleWarnings)
            {
                reasons.Add($"Warning rule: {ruleWarnings.Count - NamedRuleWarnings} more warning(s) in the report.");
            }
        }
        return reasons;
    }

    public static IReadOnlyList<string> PlayFabAdapterWarnings(IReadOnlyList<CompileResult> results, WarningPolicy warnings)
    {
        return Warnings(results.Where(r => warnings.IsKit(r.Assembly.Name)));
    }

    public static IReadOnlyList<string> WarningRuleWarnings(IReadOnlyList<CompileResult> results, WarningPolicy warnings)
    {
        return Warnings(results.Where(r => warnings.IsRuleAssembly(r.Assembly.Name)));
    }

    public static IReadOnlyList<string> ThirdPartyWarnings(IReadOnlyList<CompileResult> results, WarningPolicy warnings)
    {
        return Warnings(results.Where(r => !warnings.IsKit(r.Assembly.Name) && !warnings.IsRuleAssembly(r.Assembly.Name)));
    }

    private static IReadOnlyList<string> Warnings(IEnumerable<CompileResult> results)
    {
        var list = new List<string>();
        foreach (CompileResult result in results)
        {
            list.AddRange(result.Assembly.SetupWarnings.Select(w => $"{result.Assembly.Name}: {w}"));
            list.AddRange(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning).Select(d => $"{result.Assembly.Name}: {d}"));
        }
        return list;
    }

    // The warnings of the warning rule as the failure reasons name them: each file relative to the project root.
    private static IReadOnlyList<string> NamedRuleWarningList(IReadOnlyList<CompileResult> results, WarningPolicy warnings)
    {
        var list = new List<string>();
        foreach (CompileResult result in results.Where(r => warnings.IsRuleAssembly(r.Assembly.Name)))
        {
            list.AddRange(result.Assembly.SetupWarnings.Select(w => $"{result.Assembly.Name}: {w}"));
            list.AddRange(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning).Select(d => warnings.Name(result.Assembly.Name, d)));
        }
        return list;
    }
}
