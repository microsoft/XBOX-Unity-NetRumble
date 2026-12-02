using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityBuild.Assets;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

/// <summary>A Git package in the cache: its folder and the full hash of its commit.</summary>
internal sealed record GitCheckout(string Directory, string Commit);

/// <summary>
/// Keeps each Git package in a folder of the cache. The folder name comes from the SHA-256 of the normalized
/// repository URL, the commit and the package path. The folder is immutable after a complete write, as in
/// <see cref="TarballCache"/>. Git works in "&lt;key&gt;.clone". The package files move to "&lt;key&gt;.partial", the
/// cache deletes the clone, writes the marker file with the package's identity, and then renames the folder. It never
/// uses a ".partial" or ".clone" folder. A failed fetch deletes both. One that an earlier run left behind is deleted,
/// and the package is fetched again.
/// </summary>
internal sealed class GitPackageCache
{
    private const int KeyLength = 12;
    private const string CompleteMarkerName = ".complete";
    private const string StagingSuffix = ".partial";
    private const string CloneSuffix = ".clone";
    private const string ManifestFileName = "package.json";

    // The first line of a package's identity. Format 2 checks the package path for symbolic links, so a folder that an
    // older version of the tool cached never counts as complete.
    private const string IdentityFormat = "git cache format 2";

    // custom-packlist.mts, getIgnoreFilePath: Unity leaves out the files that the first of these files at the package root names.
    private static readonly string[] IgnoreFileNames = { ".npmignore", ".gitignore" };

    private readonly OutputRoot _root;
    private readonly GitClient _git;
    private readonly RetryingFileSystem _fileSystem;
    private readonly TextWriter _log;

    public GitPackageCache(OutputRoot root, GitClient git, RetryingFileSystem fileSystem, TextWriter log)
    {
        _root = root;
        _git = git;
        _fileSystem = fileSystem;
        _log = log;
        FileWriter.CreateFolder(_root);
    }

    /// <summary>The package folder of the URL's commit. A full commit hash that the cache holds needs no Git command.</summary>
    public GitCheckout Get(GitPackageUrl url)
    {
        string commit = url.FullCommitHash ?? _git.ResolveCommit(url, _root.FullPath);
        string identity = $"{IdentityFormat}\nurl {url.NormalizedRepository}\ncommit {commit}\npath {url.PathDisplay}\n";
        OutputPath target = _root.Resolve(Hashing.Sha256OfText(identity)[..KeyLength]);
        if (IsComplete(target, identity))
        {
            _log.WriteLine($"Git package {url.Display}: commit {commit}, from the cache.");
            return new GitCheckout(target.FullPath, commit);
        }

        _log.WriteLine($"Git package {url.Display}: fetching commit {commit}.");
        OutputPath staging = target.WithSuffix(StagingSuffix);
        OutputPath clone = target.WithSuffix(CloneSuffix);
        _fileSystem.DeleteDirectoryIfPresent(target);
        DeleteWorkFolders(staging, clone);
        try
        {
            FetchInto(url, commit, clone, staging);
        }
        catch
        {
            // A failed fetch leaves no work folder behind, also for a revision that no later run asks for.
            TryDeleteWorkFolders(staging, clone);
            throw;
        }
        FileWriter.WriteText(OutputRoot.Folder(staging).Resolve(CompleteMarkerName), identity);
        _fileSystem.MoveDirectory(staging, target);
        return new GitCheckout(target.FullPath, commit);
    }

    // Checks out the commit in the clone folder, moves the package files to the staging folder, and deletes the clone.
    private void FetchInto(GitPackageUrl url, string commit, OutputPath clone, OutputPath staging)
    {
        _fileSystem.CreateDirectory(clone);
        _git.CheckOut(url, commit, clone.FullPath);
        OutputRoot package = PlainPackageFolder(url, commit, clone);
        RequirePackageFolder(url, commit, package);
        _fileSystem.CreateDirectory(staging);
        MoveFiles(package, OutputRoot.Folder(staging), Array.Empty<string>());
        DeleteClone(clone);
    }

