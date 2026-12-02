using System.Collections.Generic;
using UnityBuild.Assets;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

internal sealed record ResolvedPackage(
    string Name,
    string Version,
    PackageSourceKind Source,
    bool IsDirect,
    string Directory,
    string HashKind,
    string Hash,
    string Origin,
    IReadOnlyList<PackageRequest> Requests,
    GitSource? Git)
{
    public bool IsImmutable => Source.IsImmutable();

    public bool IsTestable => Source.IsTestable();
}

/// <summary>Puts every selected package in a folder that the build can read, and records where it came from and its hash.</summary>
internal sealed class PackageStore
{
    public const string TarballHashKind = "tarball SHA-1";
    public const string FingerprintHashKind = "Unity fingerprint SHA-1";
    public const string ContentHashKind = "content SHA-256 of imported files";
    public const string GitCommitHashKind = "Git commit";
    public const string NoHash = "none";

    private readonly BuiltInPackageIndex _builtIns;
    private readonly RegistryClient _registry;
    private readonly TarballCache _tarballs;

    public PackageStore(BuiltInPackageIndex builtIns, RegistryClient registry, TarballCache tarballs)
    {
        _builtIns = builtIns;
        _registry = registry;
        _tarballs = tarballs;
    }

    public ResolvedPackage Materialize(SelectedPackage selected)
    {
        PackageCandidate package = selected.Candidate;
        switch (package.Source)
        {
            case PackageSourceKind.Registry:
            {
                VerifiedTarball tarball = _registry.GetTarball(_registry.GetVersion(package.Name, package.Version));
                string directory = _tarballs.Extract(tarball.Path, tarball.Sha1);
                return Create(selected, directory, TarballHashKind, tarball.Sha1, tarball.Origin);
            }
            case PackageSourceKind.BuiltIn:
            {
                if (!_builtIns.TryGet(package.Name, out BuiltInPackage builtIn))
                {
                    throw new BuildConfigurationException($"The built-in package {package.Name} disappeared during the build.");
                }
                return builtIn.Fingerprint is null
                    ? Create(selected, builtIn.Directory, NoHash, NoHash, builtIn.Directory)
                    : Create(selected, builtIn.Directory, FingerprintHashKind, builtIn.Fingerprint, builtIn.Directory);
            }
            case PackageSourceKind.LocalTarball:
            {
                string path = package.LocalPath!;
                string sha1 = Hashing.Sha1OfFile(path);
                return Create(selected, _tarballs.Extract(path, sha1), TarballHashKind, sha1, path);
            }
            case PackageSourceKind.Git:
            {
                // The candidate's folder is already in the Git cache, which never changes a complete folder.
                GitSource git = package.Git!;
                return Create(selected, package.LocalPath!, GitCommitHashKind, git.Commit, git.Repository);
            }
            default:
            {
                string directory = package.LocalPath!;
                AssetFiles files = AssetFiles.Scan(directory);
                return Create(selected, directory, ContentHashKind, Hashing.Sha256OfFileSet(files.Root, files.RelativePaths), directory);
            }
        }
    }

    private static ResolvedPackage Create(SelectedPackage selected, string directory, string hashKind, string hash, string origin)
    {
        PackageCandidate package = selected.Candidate;
        return new ResolvedPackage(package.Name, package.Version, package.Source, selected.IsDirect, directory, hashKind, hash, origin, selected.Requests, package.Git);
    }
}
