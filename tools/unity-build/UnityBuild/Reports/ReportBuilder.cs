using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityBuild.Assemblies;
using UnityBuild.Compilation;
using UnityBuild.Packages;
using UnityBuild.Planning;
using UnityBuild.Profiles;

namespace UnityBuild.Reports;

/// <summary>Turns the resolution, the plans and the compile results into the report model.</summary>
internal static class ReportBuilder
{
    public const string StatusCompiled = "compiled";
    public const string StatusFailed = "failed";
    public const string StatusNotBuilt = "not built";
    public const string StatusSkipped = "skipped";
    public const string StatusBlocked = "blocked";

    public static string UtcNow()
    {
        return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    }

    public static ReportPackage Package(ResolvedPackage package)
    {
        return new ReportPackage(
            package.Name,
            package.Version,
            package.Source.Label(),
            package.IsDirect,
            package.HashKind,
            package.Hash,
            package.Origin,
            package.Requests.Select(r => new ReportRequest(r.Requester, r.RequestedVersion, r.EffectiveVersion)).ToList(),
            package.Git is { } git ? new ReportGitSource(git.Repository, git.Path, git.Revision, git.Commit) : null);
    }

    public static IReadOnlyList<ReportDefineGroup> DefineGroups(IReadOnlyList<DefineGroup> groups)
    {
        var result = groups.Select(g => new ReportDefineGroup(g.Id, g.Source)).ToList();
        result.Add(new ReportDefineGroup(AssemblyPlanner.VersionDefinesGroup, AssemblyPlanner.VersionDefinesSource));
        return result;
    }

    public static IReadOnlyList<ReportAnalyzerFile> Analyzers(IReadOnlyList<AnalyzerFile> files)
    {
        return files.Select(f => new ReportAnalyzerFile(f.Kind == AnalyzerFileKind.Analyzer ? "analyzer" : "analyzer configuration", f.Path, f.Sha256)).ToList();
    }

    public static ReportProfile Profile(ProfilePlan plan, IReadOnlyList<CompileResult> results, IReadOnlyList<string> catalogProblems, WarningPolicy warnings)
    {
        KitAssemblies kit = warnings.Kit;
        var assemblies = new List<ReportAssembly>();
        assemblies.AddRange(results.Select(r => Built(r, kit)));
        assemblies.AddRange(plan.Skipped.Select(s => NotPlanned(s.Definition, StatusSkipped, s.Reason, kit)));
        assemblies.AddRange(plan.Blocked.Select(b => NotPlanned(b.Definition, StatusBlocked, string.Join(" ", b.Problems), kit)));
        assemblies.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        var counts = new ReportCounts(
            assemblies.Count(a => a.Status == StatusCompiled),
            assemblies.Count(a => a.Status == StatusSkipped),
            assemblies.Count(a => a.Status == StatusFailed),
            assemblies.Count(a => a.Status == StatusNotBuilt),
            assemblies.Count(a => a.Status == StatusBlocked));
        IReadOnlyList<string> failureReasons = BuildVerdict.FailureReasons(plan, results, catalogProblems, warnings);
        BuildProfile profile = plan.Profile;
        return new ReportProfile(
            profile.Name,
            profile.Description,
            profile.IsEditor ? "editor" : "player",
            profile.Platform,
            profile.Optimize,
            failureReasons.Count == 0,
            failureReasons,
            plan.DefineSets.Select(set => new ReportDefineSet(set.ApiLevel, set.Defines.Select(d => new ReportDefine(d.Name, d.Group)).ToList())).ToList(),
            counts,
            assemblies,
            BuildVerdict.PlayFabAdapterWarnings(results, warnings),
            BuildVerdict.WarningRuleWarnings(results, warnings),
            BuildVerdict.ThirdPartyWarnings(results, warnings),
            plan.Problems);
    }

    private static string PackageLabel(AssetOrigin origin)
    {
        return origin.Version.Length == 0 ? origin.Name : $"{origin.Name} {origin.Version}";
    }

    private static ReportAssembly Built(CompileResult result, KitAssemblies kit)
    {
        PlannedAssembly assembly = result.Assembly;
        string status = result.Outcome switch
        {
            AssemblyOutcome.Compiled => StatusCompiled,
            AssemblyOutcome.Failed => StatusFailed,
            _ => StatusNotBuilt,
        };
        return new ReportAssembly(
            assembly.Name,
            PackageLabel(assembly.Definition.Origin),
            status,
            result.Reason,
            kit.Contains(assembly.Name),
            assembly.ApiLevel,
            assembly.VersionDefines,
            result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToList(),
            result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning).Select(d => d.ToString()).ToList(),
            assembly.SetupWarnings,
            assembly.IgnoredReferences.Select(i => $"{i.Reference}: {i.Reason}").ToList(),
            new ReportReferences(
                assembly.AssemblyReferences.Select(r => r.Name).ToList(),
                assembly.PrecompiledReferences,
                assembly.EngineReferences.Count,
                assembly.SystemReferences.Count),
            assembly.Analyzers.Select(a => a.CompilerOption).ToList(),
            assembly.SuppressWarnings,
            result.ResponseFile.Length == 0 ? null : result.ResponseFile,
            result.LogFile.Length == 0 ? null : result.LogFile,
            result.Output?.DllSha256,
            result.Output?.PdbSha256);
    }

    private static ReportAssembly NotPlanned(AssemblyDefinition definition, string status, string reason, KitAssemblies kit)
    {
        return new ReportAssembly(
            definition.Name,
            PackageLabel(definition.Origin),
            status,
            reason,
            kit.Contains(definition.Name),
            null,
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            null,
            Array.Empty<string>(),
            AssemblyPlanner.SuppressesWarnings(definition, kit.Contains(definition.Name)),
            null,
            null,
            null,
            null);
    }
}
