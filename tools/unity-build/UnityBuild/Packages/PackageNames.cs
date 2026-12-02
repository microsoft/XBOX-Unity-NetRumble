using System;
using System.Text.RegularExpressions;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

internal enum PackageSourceKind
{
    Registry,
    BuiltIn,
    Embedded,
    LocalFolder,
    LocalTarball,
    Git,
}

internal static class PackageSourceKinds
{
    /// <summary>Unity Manual, "Package sources": registry, built-in, Git and tarball packages are immutable; embedded and local folder packages are mutable.</summary>
    public static bool IsImmutable(this PackageSourceKind kind)
    {
        return kind is PackageSourceKind.Registry or PackageSourceKind.BuiltIn or PackageSourceKind.LocalTarball or PackageSourceKind.Git;
    }

    /// <summary>Unity treats embedded and local folder packages as testable without a "testables" entry.</summary>
    public static bool IsTestable(this PackageSourceKind kind)
    {
        return kind is PackageSourceKind.Embedded or PackageSourceKind.LocalFolder;
    }

    public static string Label(this PackageSourceKind kind)
    {
        return kind switch
        {
            PackageSourceKind.Registry => "registry",
            PackageSourceKind.BuiltIn => "built-in",
            PackageSourceKind.Embedded => "embedded",
            PackageSourceKind.LocalFolder => "local folder",
            PackageSourceKind.Git => "git",
            _ => "local tarball",
        };
    }
}

internal static class PackageName
{
    // A package name has 1 to 214 characters: lowercase letters, digits, '-', '_' and '.'. The resolver checks no other
    // naming rule, because the names of third-party packages are not its concern.
    private static readonly Regex Valid = new(@"^[a-z0-9._-]{1,214}\z", RegexOptions.CultureInvariant);

    /// <summary>True for a name in that format that can also be a file name. The cache stores "&lt;name&gt;.json".</summary>
    public static bool IsValid(string name)
    {
        return Valid.IsMatch(name) && FileNames.Problem(name) is null;
    }
}

/// <summary>
/// The kind of a dependency value in a manifest: a version, a "file:" path, or a Git URL. Unity reads a "file:" value
/// without "//" as a local path before it looks for a Git URL (UPM server, lib/private/packages/index.js,
/// getPackageResolutionInfo, and lib/private/utilities/package-id.js). This build also reads every other "file:" value
/// that is not a Git URL as a local path.
/// </summary>
internal static class DependencySpec
{
    public const string LocalPathPrefix = "file:";

    private const string UrlLocalPathPrefix = LocalPathPrefix + "//";

    public static bool IsGit(string spec)
    {
        bool unityLocalPath = spec.StartsWith(LocalPathPrefix, StringComparison.Ordinal) && !spec.StartsWith(UrlLocalPathPrefix, StringComparison.Ordinal);
        return !unityLocalPath && GitPackageUrl.IsGitUrl(spec);
    }

    public static bool IsLocalPath(string spec)
    {
        return spec.StartsWith(LocalPathPrefix, StringComparison.Ordinal) && !IsGit(spec);
    }
}
