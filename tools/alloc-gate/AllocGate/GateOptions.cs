using System;
using System.Collections.Generic;
using System.Linq;
using IlScan;

namespace AllocGate;

/// <summary>
/// The build result that names every assembly and PDB the gate reads, with the profile that the gate checks and the
/// profiles.json that holds the PlayFab adapter prefix. The three always go together.
/// </summary>
internal sealed record BuildResultOptions(string ResultPath, string Profile, string ProfilesFile);

/// <summary>The files that the command line names when the gate has no build result. The reference options can repeat.</summary>
internal sealed record CommandLineInputs(
    string? AssemblyDir,
    string? AssemblyList,
    IReadOnlyList<string> ReferenceLists,
    IReadOnlyList<string> ReferenceResponseFiles,
    IReadOnlyList<string> ReferenceDirs,
    string ClassLibraryDir);

/// <summary>Validated command-line options. Exactly one of <see cref="BuildResult"/> and <see cref="Inputs"/> is set.</summary>
internal sealed record GateOptions(
    string ConfigPath,
    BuildResultOptions? BuildResult,
    CommandLineInputs? Inputs,
    string SourceRoot,
    string OutputDirectory)
{
    private const string ConfigOption = "--config";
    private const string AssemblyDirOption = "--assembly-dir";
    private const string AssemblyListOption = "--assembly-list";
    private const string BuildResultOption = "--build-result";
    private const string BuildProfileOption = "--build-profile";
    private const string ProfilesFileOption = "--profiles-file";
    private const string ReferenceListOption = "--reference-list";
    private const string ReferenceRspOption = "--reference-rsp";
    private const string ReferenceDirOption = "--reference-dir";
    private const string ClassLibraryOption = "--class-library";
    private const string SourceRootOption = "--source-root";
    private const string OutOption = "--out";

    private const string Usage =
        "Usage: AllocGate --config <gate.json> "
        + "(--build-result <assemblies.json> --build-profile <name> --profiles-file <profiles.json> "
        + "| (--assembly-dir <folder> | --assembly-list <file>) [--reference-list <file>]... [--reference-rsp <compiler response file>]... "
        + "[--reference-dir <folder>]... --class-library <folder>) --source-root <folder> --out <folder>";

    private static readonly HashSet<string> Repeatable = new(StringComparer.Ordinal) { ReferenceListOption, ReferenceRspOption, ReferenceDirOption };

    // The options that name the files to read. A build result names them all instead.
    private static readonly string[] InputOptions = [AssemblyDirOption, AssemblyListOption, ReferenceListOption, ReferenceRspOption, ReferenceDirOption, ClassLibraryOption];

    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        ConfigOption, AssemblyDirOption, AssemblyListOption, BuildResultOption, BuildProfileOption, ProfilesFileOption, ReferenceListOption, ReferenceRspOption,
        ReferenceDirOption, ClassLibraryOption, SourceRootOption, OutOption,
    };

    public static GateOptions Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        for (int i = 0; i < args.Count; i += 2)
        {
            string name = args[i];
            if (i + 1 >= args.Count || !Known.Contains(name) || args[i + 1].Length == 0)
            {
                throw new ScanException(Usage);
            }

            if (!values.TryGetValue(name, out List<string>? list))
            {
                list = new List<string>();
                values[name] = list;
            }
            else if (!Repeatable.Contains(name))
            {
                throw new ScanException($"{name} can appear only once. {Usage}");
            }

            list.Add(args[i + 1]);
        }

        BuildResultOptions? buildResult = ParseBuildResult(values);
        return new GateOptions(
            Required(values, ConfigOption),
            buildResult,
            buildResult is null ? ParseInputs(values) : null,
            Required(values, SourceRootOption),
            Required(values, OutOption));
    }

    /// <summary>With a build result, the result names every file that the gate reads, so no option may name one.</summary>
    private static BuildResultOptions? ParseBuildResult(Dictionary<string, List<string>> values)
    {
        string? result = Optional(values, BuildResultOption);
        string? profile = Optional(values, BuildProfileOption);
        string? profilesFile = Optional(values, ProfilesFileOption);
        if (result is null)
        {
            return profile is null && profilesFile is null
                ? null
                : throw new ScanException($"{BuildProfileOption} and {ProfilesFileOption} go with {BuildResultOption}. {Usage}");
        }

        string? input = InputOptions.FirstOrDefault(values.ContainsKey);
        if (input is not null)
        {
            throw new ScanException($"{input} does not go with {BuildResultOption}. The build result names every assembly and PDB that the gate reads, "
                + $"and the gate checks the SHA-256 of each one. {Usage}");
        }

        return profile is not null && profilesFile is not null
            ? new BuildResultOptions(result, profile, profilesFile)
            : throw new ScanException($"{BuildResultOption} needs {BuildProfileOption} and {ProfilesFileOption}. {Usage}");
    }

    private static CommandLineInputs ParseInputs(Dictionary<string, List<string>> values)
    {
        string? assemblyDir = Optional(values, AssemblyDirOption);
        string? assemblyList = Optional(values, AssemblyListOption);
        if ((assemblyDir is null) == (assemblyList is null))
        {
            throw new ScanException($"Give exactly one of {AssemblyDirOption} and {AssemblyListOption}, or give {BuildResultOption}. {Usage}");
        }

        return new CommandLineInputs(
            assemblyDir,
            assemblyList,
            values.GetValueOrDefault(ReferenceListOption) ?? [],
            values.GetValueOrDefault(ReferenceRspOption) ?? [],
            values.GetValueOrDefault(ReferenceDirOption) ?? [],
            Required(values, ClassLibraryOption));
    }

    private static string? Optional(Dictionary<string, List<string>> values, string name) =>
        values.TryGetValue(name, out List<string>? list) ? list[0] : null;

    private static string Required(Dictionary<string, List<string>> values, string name) =>
        Optional(values, name) ?? throw new ScanException($"Missing {name}. {Usage}");
}