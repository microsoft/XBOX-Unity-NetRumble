using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

/// <summary>
/// Runs the Git client for Git packages, as the Package Manager of Unity 6000.3 does (UPM server,
/// lib/private/git-exec.js and lib/private/packages/git.js). It runs git from a folder on the PATH with an argument
/// list, never through a shell, and Git can ask nobody for anything. Its messages hold no user information.
/// </summary>
internal sealed class GitClient
{
    // Unity asks for "HEAD", the default branch of the remote, when the URL names no revision.
    private const string DefaultRevision = "HEAD";
    private const string PeeledSuffix = "^{}";
    private const string TreeMode = "040000";
    private const string SymbolicLinkMode = "120000";
    private const string SubmoduleMode = "160000";

    // cloneGitPackage: when the server refuses a commit that no branch or tag names, Unity fetches the branches.
    private const string UnadvertisedObject = "unadvertised object";
    private const string BranchesRefSpec = "+refs/heads/*:refs/remotes/origin/*";

    // An empty core.askPass keeps Git from starting a password program. Unity sets core.longpaths in each clone on Windows.
    private static readonly string[] CommonOptions = { "-c", "core.askPass=", "-c", "core.longpaths=true" };

    private static readonly IReadOnlyDictionary<string, string?> GitEnvironment = new Dictionary<string, string?>
    {
        // Unity sets this too: Git asks for no user name or password in a terminal.
        ["GIT_TERMINAL_PROMPT"] = "0",
        // Git Credential Manager, the credential helper of Git for Windows, opens no sign-in window.
        ["GCM_INTERACTIVE"] = "never",
        // Git and OpenSSH start no password program, such as the one of an editor's terminal.
        ["GIT_ASKPASS"] = null,
        ["SSH_ASKPASS"] = null,
        // Git LFS downloads nothing. Files in Git LFS stay pointer files.
        ["GIT_LFS_SKIP_SMUDGE"] = "1",
        // The package path is a path, not a pattern.
        ["GIT_LITERAL_PATHSPECS"] = "1",
        // A Git hook can set these for its own repository. Each command here uses only the repository in its working folder.
        ["GIT_DIR"] = null,
        ["GIT_WORK_TREE"] = null,
        ["GIT_INDEX_FILE"] = null,
        ["GIT_OBJECT_DIRECTORY"] = null,
        ["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = null,
        ["GIT_COMMON_DIR"] = null,
        ["GIT_IMPLICIT_WORK_TREE"] = null,
        ["GIT_GRAFT_FILE"] = null,
        ["GIT_NO_REPLACE_OBJECTS"] = null,
        ["GIT_REPLACE_REF_BASE"] = null,
        ["GIT_PREFIX"] = null,
        ["GIT_SHALLOW_FILE"] = null,
    };

    private static readonly Regex RemoteRef = new(@"^(?<hash>[0-9a-f]{40})\t(?<ref>.+)\z", RegexOptions.CultureInvariant);

    // parseLsRemoteOutput: a branch, a tag, or the commit of an annotated tag ("^{}").
    private static readonly Regex BranchOrTag = new(@"^refs/(?:(?<branch>heads)|tags)/(?<name>[^^]+)(?<peeled>\^\{\})?\z", RegexOptions.CultureInvariant);

    private static readonly Regex ShortenedHash = new(@"^[0-9A-Fa-f]{4,39}\z", RegexOptions.CultureInvariant);

    // One entry of "git ls-tree": the mode, the type and the object, then a tab and the path.
    private static readonly Regex TreeEntry = new(@"^(?<mode>[0-7]{6}) [a-z]+ [0-9a-f]{40}\t", RegexOptions.CultureInvariant);

    private readonly TextWriter _log;
    private string? _executable;

    public GitClient(TextWriter log)
    {
        _log = log;
    }

    /// <summary>
    /// The commit that the URL's branch, tag or default branch names on the remote (resolveCommitish). For one name,
    /// Unity prefers the default branch, then the commit of an annotated tag, then a tag, then a branch.
    /// </summary>
    public string ResolveCommit(GitPackageUrl url, string workingDirectory)
    {
        string revision = url.Revision ?? DefaultRevision;
        ProcessResult result = Run(workingDirectory, "ls-remote", "--", url.RepositoryUrl, revision, revision + PeeledSuffix);
        Require(result, url, "read the branches and tags of the repository");
        string? best = null;
        int bestRank = 0;
        foreach (string line in result.StandardOutputLines)
        {
            Match remoteRef = RemoteRef.Match(line);
            if (remoteRef.Success && Rank(remoteRef.Groups["ref"].Value, revision) is int rank && rank > bestRank)
            {
                best = remoteRef.Groups["hash"].Value;
                bestRank = rank;
            }
        }
        return best ?? throw new BuildConfigurationException(UnknownRevision(url, revision));
    }

    /// <summary>
    /// Puts the package folder of one commit into an empty folder, as cloneGitPackage does: a new repository, a fetch
    /// of that commit alone, and a checkout of the package folder.
    /// </summary>
    public void CheckOut(GitPackageUrl url, string commit, string folder)
    {
        Require(Run(folder, "init", "-q"), url, "make a repository");
        ProcessResult fetch = Run(folder, "fetch", "-q", "--depth=1", "--no-tags", "--", url.RepositoryUrl, commit);
        if (fetch.ExitCode != 0 && fetch.OutputLines.Any(line => line.Contains(UnadvertisedObject, StringComparison.Ordinal)))
        {
            _log.WriteLine($"Git package {url.Display}: the server sends only commits that a branch or a tag names. Fetching all branches, as Unity does.");
            fetch = Run(folder, "fetch", "-q", "--no-tags", "--", url.RepositoryUrl, BranchesRefSpec);
        }
        Require(fetch, url, $"fetch the commit {commit}");
        ProcessResult verify = Run(folder, "rev-parse", "--verify", "-q", commit + "^{commit}");
        if (verify.ExitCode != 0 || verify.StandardOutputLines is not [string found] || found != commit)
        {
            throw new BuildConfigurationException($"{url.Display}: {commit} is not a commit of the repository.");
        }
        RequireFolders(url, commit, folder);
        string pathSpec = url.PackagePath.Length == 0 ? "." : url.PackagePath;
        ProcessResult files = Run(folder, "ls-tree", "-r", commit, "--", pathSpec);
        Require(files, url, $"list the files of the commit {commit}");
        if (files.StandardOutputLines.Count == 0)
        {
            throw new BuildConfigurationException($"{url.Display}: the commit {commit} has no folder {url.PathDisplay}.");
        }
        if (files.StandardOutputLines.Any(line => line.StartsWith(SubmoduleMode + " ", StringComparison.Ordinal)))
        {
            throw new BuildConfigurationException($"{url.Display}: the folder {url.PathDisplay} of the commit {commit} has a Git submodule. Unity fetches submodules, and this build does not.");
        }
        Require(Run(folder, "checkout", "-q", commit, "--", pathSpec), url, $"check out the folder {url.PathDisplay} of the commit {commit}");
    }

    // The package folder and every folder above it must be folders (trees) of the commit. A symbolic link there (mode
    // 120000) can lead outside the checkout, so the build stops before Git checks anything out.
    private void RequireFolders(GitPackageUrl url, string commit, string folder)
    {
        string[] names = url.PackagePath.Length == 0 ? Array.Empty<string>() : url.PackagePath.Split('/');
        for (int count = 1; count <= names.Length; count++)
        {
            string path = string.Join('/', names[..count]);
            ProcessResult entry = Run(folder, "ls-tree", commit, "--", path);
            Require(entry, url, $"read the entry /{path} of the commit {commit}");
            Match match = entry.StandardOutputLines is [string line] ? TreeEntry.Match(line) : Match.Empty;
            if (!match.Success)
            {
                throw new BuildConfigurationException($"{url.Display}: the commit {commit} has no folder /{path}.");
            }
            string mode = match.Groups["mode"].Value;
            if (mode != TreeMode)
            {
                string kind = mode switch
                {
                    SymbolicLinkMode => "a symbolic link",
                    SubmoduleMode => "a Git submodule",
                    _ => "a file",
                };
                throw new BuildConfigurationException($"{url.Display}: /{path} in the commit {commit} must be a folder, but it is {kind}. The build reads nothing through it.");
            }
        }
    }

    // parseLsRemoteOutput: the higher rank wins for one name. A null rank is another name.
    private static int? Rank(string reference, string revision)
    {
        if (reference == DefaultRevision)
        {
            return revision == DefaultRevision ? 4 : null;
        }
        Match match = BranchOrTag.Match(reference);
        if (!match.Success || match.Groups["name"].Value != revision)
        {
            return null;
        }
        return match.Groups["branch"].Success ? 1 : match.Groups["peeled"].Success ? 3 : 2;
    }

    private static string UnknownRevision(GitPackageUrl url, string revision)
    {
        string message = $"{url.Display}: the repository has no branch or tag {FileNames.Display(revision)}, and the revision is not a full commit hash. Unity needs a branch name, a tag name or a full 40-digit commit hash.";
        return ShortenedHash.IsMatch(revision)
            ? message + " Unity does not support a shortened commit hash. Write all 40 hex digits."
            : message;
    }

    private static void Require(ProcessResult result, GitPackageUrl url, string step)
    {
        if (result.ExitCode == 0)
        {
            return;
        }
        string output = string.Join(" ", result.OutputLines.Select(line => url.Redact(line.Trim())).Where(line => line.Length > 0));
        throw new BuildConfigurationException($"{url.Display}: Git could not {step} (exit code {result.ExitCode}). Git said: {FileNames.Display(output)}");
    }

    private ProcessResult Run(string workingDirectory, params string[] arguments)
    {
        return ProcessRunner.Run(Executable(), CommonOptions.Concat(arguments), workingDirectory, GitEnvironment);
    }

    private string Executable()
    {
        if (_executable is null)
        {
            string executable = FindOnPath();
            ProcessResult version = ProcessRunner.Run(executable, CommonOptions.Append("--version"), Path.GetDirectoryName(executable)!, GitEnvironment);
            _log.WriteLine($"Git client: {executable} ({string.Join(" ", version.StandardOutputLines)}).");
            _executable = executable;
        }
        return _executable;
    }

    // Unity finds git with "which" (git-exec.js). This build looks only in the PATH folders, never in the working
    // folder, and it runs only an executable file, so that no command interpreter reads the arguments.
    private static string FindOnPath()
    {
        string fileName = OperatingSystem.IsWindows() ? "git.exe" : "git";
        string[] folders = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string folder in folders.Select(f => f.Trim('"')).Where(Path.IsPathFullyQualified))
        {
            string candidate = Path.Combine(folder, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        throw new BuildConfigurationException($"A Git dependency needs the Git client, but no folder on the PATH has {fileName}. Install Git 2.14.0 or later (Unity Manual, Git dependencies).");
    }
}
