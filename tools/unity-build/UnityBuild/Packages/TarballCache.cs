using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using UnityBuild.Assets;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

/// <summary>
/// Extracts package tarballs into short cache folders named after the tarball SHA-1. Paths stay short because Windows
/// long paths may be off. The cache keeps only what the Unity asset database imports: it skips hidden and "~" folders.
/// A package folder is finished only when it holds a marker file with the tarball's SHA-1. The cache extracts into
/// "&lt;key&gt;.partial", writes the marker there, and then renames the folder. It never uses a ".partial" folder:
/// one that an earlier run left behind is deleted, and the tarball is extracted again.
/// </summary>
internal sealed class TarballCache
{
    private const int KeyLength = 12;
    private const string CompleteMarkerName = ".complete";
    private const string StagingSuffix = ".partial";

    private static readonly Regex Sha1Text = new("^[0-9a-f]{40}$", RegexOptions.CultureInvariant);

    private readonly OutputRoot _root;
    private readonly RetryingFileSystem _fileSystem;

    public TarballCache(OutputRoot root, RetryingFileSystem fileSystem)
    {
        _root = root;
        _fileSystem = fileSystem;
        FileWriter.CreateFolder(_root);
    }

    public string Extract(string tarballPath, string sha1)
    {
        // The key names the folders that this method deletes, so it must be plain hex: never a path.
        if (!Sha1Text.IsMatch(sha1))
        {
            throw new ArgumentException($"'{sha1}' is not a lowercase SHA-1 in hex.", nameof(sha1));
        }
        string key = sha1[..KeyLength];
        OutputPath target = _root.Resolve(key);
        if (IsComplete(target, sha1))
        {
            return target.FullPath;
        }
        OutputPath staging = _root.Resolve(key + StagingSuffix);
        _fileSystem.DeleteDirectoryIfPresent(target);
        _fileSystem.DeleteDirectoryIfPresent(staging);
        _fileSystem.CreateDirectory(staging);
        OutputRoot stagingRoot = OutputRoot.Folder(staging);
        ExtractInto(tarballPath, stagingRoot);
        FileWriter.WriteText(stagingRoot.Resolve(CompleteMarkerName), sha1);
        _fileSystem.MoveDirectory(staging, target);
        return target.FullPath;
    }

    private static bool IsComplete(OutputPath target, string sha1)
    {
        try
        {
            return File.ReadAllText(Path.Combine(target.FullPath, CompleteMarkerName)).Trim() == sha1;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Every entry stays inside the package folder. Each name in an entry's path must be a safe file name, and the
    /// destination must resolve inside <paramref name="destination"/>. Otherwise the build stops (exit code 2).
    /// </summary>
    private void ExtractInto(string tarballPath, OutputRoot destination)
    {
        using FileStream file = File.OpenRead(tarballPath);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        string? root = null;
        TarEntry? entry;
        while ((entry = reader.GetNextEntry()) is not null)
        {
            if (entry.EntryType is TarEntryType.GlobalExtendedAttributes or TarEntryType.ExtendedAttributes)
            {
                continue;
            }
            string name = entry.Name.Replace('\\', '/').TrimStart('/');
            int slash = name.IndexOf('/', StringComparison.Ordinal);
            string first = slash < 0 ? name : name[..slash];
            root ??= first;
            if (first != root)
            {
                throw new BuildConfigurationException($"{tarballPath}: entry {FileNames.Display(entry.Name)} is outside the package folder {FileNames.Display(root + "/")}.");
            }
            string relative = slash < 0 ? string.Empty : name[(slash + 1)..].TrimEnd('/');
            if (relative.Length == 0 || AssetFiles.IsIgnoredRelativePath(relative))
            {
                continue;
            }
            string[] names = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in names)
            {
                if (FileNames.Problem(part) is string problem)
                {
                    throw new BuildConfigurationException($"{tarballPath}: entry {FileNames.Display(entry.Name)} cannot be extracted: the name {FileNames.Display(part)} is not a safe file name ({problem}).");
                }
            }
            OutputPath path = destination.Resolve(names);
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    _fileSystem.CreateDirectory(path);
                    break;
                case TarEntryType.RegularFile:
                case TarEntryType.V7RegularFile:
                case TarEntryType.ContiguousFile:
                    FileWriter.WriteStream(path, entry.DataStream ?? Stream.Null);
                    break;
                default:
                    throw new BuildConfigurationException($"{tarballPath}: entry {FileNames.Display(entry.Name)} has type {entry.EntryType}, which a package must not contain.");
            }
        }
    }
}
