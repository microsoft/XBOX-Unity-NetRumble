using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

/// <summary>The fields of a package manifest (package.json) that resolution needs.</summary>
internal sealed class PackageManifest
{
    private PackageManifest(string name, string version, string? type, IReadOnlyList<KeyValuePair<string, string>> dependencies)
    {
        Name = name;
        Version = version;
        Type = type;
        Dependencies = dependencies;
    }

    public string Name { get; }

    public string Version { get; }

    public string? Type { get; }

    public IReadOnlyList<KeyValuePair<string, string>> Dependencies { get; }

    /// <summary>Returns null when the folder has no package.json.</summary>
    public static PackageManifest? TryRead(string packageDir)
    {
        string path = Path.Combine(packageDir, "package.json");
        using JsonDocument? document = JsonFiles.TryRead(path);
        return document is null ? null : FromJson(document.RootElement, path);
    }

    public static PackageManifest Read(string packageDir)
    {
        return TryRead(packageDir) ?? throw new BuildConfigurationException($"{packageDir} has no package.json.");
    }

    public static PackageManifest FromJson(JsonElement root, string source)
    {
        JsonFiles.RequireObject(root, source);
        string name = JsonFiles.RequireString(root, "name", source);
        string version = JsonFiles.RequireString(root, "version", source);
        if (!PackageName.IsValid(name))
        {
            throw new BuildConfigurationException($"{source}: {FileNames.Display(name)} is not a valid package name.");
        }
        return new PackageManifest(name, version, JsonFiles.GetString(root, "type", source), JsonFiles.GetStringMap(root, "dependencies", source));
    }
}
