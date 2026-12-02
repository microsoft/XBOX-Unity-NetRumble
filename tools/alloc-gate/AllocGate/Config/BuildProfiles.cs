using System;
using System.Collections.Generic;
using System.Linq;
using IlScan;
using IlScan.Config;

namespace AllocGate.Config;

/// <summary>The parts of tools/unity-build/profiles.json that the gate reads.</summary>
internal sealed record ProfilesFile(KitAssembliesSection? PlayFabAdapterAssemblies, IReadOnlyList<ProfileEntry>? Profiles);

internal sealed record KitAssembliesSection(string? NamePrefix);

internal sealed record ProfileEntry(string? Name);

/// <summary>
/// The PlayFab adapter prefix and the profile names of the Editorless build, from profiles.json, the one source of both.
/// The gate reads them itself, so it never trusts the prefix or the profile that a build result names.
/// </summary>
internal sealed class BuildProfiles
{
    private readonly IReadOnlySet<string> _names;

    private BuildProfiles(string path, string kitPrefix, IReadOnlySet<string> names)
    {
        Path = path;
        KitPrefix = kitPrefix;
        _names = names;
    }

    public string Path { get; }

    public string KitPrefix { get; }

    public static BuildProfiles Load(string path)
    {
        ProfilesFile file = JsonFiles.Load<ProfilesFile>(path);
        string? prefix = file.PlayFabAdapterAssemblies?.NamePrefix;
        if (string.IsNullOrWhiteSpace(prefix))
        {
            throw new ScanException($"{path} has no playFabAdapterAssemblies.namePrefix.");
        }

        HashSet<string> names = (file.Profiles ?? []).Select(profile => profile.Name ?? string.Empty).Where(name => name.Length > 0).ToHashSet(StringComparer.Ordinal);
        return new BuildProfiles(path, prefix, names);
    }

    public bool HasProfile(string name) => _names.Contains(name);

    /// <summary>The build's own rule (KitAssemblies in tools/unity-build): the name starts with the prefix, compared ordinally.</summary>
    public bool IsKit(string assemblyName) => assemblyName.StartsWith(KitPrefix, StringComparison.Ordinal);
}