    private static bool IsComplete(OutputPath target, string identity)
    {
        try
        {
            return File.ReadAllText(Path.Combine(target.FullPath, CompleteMarkerName)) == identity;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    // Git made these folders from trees of the commit (GitClient.CheckOut). A symbolic link or a junction on disk could
    // still lead outside the clone, so every folder from the clone to the package folder, both included, must be a
    // plain folder before the cache reads or moves anything.
    private static OutputRoot PlainPackageFolder(GitPackageUrl url, string commit, OutputPath clone)
    {
        OutputRoot folder = OutputRoot.Folder(clone);
        RequirePlainFolder(url, commit, folder, "/");
        string[] names = url.PackagePath.Length == 0 ? Array.Empty<string>() : url.PackagePath.Split('/');
        for (int count = 1; count <= names.Length; count++)
        {
            folder = folder.Subfolder(names[count - 1]);
            RequirePlainFolder(url, commit, folder, "/" + string.Join('/', names[..count]));
        }
        return folder;
    }

    private static void RequirePlainFolder(GitPackageUrl url, string commit, OutputRoot folder, string shownPath)
    {
        if (AttributesOf(folder.FullPath) is not { } attributes
            || (attributes & FileAttributes.Directory) == 0
            || (attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new BuildConfigurationException($"{url.Display}: after the checkout of the commit {commit}, {shownPath} is not a plain folder. A symbolic link or a junction there could lead outside the Git checkout, so the build reads nothing from it.");
        }
    }

    // Unity Manual: the folder that "path" names must hold the package manifest. The cache reads it only when it is a
    // plain file, not a symbolic link.
    private static void RequirePackageFolder(GitPackageUrl url, string commit, OutputRoot package)
    {
        string manifestPath = Path.Combine(package.FullPath, ManifestFileName);
        FileAttributes? attributes = AttributesOf(manifestPath);
        if (attributes is { } found && (found & FileAttributes.ReparsePoint) != 0)
        {
            throw new BuildConfigurationException($"{url.Display}: the {ManifestFileName} in {url.PathDisplay} of the commit {commit} is a symbolic link. The build reads nothing through it.");
        }
        using (JsonDocument? manifest = attributes is { } file && (file & FileAttributes.Directory) == 0 ? JsonFiles.TryRead(manifestPath) : null)
        {
            if (manifest is null)
            {
                throw new BuildConfigurationException($"{url.Display}: the folder {url.PathDisplay} of the commit {commit} has no {ManifestFileName}.");
            }
        }
        string? ignoreFile = IgnoreFileNames.FirstOrDefault(name => Path.Exists(Path.Combine(package.FullPath, name)));
        if (ignoreFile is not null)
        {
            throw new BuildConfigurationException($"{url.Display}: the package folder has a {ignoreFile} file. Unity leaves out the files that it names, and this build does not apply such rules.");
        }
    }

    // The attributes of the entry itself, never of what a link leads to. Null when the entry does not exist.
    private static FileAttributes? AttributesOf(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    // Unity copies the files that its pack list keeps, and no file under a symbolic link (custom-packlist.mts). The cache
    // also leaves out what the Unity asset database ignores, as the tarball cache does.
    private void MoveFiles(OutputRoot source, OutputRoot destination, string[] folder)
    {
        string path = folder.Length == 0 ? source.FullPath : source.Resolve(folder).FullPath;
        foreach (FileSystemInfo entry in new DirectoryInfo(path).GetFileSystemInfos())
        {
            bool isDirectory = (entry.Attributes & FileAttributes.Directory) != 0;
            string[] names = [.. folder, entry.Name];
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 || AssetFiles.IsIgnoredName(entry.Name, isDirectory) || UnityPackList.Excludes(names))
            {
                continue;
            }
            if (isDirectory)
            {
                MoveFiles(source, destination, names);
                continue;
            }
            if (folder.Length > 0)
            {
                _fileSystem.CreateDirectory(destination.Resolve(folder));
            }
            _fileSystem.ReplaceFile(source.Resolve(names), destination.Resolve(names));
        }
    }

    private void DeleteWorkFolders(OutputPath staging, OutputPath clone)
    {
        _fileSystem.DeleteDirectoryIfPresent(staging);
        DeleteClone(clone);
    }

    // The first error stays the reason why the build stops. The next fetch of the same package deletes what is left.
    private void TryDeleteWorkFolders(OutputPath staging, OutputPath clone)
    {
        try
        {
            DeleteWorkFolders(staging, clone);
        }
        catch (Exception e) when (e is BuildConfigurationException or IOException or UnauthorizedAccessException)
        {
            _log.WriteLine($"Could not delete the work folders of the failed Git fetch, {staging} and {clone}: {e.Message}");
        }
    }

    // Git makes its object files read-only, and Windows does not delete a read-only file.
    private void DeleteClone(OutputPath clone)
    {
        ClearReadOnly(new DirectoryInfo(clone.FullPath));
        _fileSystem.DeleteDirectoryIfPresent(clone);
    }

    private static void ClearReadOnly(DirectoryInfo directory)
    {
        FileSystemInfo[] entries;
        try
        {
            entries = directory.GetFileSystemInfos();
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }
        foreach (FileSystemInfo entry in entries)
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }
            if (entry is DirectoryInfo subfolder)
            {
                ClearReadOnly(subfolder);
            }
            else if ((entry.Attributes & FileAttributes.ReadOnly) != 0)
            {
                entry.Attributes &= ~FileAttributes.ReadOnly;
            }
        }
    }
}
