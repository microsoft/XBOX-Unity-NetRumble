using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnityBuild.Assets;

/// <summary>
/// The files that the Unity asset database imports from a folder. Unity ignores hidden folders, names that start
/// with "." or end with "~", names "cvs", and files with the extension ".tmp" (Unity Manual, "Special folder names").
/// </summary>
internal sealed class AssetFiles
{
    private AssetFiles(string root, IReadOnlyList<string> relativePaths)
    {
        Root = root;
        RelativePaths = relativePaths;
    }

    public string Root { get; }

    /// <summary>Relative paths with forward slashes, in ordinal order.</summary>
    public IReadOnlyList<string> RelativePaths { get; }

    public static AssetFiles Scan(string root, IReadOnlyCollection<string>? skippedFolders = null)
    {
        string fullRoot = Path.GetFullPath(root);
        var paths = new List<string>();
        Walk(fullRoot, string.Empty, paths, skippedFolders ?? Array.Empty<string>());
        paths.Sort(StringComparer.Ordinal);
        return new AssetFiles(fullRoot, paths);
    }

    public static bool IsIgnoredName(string name, bool isDirectory)
    {
        return name.StartsWith('.')
            || name.EndsWith('~')
            || name.Equals("cvs", StringComparison.OrdinalIgnoreCase)
            || (!isDirectory && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>True when any segment of a relative path (forward slashes) is ignored by Unity.</summary>
    public static bool IsIgnoredRelativePath(string relativePath)
    {
        string[] segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < segments.Length; i++)
        {
            if (IsIgnoredName(segments[i], isDirectory: i < segments.Length - 1))
            {
                return true;
            }
        }
        return false;
    }

    public IEnumerable<string> WithExtension(string extension)
    {
        foreach (string path in RelativePaths)
        {
            if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                yield return path;
            }
        }
    }

    public string FullPath(string relativePath)
    {
        return Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    // The skipped folders are names of folders directly in the root.
    private static void Walk(string directory, string relativePrefix, List<string> paths, IReadOnlyCollection<string> skippedFolders)
    {
        var info = new DirectoryInfo(directory);
        foreach (FileSystemInfo entry in info.EnumerateFileSystemInfos())
        {
            bool isDirectory = (entry.Attributes & FileAttributes.Directory) != 0;
            bool isHidden = (entry.Attributes & FileAttributes.Hidden) != 0;
            if (IsIgnoredName(entry.Name, isDirectory) || (isDirectory && isHidden))
            {
                continue;
            }
            if (isDirectory && relativePrefix.Length == 0 && skippedFolders.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }
            string relative = relativePrefix + entry.Name;
            if (isDirectory)
            {
                Walk(entry.FullName, relative + "/", paths, skippedFolders);
            }
            else
            {
                paths.Add(relative);
            }
        }
    }
}
