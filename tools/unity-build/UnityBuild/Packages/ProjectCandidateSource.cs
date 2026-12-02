using System;
using System.Collections.Generic;
using System.IO;
using UnityBuild.Infrastructure;
using UnityBuild.Versioning;

namespace UnityBuild.Packages;

/// <summary>Creates resolution candidates from the project folder, the Editor's built-in packages, the Unity registry and Git repositories.</summary>
internal sealed class ProjectCandidateSource : ICandidateSource
{
    private readonly string _packagesDir;
    private readonly BuiltInPackageIndex _builtIns;
    private readonly EditorPackageMetadata _editorMetadata;
    private readonly RegistryClient _registry;
    private readonly TarballCache _tarballs;
    private readonly GitPackageCache _gitPackages;

    public ProjectCandidateSource(string packagesDir, BuiltInPackageIndex builtIns, EditorPackageMetadata editorMetadata, RegistryClient registry, TarballCache tarballs, GitPackageCache gitPackages)
    {
        _packagesDir = packagesDir;
        _builtIns = builtIns;
        _editorMetadata = editorMetadata;
        _registry = registry;
        _tarballs = tarballs;
        _gitPackages = gitPackages;
    }

    /// <summary>
    /// Every folder directly under Packages with a package.json is an embedded package. Its "file:" entry replaces any
    /// manifest entry with the same name (UPM server, lib/private/resolve.js, makeEmbeddedManifest).
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> MergeEmbedded(string packagesDir, IReadOnlyList<KeyValuePair<string, string>> manifestDependencies)
    {
        var embedded = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] directories = Directory.GetDirectories(packagesDir);
        Array.Sort(directories, StringComparer.Ordinal);
        foreach (string directory in directories)
        {
            PackageManifest? manifest = PackageManifest.TryRead(directory);
            if (manifest is null)
            {
                continue;
            }
            if (!embedded.TryAdd(manifest.Name, DependencySpec.LocalPathPrefix + Path.GetFileName(directory)))
            {
                throw new BuildConfigurationException($"Two embedded packages in {packagesDir} have the name {manifest.Name}.");
            }
        }
        var merged = new List<KeyValuePair<string, string>>();
        foreach (KeyValuePair<string, string> dependency in manifestDependencies)
        {
            merged.Add(embedded.Remove(dependency.Key, out string? local) ? new KeyValuePair<string, string>(dependency.Key, local) : dependency);
        }
        var remaining = new List<string>(embedded.Keys);
        remaining.Sort(StringComparer.Ordinal);
        foreach (string name in remaining)
        {
            merged.Add(new KeyValuePair<string, string>(name, embedded[name]));
        }
        return merged;
    }

    public PackageCandidate Direct(string name, string spec)
    {
        if (DependencySpec.IsGit(spec))
        {
            return Git(name, GitPackageUrl.Parse(name, spec));
        }
        if (DependencySpec.IsLocalPath(spec))
        {
            RequireNoUserInfo(name, spec);
            return Local(name, ProjectManifest.ResolveLocalPath(_packagesDir, spec));
        }
        if (!SemVersion.TryParse(spec, allowPartial: false, out _))
        {
            throw new BuildConfigurationException($"{name}: {UrlRedaction.ForMessage(spec)} is not a version, a 'file:' path or a Git URL.");
        }
        return Transitive(name, spec);
    }

    public PackageCandidate Transitive(string name, string effectiveVersion)
    {
        if (_builtIns.TryGet(name, out BuiltInPackage builtIn))
        {
            return new PackageCandidate(name, builtIn.Manifest.Version, PackageSourceKind.BuiltIn, null, builtIn.Manifest.Dependencies);
        }
        RegistryVersion version = _registry.GetVersion(name, effectiveVersion);
        return new PackageCandidate(name, effectiveVersion, PackageSourceKind.Registry, null, version.Dependencies);
    }

    public bool IsBuiltIn(string name)
    {
        return _builtIns.TryGet(name, out _);
    }

    public bool TryGetMinimumVersion(string name, out SemVersion minimum)
    {
        return _editorMetadata.TryGetMinimumVersion(name, out minimum);
    }

    // A "file://" value is a URL, and a local path cannot hold its user information. The build neither uses nor shows
    // such a value: a network path made from it would send the user information to the network.
    private static void RequireNoUserInfo(string name, string spec)
    {
        if (!UrlRedaction.TrySplit(spec, out UserInfoSplit split) || split.UserInfo is not null)
        {
            throw new BuildConfigurationException($"{name}: the 'file:' value has user information, or an '@' that the build cannot place. A local path cannot hold user information, so the build neither uses nor shows the value.");
        }
    }

    // The path comes from a manifest value, so its messages show it without user information (UrlRedaction).
    private PackageCandidate Local(string name, string path)
    {
        PackageManifest manifest;
        PackageSourceKind kind;
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new BuildConfigurationException($"{name}: the local package {UrlRedaction.Redact(path)} does not exist.", e);
        }
        if ((attributes & FileAttributes.Directory) == 0)
        {
            manifest = PackageManifest.Read(_tarballs.Extract(path, Hashing.Sha1OfFile(path)));
            kind = PackageSourceKind.LocalTarball;
        }
        else
        {
            manifest = PackageManifest.TryRead(path) ?? throw new BuildConfigurationException($"{name}: the local package folder {UrlRedaction.Redact(path)} has no package.json.");
            bool embedded = string.Equals(Path.GetDirectoryName(path), _packagesDir.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
            kind = embedded ? PackageSourceKind.Embedded : PackageSourceKind.LocalFolder;
        }
        if (manifest.Name != name)
        {
            throw new BuildConfigurationException($"The dependency '{name}' points to {UrlRedaction.Redact(path)}, but that package is named '{manifest.Name}'.");
        }
        return new PackageCandidate(name, manifest.Version, kind, path, manifest.Dependencies);
    }

    // A Git package satisfies every request for its name, as embedded and local packages do (PackageResolver).
    private PackageCandidate Git(string name, GitPackageUrl url)
    {
        GitCheckout checkout = _gitPackages.Get(url);
        PackageManifest manifest = PackageManifest.Read(checkout.Directory);
        if (manifest.Name != name)
        {
            throw new BuildConfigurationException($"The dependency '{name}' points to {url.Display}, but that package is named '{manifest.Name}'.");
        }
        var git = new GitSource(url.Display, url.RepositoryDisplay, url.PathDisplay, url.Revision, checkout.Commit);
        return new PackageCandidate(name, manifest.Version, PackageSourceKind.Git, checkout.Directory, manifest.Dependencies, git);
    }
}
