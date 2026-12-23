using System;
using System.Collections.Generic;
using UnityBuild.Infrastructure;
using UnityBuild.Profiles;

namespace UnityBuild;

/// <summary>The parsed command line. Invoke-UnityBuild.ps1 fills in the paths for normal use.</summary>
internal sealed record CommandLine(
    string ProjectRoot,
    string ProfilesPath,
    string OutDir,
    string CacheDir,
    string Profile,
    string? UnityDataDir,
    bool AllowOtherEditorVersion,
    IReadOnlyList<string> Analyzers,
    IReadOnlyList<string> AnalyzerConfigs,
    bool ShowHelp)
{
    public const string Usage =
        "Usage: UnityBuild --project <Unity project folder> --profiles <profiles.json> --out <output folder> --cache <cache folder>\n" +
        "                  [--profile <name>|all] [--unity-data <Unity Editor\\Data folder>] [--allow-other-editor-version]\n" +
        "                  [--analyzer <analyzer DLL>]... [--analyzer-config <global analyzer configuration>]...\n" +
        "Only the PlayFab adapter assemblies get the analyzers and their configurations.\n" +
        "--allow-other-editor-version builds with an Editor whose version is not the one in ProjectVersion.txt.\n" +
        "Exit codes: 0 = every profile passed, 1 = a profile failed, 2 = configuration or environment error.";

    private const string AllowOtherEditorVersionOption = "--allow-other-editor-version";
    private static readonly string[] SingleOptions = { "--project", "--profiles", "--out", "--cache", "--profile", "--unity-data" };
    private static readonly string[] RepeatableOptions = { "--analyzer", "--analyzer-config" };

    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var lists = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        bool allowOtherEditorVersion = false;
        foreach (string option in RepeatableOptions)
        {
            lists[option] = new List<string>();
        }
        for (int i = 0; i < args.Count; i++)
        {
            string name = args[i];
            if (name is "--help" or "-h" or "-?")
            {
                return new CommandLine(string.Empty, string.Empty, string.Empty, string.Empty, ProfileSet.AllProfiles, null, false, Array.Empty<string>(), Array.Empty<string>(), ShowHelp: true);
            }
            if (name == AllowOtherEditorVersionOption)
            {
                allowOtherEditorVersion = true;
                continue;
            }
            bool single = Array.IndexOf(SingleOptions, name) >= 0;
            if (!single && !lists.ContainsKey(name))
            {
                throw new BuildConfigurationException($"Unknown argument '{name}'.");
            }
            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal) || args[i + 1].Trim().Length == 0)
            {
                throw new BuildConfigurationException($"{name} needs a value.");
            }
            string value = args[++i];
            if (!single)
            {
                lists[name].Add(value);
            }
            else if (!values.TryAdd(name, value))
            {
                throw new BuildConfigurationException($"{name} appears twice.");
            }
        }
        return new CommandLine(
            Required(values, "--project"),
            Required(values, "--profiles"),
            Required(values, "--out"),
            Required(values, "--cache"),
            values.TryGetValue("--profile", out string? profile) ? profile : ProfileSet.AllProfiles,
            values.TryGetValue("--unity-data", out string? unityData) ? unityData : null,
            allowOtherEditorVersion,
            lists["--analyzer"],
            lists["--analyzer-config"],
            ShowHelp: false);
    }

    private static string Required(Dictionary<string, string> values, string name)
    {
        return values.TryGetValue(name, out string? value)
            ? value
            : throw new BuildConfigurationException($"{name} is required.");
    }
}
