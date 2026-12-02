using System;
using System.Collections.Generic;
using System.IO;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

internal sealed record BuiltInPackage(PackageManifest Manifest, string Directory, string? Fingerprint);

/// <summary>
/// The built-in packages in Editor\Data\Resources\PackageManager\BuiltInPackages. A built-in package always resolves
/// to the version that the Editor ships, whatever version a manifest asks for (UPM server, lib/private/packages/built-in.js).
/// </summary>
internal sealed class BuiltInPackageIndex
{
    private const string FingerprintExtension = ".sha1";
    private const string ModuleType = "module";
    private const string ModulePrefix = "com.unity.modules.";

    private readonly Dictionary<string, BuiltInPackage> _packages;

    private BuiltInPackageIndex(Dictionary<string, BuiltInPackage> packages)
    {
        _packages = packages;
    }

    public static BuiltInPackageIndex Scan(string builtInPackagesDir)
    {
        var packages = new Dictionary<string, BuiltInPackage>(StringComparer.Ordinal);
        string[] directories;
        try
        {
            directories = Directory.GetDirectories(builtInPackagesDir);
        }
        catch (DirectoryNotFoundException e)
        {
            throw new BuildConfigurationException($"The Unity install has no built-in packages folder: {builtInPackagesDir}.", e);
        }
        Array.Sort(directories, StringComparer.Ordinal);
        foreach (string directory in directories)
        {
            PackageManifest? manifest = PackageManifest.TryRead(directory);
            if (manifest is null || packages.ContainsKey(manifest.Name))
            {
                continue;
            }
            packages[manifest.Name] = new BuiltInPackage(manifest, directory, ReadFingerprint(directory));
        }
        return new BuiltInPackageIndex(packages);
    }

    public bool TryGet(string name, out BuiltInPackage package)
    {
        return _packages.TryGetValue(name, out package!);
    }

    /// <summary>
    /// The lowercase module names of the built-in module packages, such as "physics2d" for com.unity.modules.physics2d.
    /// UnityEngine.Physics2DModule.dll belongs to that module.
    /// </summary>
    public IReadOnlyCollection<string> ModuleKeys()
    {
        var keys = new List<string>();
        foreach (BuiltInPackage package in _packages.Values)
        {
            if (package.Manifest.Type == ModuleType && package.Manifest.Name.StartsWith(ModulePrefix, StringComparison.Ordinal))
            {
                keys.Add(package.Manifest.Name[ModulePrefix.Length..]);
            }
        }
        return keys;
    }

    public static string ModulePackageName(string moduleKey)
    {
        return ModulePrefix + moduleKey;
    }

    private static string? ReadFingerprint(string directory)
    {
        try
        {
            return File.ReadAllText(directory + FingerprintExtension).Trim();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
