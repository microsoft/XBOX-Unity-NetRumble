using System;
using System.Collections.Generic;
using UnityBuild.Versioning;

namespace UnityBuild.Packages;

/// <summary>One possible version of one package during resolution.</summary>
internal sealed class PackageCandidate
{
    public PackageCandidate(string name, string version, PackageSourceKind source, string? localPath, IReadOnlyList<KeyValuePair<string, string>> dependencies, GitSource? git = null)
    {
        Name = name;
        Version = version;
        Source = source;
        LocalPath = localPath;
        Dependencies = dependencies;
        Git = git;
        SemVer = SemVersion.TryParse(version, allowPartial: false, out SemVersion parsed) ? parsed : null;
    }

    public string Name { get; }

    public string Version { get; }

    public SemVersion? SemVer { get; }

    public PackageSourceKind Source { get; }

    /// <summary>The folder of an embedded or local folder package, the file of a local tarball, or the cache folder of a Git package.</summary>
    public string? LocalPath { get; }

    public IReadOnlyList<KeyValuePair<string, string>> Dependencies { get; }

    /// <summary>Where a Git package comes from. Null for every other source.</summary>
    public GitSource? Git { get; }

    /// <summary>Unity's package ID: "name@version" for versions, "name@file:path" for local sources, and "name@URL" for Git (here without user information).</summary>
    public string Id => Git is not null
        ? $"{Name}@{Git.Spec}"
        : LocalPath is null ? $"{Name}@{Version}" : $"{Name}@{DependencySpec.LocalPathPrefix}{LocalPath}";
}

/// <summary>
/// Where a Git package comes from, without user information: the dependency value, the repository URL, the package
/// folder in the repository, the revision that the project asks for (null for the default branch), and the commit.
/// </summary>
internal sealed record GitSource(string Spec, string Repository, string Path, string? Revision, string Commit);

internal sealed record PackageRequest(string Requester, string RequestedVersion, string EffectiveVersion);

internal sealed record SelectedPackage(PackageCandidate Candidate, bool IsDirect, IReadOnlyList<PackageRequest> Requests);

internal sealed record PackageResolution(IReadOnlyList<SelectedPackage> Packages, IReadOnlyList<string> Notes);
