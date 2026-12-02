using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

/// <summary>
/// A Git dependency of the project manifest, read the way the Package Manager of Unity 6000.3 reads it: the Unity
/// Manual, "Git dependencies", and where the manual is silent, the UPM server (lib/private/utilities/git.js, isGitUrl
/// and splitGitPackageUrl). Only the Git client gets <see cref="RepositoryUrl"/>. Messages, logs and reports use
/// <see cref="Display"/> and the other display values, which hold no user information.
/// </summary>
internal sealed class GitPackageUrl
{
    private const string PathParameter = "path";

    // isGitUrl: these schemes always name Git. http, https, ssh and file name Git only when the URL path ends with ".git".
    private static readonly string[] GitSchemes = { "git", "git+http", "git+https", "git+ssh", "git+file" };
    private static readonly string[] DotGitSchemes = { "http", "https", "ssh", "file" };

    private static readonly Regex SchemePrefix = new(@"^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.CultureInvariant);

    // isGitUrl, scpRegex /^git@(?<hostname>[-\w.]+):[-\w.]+.*$/. JavaScript's \w is [A-Za-z0-9_].
    private static readonly Regex ScpLike = new(@"^git@[-A-Za-z0-9_.]+:[-A-Za-z0-9_.]", RegexOptions.CultureInvariant);

    private static readonly Regex DotGitPath = new(@"\.git/?\z", RegexOptions.CultureInvariant);

    // splitGitPackageUrl, the same expression: an optional "git+", the repository URL, "?" and the query, "#" and the revision.
    private static readonly Regex Parts = new(@"^(?:git\+|file:(?!//))?(?<repository>[^#?]*)\??(?<query>[^#]+)?#?(?<revision>.+)?\z", RegexOptions.CultureInvariant);

    // splitGitPackageUrl: the path parameter must come before the revision marker "#".
    private static readonly Regex PathInRevision = new(@"[?&]path=", RegexOptions.CultureInvariant);

    // Unity Manual: "You must provide a full commit hash. Unity doesn't support shortened SHA-1 hashes."
    private static readonly Regex FullCommitHashText = new(@"^[0-9A-Fa-f]{40}\z", RegexOptions.CultureInvariant);

    private static readonly char[] QueryOrFragment = { '?', '#' };
    private static readonly char[] HostEndAfterAuthority = { '/', '\\' };

    private readonly string _prefix;
    private readonly UserInfoSplit _repository;
    private readonly Regex? _userInfoParts;

    private GitPackageUrl(string prefix, string repositoryUrl, UserInfoSplit repository, string packagePath, string? revision)
    {
        _prefix = prefix;
        _repository = repository;
        _userInfoParts = UserInfoParts(repository.UserInfo);
        RepositoryUrl = repositoryUrl;
        PackagePath = packagePath;
        Revision = revision;
    }

    /// <summary>The URL that the Git client gets, without the "git+" marker. It can hold user information, so nothing shows it.</summary>
    public string RepositoryUrl { get; }

    /// <summary>The repository URL with "***" in place of its user information (<see cref="UrlRedaction"/>).</summary>
    public string RepositoryDisplay => _repository.Redacted;

    /// <summary>The repository URL without user information, with the scheme and the host in lowercase and without a trailing "/". It names the repository in the cache.</summary>
    public string NormalizedRepository => Normalize(_repository);

    /// <summary>The package folder relative to the repository root, with "/" between folder names. Empty for the root.</summary>
    public string PackagePath { get; }

    public string PathDisplay => "/" + PackagePath;

    /// <summary>The revision that the project asks for, as written. Null asks for the default branch of the remote.</summary>
    public string? Revision { get; }

    /// <summary>The revision in lowercase when it is a full commit hash, otherwise null.</summary>
    public string? FullCommitHash => Revision is not null && FullCommitHashText.IsMatch(Revision) ? Revision.ToLowerInvariant() : null;

    /// <summary>The dependency value without user information and without query parameters other than "path".</summary>
    public string Display => _prefix + RepositoryDisplay + (PackagePath.Length == 0 ? string.Empty : "?path=" + PathDisplay) + (Revision is null ? string.Empty : "#" + Revision);

    /// <summary>
    /// Unity's isGitUrl. A value with a scheme is Git when the scheme always names Git, or when the URL path ends with
    /// ".git". A value without a scheme is Git only in the SCP-like form "git@host:path".
    /// </summary>
    public static bool IsGitUrl(string spec)
    {
        Match scheme = SchemePrefix.Match(spec);
        if (!scheme.Success)
        {
            return ScpLike.IsMatch(spec);
        }
        string name = scheme.Value[..^1].ToLowerInvariant();
        return GitSchemes.Contains(name) || (DotGitSchemes.Contains(name) && DotGitPath.IsMatch(UrlPath(spec[scheme.Length..])));
    }

    /// <summary>
    /// Reads a Git dependency of the project manifest, which <see cref="IsGitUrl"/> accepted. A value that Unity
    /// refuses, or that could name a folder outside the repository, stops the build (exit code 2). A URL that the build
    /// cannot split safely around its user information also stops it, and the message does not show that URL.
    /// </summary>
    public static GitPackageUrl Parse(string packageName, string spec)
    {
        if (spec.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
        {
            throw new BuildConfigurationException($"{packageName}: the Git URL contains a control character. The build does not show the URL.");
        }
        Match parts = Parts.Match(spec);
        Group repository = parts.Groups["repository"];
        if (!UrlRedaction.TrySplit(repository.Value, out UserInfoSplit split))
        {
            throw new BuildConfigurationException($"{packageName}: the Git URL has an '@' after its host, so the build cannot tell which part is the user information, and it does not show the URL. In a user name or a password, write '@', '/', '\\', '?' and '#' as %40, %2F, %5C, %3F and %23.");
        }
        string prefix = spec[..repository.Index];
        string where = $"{packageName}: the Git URL {FileNames.Display(prefix + split.Redacted)}";
        if (repository.Value.StartsWith('-'))
        {
            throw new BuildConfigurationException($"{where} starts with '-'.");
        }
        string? query = parts.Groups["query"].Success ? parts.Groups["query"].Value : null;
        string packagePath = NormalizePackagePath(PathValue(query, where), where);
        string? revision = parts.Groups["revision"].Success ? parts.Groups["revision"].Value : null;
        CheckRevision(revision, where);
        return new GitPackageUrl(prefix, repository.Value, split, packagePath, revision);
    }

    /// <summary>
    /// One line of Git output without user information. The parts of this URL's user information go first, wherever
    /// Git shows them. Then <see cref="UrlRedaction.RedactLine"/> removes the user information of every URL.
    /// </summary>
    public string Redact(string line)
    {
        return UrlRedaction.RedactLine(_userInfoParts is null ? line : _userInfoParts.Replace(line, UrlRedaction.Mask));
    }

    // The whole user information, the user name and the password, as written and percent-decoded. Each one counts only
    // as a whole word, so that a short user name such as "git" stays inside other words, such as "github".
    private static Regex? UserInfoParts(string? userInfo)
    {
        if (string.IsNullOrEmpty(userInfo))
        {
            return null;
        }
        string[] parts = new[] { userInfo }
            .Concat(userInfo.Split(':', 2))
            .SelectMany(part => new[] { part, Uri.UnescapeDataString(part) })
            .Where(part => part.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(part => part.Length)
            .Select(Regex.Escape)
            .ToArray();
        return new Regex($"(?<![A-Za-z0-9])(?:{string.Join('|', parts)})(?![A-Za-z0-9])", RegexOptions.CultureInvariant);
    }

    // No user information, the scheme and the host in lowercase, and no "/" at the end. The host ends at the first "/"
    // after an authority, or at the first ":" of the SCP-like "host:path".
    private static string Normalize(UserInfoSplit url)
    {
        int hostEnd = url.HasAuthority ? url.Rest.IndexOfAny(HostEndAfterAuthority) : url.Rest.IndexOf(':');
        hostEnd = hostEnd < 0 ? url.Rest.Length : hostEnd;
        return (url.Start.ToLowerInvariant() + url.Rest[..hostEnd].ToLowerInvariant() + url.Rest[hostEnd..]).TrimEnd('/');
    }

    // The path of a URL after its scheme, without the authority ("//host"), the query and the fragment.
    private static string UrlPath(string afterScheme)
    {
        int end = afterScheme.IndexOfAny(QueryOrFragment);
        string path = (end < 0 ? afterScheme : afterScheme[..end]).Replace('\\', '/');
        if (!path.StartsWith("//", StringComparison.Ordinal))
        {
            return path;
        }
        int start = path.IndexOf('/', 2);
        return start < 0 ? string.Empty : path[start..];
    }

    // Node's querystring.parse, which splitGitPackageUrl uses: pairs split at "&", the name and the value split at the
    // first "=", "+" for a space, and "%XX" for an escaped byte. This build refuses a second "path".
    private static string? PathValue(string? query, string where)
    {
        if (query is null)
        {
            return null;
        }
        string? value = null;
        foreach (string pair in query.Split('&'))
        {
            int equals = pair.IndexOf('=');
            if (QueryDecode(equals < 0 ? pair : pair[..equals]) != PathParameter)
            {
                continue;
            }
            if (value is not null)
            {
                throw new BuildConfigurationException($"{where} has the 'path' parameter twice.");
            }
            value = QueryDecode(equals < 0 ? string.Empty : pair[(equals + 1)..]);
        }
        return value;
    }

    private static string QueryDecode(string text)
    {
        return Uri.UnescapeDataString(text.Replace('+', ' '));
    }

    // parseGitUrlQueryString: the path counts from the repository root, with or without a leading "/". Unity drops
    // empty and "." folder names, and it requires "/" between folder names. This build also refuses "..", a drive
    // letter and a network share, so that the path cannot leave the repository.
    private static string NormalizePackagePath(string? value, string where)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }
        string[] names = value.Split('/').Where(name => name is not ("" or ".")).ToArray();
        string? problem = value.Contains('\\') ? "Unity requires '/' between folder names"
            : value.Contains(':') ? "':' can name a drive"
            : value.StartsWith("//", StringComparison.Ordinal) ? "'//' at the start names a network share"
            : names.Contains("..") ? "'..' names a parent folder"
            : names.Select(FolderNameProblem).FirstOrDefault(p => p is not null);
        if (problem is not null)
        {
            throw new BuildConfigurationException($"{where} has the 'path' parameter {FileNames.Display(value)}. It must name a folder inside the repository, from the repository root: {problem}.");
        }
        return string.Join('/', names);
    }

    private static string? FolderNameProblem(string name)
    {
        return FileNames.Problem(name) is string reason ? $"the folder name {FileNames.Display(name)} is not allowed ({reason})" : null;
    }

    // A revision is a branch name, a tag name or a full commit hash. The checks after the first one are the rules of
    // "git check-ref-format" for a branch or a tag, and Git refuses a branch name that starts with "-".
    private static void CheckRevision(string? revision, string where)
    {
        if (revision is null)
        {
            return;
        }
        if (PathInRevision.IsMatch(revision))
        {
            throw new BuildConfigurationException($"{where} has the 'path' parameter after the revision marker '#'. Unity requires the path first.");
        }
        if (revision.StartsWith('-'))
        {
            throw new BuildConfigurationException($"{where} has the revision {FileNames.Display(revision)}, which starts with '-'.");
        }
        if (!FullCommitHashText.IsMatch(revision) && RefNameProblem(revision) is string problem)
        {
            throw new BuildConfigurationException($"{where} has the revision {FileNames.Display(revision)}. It is not a branch name, a tag name or a full commit hash: {problem}.");
        }
    }

    private static string? RefNameProblem(string name)
    {
        if (name == "@")
        {
            return "a name cannot be '@'";
        }
        foreach (char c in name)
        {
            if (c <= ' ' || c == '\u007F' || "~^:?*[\\".Contains(c))
            {
                return $"it contains the character {FileNames.Display(c.ToString())}";
            }
        }
        if (name.Contains("..", StringComparison.Ordinal) || name.Contains("@{", StringComparison.Ordinal) || name.Contains("//", StringComparison.Ordinal))
        {
            return "it contains '..', '@{' or '//'";
        }
        if (name.StartsWith('/') || name.EndsWith('/') || name.EndsWith('.'))
        {
            return "it starts or ends with '/', or it ends with '.'";
        }
        return name.Split('/').Any(part => part.StartsWith('.') || part.EndsWith(".lock", StringComparison.Ordinal))
            ? "a part of it starts with '.' or ends with '.lock'"
            : null;
    }
}
