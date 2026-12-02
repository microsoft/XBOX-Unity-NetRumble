using System;
using System.Collections.Generic;
using UnityBuild.Infrastructure;

namespace UnityBuild.Reports;

internal sealed record ReportDefine(string Name, string Group);

internal sealed record ReportDefineGroup(string Group, string Source);

internal sealed record ReportDefineSet(string ApiLevel, IReadOnlyList<ReportDefine> Defines);

internal sealed record ReportRequest(string Requester, string Requested, string Selected);

/// <summary>A Git package's repository URL without user information, its folder in the repository, the requested revision (null for the default branch) and the resolved commit.</summary>
internal sealed record ReportGitSource(string Url, string Path, string? Revision, string Commit);

internal sealed record ReportPackage(
    string Name,
    string Version,
    string Source,
    bool Direct,
    string HashKind,
    string Hash,
    string Origin,
    IReadOnlyList<ReportRequest> Requests,
    ReportGitSource? Git);

internal sealed record ReportReferences(IReadOnlyList<string> Assemblies, IReadOnlyList<string> Precompiled, int EngineCount, int SystemCount);

internal sealed record ReportAnalyzerFile(string Kind, string Path, string Sha256);

internal sealed record ReportAssembly(
    string Name,
    string Package,
    string Status,
    string? Reason,
    bool PlayFabAdapter,
    string? ApiLevel,
    IReadOnlyList<string> VersionDefines,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> SetupWarnings,
    IReadOnlyList<string> IgnoredReferences,
    ReportReferences? References,
    IReadOnlyList<string> AnalyzerOptions,
    bool WarningsSuppressed,
    string? ResponseFile,
    string? Log,
    string? DllSha256,
    string? PdbSha256);

internal sealed record ReportCounts(int Compiled, int Skipped, int Failed, int NotBuilt, int Blocked);

/// <summary>
/// The result of each assembly in one profile, for tools such as the allocation gate. The build writes it to
/// &lt;output&gt;/&lt;profile&gt;/assemblies.json. Status is one of the ReportBuilder status words. It also names, with its
/// SHA-256, every file that the allocation gate reads: the DLL and the portable PDB of each compiled assembly in
/// <see cref="BinFolder"/>, the references that the compile of each compiled PlayFab adapter assembly used, and the class
/// library of a player profile. So a reader can prove that it reads the files that this build wrote and used.
/// </summary>
internal sealed record ProfileAssemblyResults(
    int SchemaVersion,
    string Tool,
    string Profile,
    string PlayFabAdapterAssemblyPrefix,
    string BinFolder,
    RecordedClassLibrary? ClassLibrary,
    IReadOnlyList<AssemblyResult> Assemblies)
{
    /// <summary>The version of this file's format. A change that a reader must know about raises it.</summary>
    public const int CurrentSchemaVersion = 2;
}

/// <summary>The class library of a player profile: its folder and every DLL in the folder and its subfolders.</summary>
internal sealed record RecordedClassLibrary(string Folder, IReadOnlyList<HashedFile> Files);

/// <summary>References is the exact list of the compile's -r: files for a compiled PlayFab adapter assembly, and null for other assemblies.</summary>
internal sealed record AssemblyResult(string Name, bool PlayFabAdapter, string Status, string? Reason, string? DllSha256, string? PdbSha256, IReadOnlyList<HashedFile>? References);

internal sealed record ReportProfile(
    string Name,
    string Description,
    string Target,
    string Platform,
    bool Optimize,
    bool Passed,
    IReadOnlyList<string> FailureReasons,
    IReadOnlyList<ReportDefineSet> DefineSets,
    ReportCounts Counts,
    IReadOnlyList<ReportAssembly> Assemblies,
    IReadOnlyList<string> PlayFabAdapterWarnings,
    IReadOnlyList<string> WarningRuleWarnings,
    IReadOnlyList<string> ThirdPartyWarnings,
    IReadOnlyList<string> Problems);

internal sealed record BuildReport(
    string Tool,
    string GeneratedAtUtc,
    string Result,
    int ExitCode,
    string? Error,
    string ProjectRoot,
    string? UnityVersion,
    string? UnityEditorDataDir,
    string? Compiler,
    string DefineStatus,
    string? DefineNote,
    IReadOnlyList<ReportDefineGroup> DefineGroups,
    string? PlayFabAdapterAssemblyPrefix,
    IReadOnlyList<string> WarningRuleAssemblyPrefixes,
    IReadOnlyList<ReportAnalyzerFile> Analyzers,
    IReadOnlyList<ReportPackage> Packages,
    IReadOnlyList<string> ResolutionNotes,
    IReadOnlyList<string> CatalogProblems,
    IReadOnlyList<string> CatalogNotes,
    IReadOnlyList<ReportProfile> Profiles)
{
    public const string ResultPass = "pass";
    public const string ResultFail = "fail";
    public const string ResultConfigurationError = "configuration or environment error";

    public static BuildReport ConfigurationError(string tool, string projectRoot, int exitCode, string error)
    {
        return new BuildReport(
            tool,
            ReportBuilder.UtcNow(),
            ResultConfigurationError,
            exitCode,
            error,
            projectRoot,
            null,
            null,
            null,
            "not computed",
            null,
            Array.Empty<ReportDefineGroup>(),
            null,
            Array.Empty<string>(),
            Array.Empty<ReportAnalyzerFile>(),
            Array.Empty<ReportPackage>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<ReportProfile>());
    }
}
