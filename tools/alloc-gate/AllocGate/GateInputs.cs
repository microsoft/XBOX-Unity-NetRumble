using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AllocGate.Config;
using AllocGate.Rules;
using IlScan;
using IlScan.Config;
using IlScan.Metadata;

namespace AllocGate;

/// <summary>
/// The validated inputs of one gate run: configuration, allow list, and the files that the analysis reads. Those files
/// come from one place: a build result, which names each one with its SHA-256, or the configuration's "assemblies" and
/// the command line.
/// </summary>
internal sealed record GateInputs(
    string ConfigPath,
    GateConfig Config,
    string AllowListPath,
    string? AllowListDescription,
    AllowList AllowList,
    AnalysisFiles Files)
{
    public const string AttributeEntryPointId = "HotPath";
    private const string DllExtension = ".dll";

    public static GateInputs Load(GateOptions options)
    {
        string configPath = Path.GetFullPath(options.ConfigPath);
        GateConfig config = JsonFiles.LoadStrict<GateConfig>(configPath);
        Validate(config, configPath, options);
        string allowListPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(configPath)!, config.AllowList));
        AllowListFile allowListFile = JsonFiles.LoadStrict<AllowListFile>(allowListPath);
        AnalysisFiles files = options.BuildResult is BuildResultOptions result
            ? BuildResult.Bind(Path.GetFullPath(result.ResultPath), result.Profile, BuildProfiles.Load(Path.GetFullPath(result.ProfilesFile)))
            : CommandLineFiles(config.Assemblies!, configPath, options.Inputs!);
        RequireNotSdk(config, files.Scanned.Select(dll => dll.Name).ToList(), configPath);
        return new GateInputs(configPath, config, allowListPath, allowListFile.Description, AllowList.Validate(allowListFile, allowListPath), files);
    }

    /// <summary>Without a build result, "assemblies" names the scanned DLLs, and the command line names the folders and files to read.</summary>
    private static AnalysisFiles CommandLineFiles(IReadOnlyList<string> assemblies, string configPath, CommandLineInputs inputs)
    {
        string source = inputs.AssemblyDir ?? inputs.AssemblyList!;
        IReadOnlyDictionary<string, string> dlls = DllFolder.ByAssemblyName(
            inputs.AssemblyDir is string folder ? DllFolder.List(Path.GetFullPath(folder)) : ListFiles.ReadLines(inputs.AssemblyList!));
        List<ScannedDll> scanned = assemblies
            .Select(name => dlls.TryGetValue(name, out string? dll)
                ? new ScannedDll(name, dll, FileHashes.Sha256(dll))
                : throw new ScanException($"{source} has no {name}{DllExtension}, which {configPath} names."))
            .ToList();
        List<string> references = inputs.ReferenceLists.SelectMany(ListFiles.ReadLines)
            .Concat(inputs.ReferenceResponseFiles.SelectMany(ListFiles.ReadResponseFileReferences))
            .Concat(inputs.ReferenceDirs.SelectMany(DllFolder.List))
            .ToList();
        return new AnalysisFiles(scanned, references, ClassLibraryFiles.InFolder(inputs.ClassLibraryDir), null, [], null);
    }

    private static void Validate(GateConfig config, string path, GateOptions options)
    {
        if (options.BuildResult is not null && config.Assemblies is not null)
        {
            throw new ScanException($"{path}: \"assemblies\" and {options.BuildResult.ResultPath} both name the scanned assemblies. Name them in one place: "
                + "a build result for the PlayFab adapter, or \"assemblies\" for other inputs.");
        }

        if (options.BuildResult is null && (config.Assemblies is null || config.Assemblies.Count == 0))
        {
            throw new ScanException($"{path}: \"assemblies\" must name at least one scanned assembly, or the gate needs a build result (--build-result).");
        }

        if (config.Assemblies is not null && config.Assemblies.Distinct(StringComparer.OrdinalIgnoreCase).Count() != config.Assemblies.Count)
        {
            throw new ScanException($"{path}: \"assemblies\" names an assembly twice.");
        }

        IReadOnlyList<string> sdk = config.SdkAssemblies ?? [];
        if (sdk.Any(string.IsNullOrWhiteSpace) || sdk.Distinct(StringComparer.OrdinalIgnoreCase).Count() != sdk.Count)
        {
            throw new ScanException($"{path}: \"sdkAssemblies\" has an empty name or names an assembly twice.");
        }

        if (string.IsNullOrWhiteSpace(config.AllowList))
        {
            throw new ScanException($"{path}: \"allowList\" must name the allow-list file.");
        }

        IReadOnlyList<GateEntryPoint> entryPoints = config.EntryPoints ?? [];
        foreach (GateEntryPoint entryPoint in entryPoints)
        {
            if (string.IsNullOrWhiteSpace(entryPoint.Id) || entryPoint.Id == AttributeEntryPointId || string.IsNullOrWhiteSpace(entryPoint.Label)
                || entryPoint.Methods is null || entryPoint.Methods.Count == 0)
            {
                throw new ScanException($"{path}: each entry point needs a label, an id other than \"{AttributeEntryPointId}\", and at least one method selector.");
            }

            if (entryPoint.Methods.Any(selector => string.IsNullOrWhiteSpace(selector.Type) || string.IsNullOrWhiteSpace(selector.Method)))
            {
                throw new ScanException($"{path}: entry point \"{entryPoint.Id}\" has a method selector without \"type\" or \"method\".");
            }
        }

        string? duplicate = entryPoints.GroupBy(entryPoint => entryPoint.Id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1)?.Key;
        if (duplicate is not null)
        {
            throw new ScanException($"{path}: entry point id \"{duplicate}\" is used more than once.");
        }
    }

    /// <summary>The gate follows the calls inside a scanned assembly, so a scanned assembly cannot be an SDK assembly too.</summary>
    private static void RequireNotSdk(GateConfig config, IReadOnlyList<string> scanned, string path)
    {
        string? both = (config.SdkAssemblies ?? []).Intersect(scanned, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        if (both is not null)
        {
            throw new ScanException($"{path}: \"{both}\" is scanned and in \"sdkAssemblies\". The gate follows the calls inside a scanned assembly, so it cannot be an SDK assembly too.");
        }
    }
}
