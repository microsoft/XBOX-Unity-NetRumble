using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

/// <summary>
/// The project manifest, Packages/manifest.json. The build reads the same file that Unity reads.
/// It supports "dependencies" and "pinnedPackages". It stops on settings that would change resolution in ways it does not model.
/// </summary>
internal sealed class ProjectManifest
{
    private const string LowestStrategy = "lowest";

    private ProjectManifest(string path, IReadOnlyList<KeyValuePair<string, string>> dependencies, IReadOnlySet<string> pinnedPackages)
    {
        Path = path;
        Dependencies = dependencies;
        PinnedPackages = pinnedPackages;
    }

    public string Path { get; }

    public IReadOnlyList<KeyValuePair<string, string>> Dependencies { get; }

    public IReadOnlySet<string> PinnedPackages { get; }

    public static ProjectManifest Read(string packagesDir)
    {
        string path = System.IO.Path.Combine(packagesDir, "manifest.json");
        using JsonDocument document = JsonFiles.Read(path);
        JsonElement root = JsonFiles.RequireObject(document.RootElement, path);

        string? strategy = JsonFiles.GetString(root, "resolutionStrategy", path);
        if (strategy is not null && strategy != LowestStrategy)
        {
            throw new BuildConfigurationException($"{path}: resolutionStrategy '{strategy}' is not supported. Only '{LowestStrategy}', Unity's default, gives the same result without the registry's latest versions.");
        }
        if (JsonFiles.GetString(root, "registry", path) is not null)
        {
            throw new BuildConfigurationException($"{path}: a custom 'registry' is not supported. The build uses the Unity registry.");
        }
        if (root.TryGetProperty("scopedRegistries", out JsonElement scoped) && scoped.ValueKind == JsonValueKind.Array && scoped.GetArrayLength() > 0)
        {
            throw new BuildConfigurationException($"{path}: 'scopedRegistries' are not supported.");
        }
        if (JsonFiles.GetStringArray(root, "testables", path).Count > 0)
        {
            throw new BuildConfigurationException($"{path}: 'testables' are not supported.");
        }

        IReadOnlyList<KeyValuePair<string, string>> dependencies = JsonFiles.GetStringMap(root, "dependencies", path);
        var pinned = new HashSet<string>(JsonFiles.GetStringArray(root, "pinnedPackages", path), StringComparer.Ordinal);
        var direct = new HashSet<string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in dependencies)
        {
            if (!PackageName.IsValid(pair.Key))
            {
                throw new BuildConfigurationException($"{path}: {FileNames.Display(pair.Key)} is not a valid package name.");
            }
            direct.Add(pair.Key);
        }
        foreach (string name in pinned)
        {
            if (!direct.Contains(name))
            {
                throw new BuildConfigurationException($"{path}: pinned package '{name}' is not a direct dependency of the project.");
            }
        }
        return new ProjectManifest(path, dependencies, pinned);
    }

    /// <summary>Unity resolves "file:" paths against the Packages folder.</summary>
    public static string ResolveLocalPath(string packagesDir, string spec)
    {
        string relative = spec[DependencySpec.LocalPathPrefix.Length..];
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(packagesDir, relative));
    }
}
