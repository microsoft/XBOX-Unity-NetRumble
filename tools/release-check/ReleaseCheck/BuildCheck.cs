// The release check of a build: the build manifest names no development option, and the player's IL2CPP metadata holds no development name.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ReleaseCheck;

/// <summary>
/// The release check of a release build, checks (d) and (e) of NetRumble's release record. It reads the output folder of
/// a release build method: the build manifest and the player.
/// </summary>
/// <remarks>
/// <para>
/// (d) Options: the build manifest, release-build.json, is the manifest of a release build, and it names no development
/// build, no script debugging, no profiler connection and no deep profiling, in its flags or in its build options. The
/// field names are the contract with the release build methods, NetRumble.Editor.Build.ReleaseBuildManifest and
/// NetRumble.Editor.Build.ConsoleReleaseBuildManifest. The kind of release player (<see cref="IPlayerProfile"/>) adds its
/// own rules, and it gives the place of the player's IL2CPP metadata.
/// </para>
/// <para>
/// (e) Player: the IL2CPP metadata of the player, global-metadata.dat, holds none of the development names: the names of
/// the development assemblies, which are also the namespaces of their types, and the types of the marked files and of
/// the PlayFab adapter's development files. IL2CPP keeps each name of the types, the namespaces and the assemblies that a player
/// holds in that file, each one between two zero bytes. A name that a release assembly or the class library also uses is
/// not a sign of development code, so the check does not look for it, and a note names it.
/// </para>
/// </remarks>
internal sealed class BuildCheck : ICheck
{
    private const string RepoOption = "--repo";
    private const string BuildOption = "--build";
    private const string EditorlessOption = "--editorless";

    // The first four bytes of an IL2CPP metadata file.
    private const uint MetadataMagic = 0xFAB11BAF;

    public string Command => "build";

    public string Usage => $"{RepoOption} <repository> {BuildOption} <release build folder> {EditorlessOption} <NetRumble's Editorless build folder> {PlayerProfiles.Usage}: checks (d) and (e).";

    public CheckReport Run(CommandLine commandLine, ReleaseRules rules)
    {
        IPlayerProfile profile = PlayerProfiles.FromCommandLine(commandLine, rules);
        string repository = Inputs.Repository(commandLine.Required(RepoOption));
        string build = Path.GetFullPath(commandLine.Required(BuildOption));
        EditorlessProfile release = EditorlessProfile.Read(Path.GetFullPath(commandLine.Required(EditorlessOption)), rules.DevelopmentCode.ReleaseProfile);

        var problems = new List<string>();
        var notes = new List<string>();
        string metadataPath = profile.CheckBuild(build, problems);

        int searched = 0;
        if (metadataPath.Length > 0)
        {
            var tree = new WorkingTree(repository);
            IReadOnlyList<AssemblyDefinition> definitions = AssemblyDefinition.ReadAll(tree, rules.DevelopmentCode.AssetsFolder);
            DevelopmentCode code = DevelopmentCode.Find(tree, rules, definitions);
            searched = CheckPlayer(metadataPath, DevelopmentNames(rules, code), ReleaseIdentifiers(release), problems, notes);
        }

        string scope = $"The build manifest, and {searched} development names in the player's IL2CPP metadata.";
        return new CheckReport(profile.BuildCheckName, scope, problems, notes);
    }

    // The names that only development code has: the development assemblies and the types of the marked files.
    private static Dictionary<string, string> DevelopmentNames(ReleaseRules rules, DevelopmentCode code)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DevelopmentAssembly assembly in rules.DevelopmentAssemblies)
        {
            names.TryAdd(assembly.Name, $"the development assembly {assembly.Name}");
        }
        foreach (DevelopmentType type in code.MarkedTypes)
        {
            names.TryAdd(type.Name, $"a type {type.Reason} ({type.File})");
        }
        return names;
    }

    // Every identifier of the assemblies that a release player may hold: the release profile's DLLs and its class library.
    private static HashSet<string> ReleaseIdentifiers(EditorlessProfile release)
    {
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (EditorlessAssembly assembly in release.Assemblies)
        {
            if (assembly.Status == "compiled")
            {
                AssemblyMetadata.AddIdentifiers(release.CompiledDll(assembly), identifiers);
            }
        }
        foreach (string file in release.ClassLibrary)
        {
            AssemblyMetadata.AddIdentifiers(file, identifiers);
        }
        return identifiers;
    }

    // Returns the number of names that the check looked for.
    private static int CheckPlayer(string metadataPath, Dictionary<string, string> names, HashSet<string> releaseIdentifiers, List<string> problems, List<string> notes)
    {
        byte[] metadata = File.ReadAllBytes(metadataPath);
        if (metadata.Length < sizeof(uint) || BitConverter.ToUInt32(metadata, 0) != MetadataMagic)
        {
            problems.Add("(e) The player's global-metadata.dat is not an IL2CPP metadata file.");
            return 0;
        }

        int searched = 0;
        foreach (KeyValuePair<string, string> name in names)
        {
            if (releaseIdentifiers.Contains(name.Key))
            {
                notes.Add($"(e) A release assembly or the class library also uses the name {name.Key}, so the check does not look for it.");
                continue;
            }
            searched++;
            if (Holds(metadata, name.Key))
            {
                problems.Add($"(e) The player's IL2CPP metadata holds the name {name.Key}: {name.Value}.");
            }
        }
        return searched;
    }

    // True when the metadata holds the name as a whole string, between two zero bytes.
    private static bool Holds(byte[] metadata, string name)
    {
        byte[] text = Encoding.UTF8.GetBytes(name);
        var pattern = new byte[text.Length + 2];
        text.CopyTo(pattern, 1);
        return metadata.AsSpan().IndexOf(pattern) >= 0;
    }
}