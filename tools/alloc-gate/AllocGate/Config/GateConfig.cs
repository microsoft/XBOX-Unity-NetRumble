using System.Collections.Generic;
using IlScan.Config;

namespace AllocGate.Config;

/// <summary>
/// Contents of a gate configuration file. Assemblies names the scanned assemblies (file names without ".dll"); leave it
/// out when a build result (--build-result) names them. AllowList is the allow-list file, relative to this file.
/// SdkAssemblies names the assemblies of the official SDK, such as the PlayFab SDK. The gate does not scan them: it lists
/// each hot-path call into their C# code as an SDK call and does not judge it, because a separate measurement covers the
/// SDK's garbage. EntryPoints covers hot-path code that cannot carry [HotPath].
/// </summary>
internal sealed record GateConfig(
    string? Description,
    IReadOnlyList<string>? Assemblies,
    string AllowList,
    IReadOnlyList<string>? SdkAssemblies,
    IReadOnlyList<GateEntryPoint>? EntryPoints,
    IReadOnlyList<ReflectionEdgeRule>? ReflectionEdges);

/// <summary>A configured hot-path entry point: a named set of root methods.</summary>
internal sealed record GateEntryPoint(string Id, string Label, IReadOnlyList<MethodSelector> Methods);

/// <summary>Contents of an allow-list file: the rules that allow sites, in the order the gate tries them.</summary>
internal sealed record AllowListFile(string? Description, IReadOnlyList<AllowRule> Rules);

/// <summary>
/// One allow-list rule. It allows every finding that matches all the match fields that it has. Case names the allowed reason,
/// and Reason explains it in words.
/// </summary>
internal sealed record AllowRule(
    string Case,
    string Reason,
    string? Method,
    string? Category,
    string? Operand,
    string? File,
    int? Line,
    bool? Once,
    string? Via);
