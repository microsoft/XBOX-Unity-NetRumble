using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IlScan.Metadata;

/// <summary>
/// The DLLs of a class library in index order: the files of the folder itself first, then the files of its subfolders,
/// each group by path. When two files have one assembly name, the first one wins.
/// </summary>
public sealed class ClassLibraryFiles
{
    private const string AssemblyFilePattern = "*.dll";

    private ClassLibraryFiles(string folder, IReadOnlyList<string> files)
    {
        Folder = folder;
        Files = files;
    }

    public string Folder { get; }

    public IReadOnlyList<string> Files { get; }

    /// <summary>Every DLL in the folder and its subfolders.</summary>
    public static ClassLibraryFiles InFolder(string folder)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        try
        {
            return Ordered(root, Directory.EnumerateFiles(root, AssemblyFilePattern, SearchOption.AllDirectories).ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScanException($"Cannot list the class-library folder {folder}: {ex.Message}");
        }
    }

    /// <summary>Exactly the listed DLLs, such as the ones that a build recorded. The caller has checked that each one is in the folder.</summary>
    public static ClassLibraryFiles Listed(string folder, IEnumerable<string> files) =>
        Ordered(Path.TrimEndingDirectorySeparator(folder), files.ToList());

    private static ClassLibraryFiles Ordered(string root, List<string> files)
    {
        if (files.Count == 0)
        {
            throw new ScanException($"The class-library folder {root} has no {AssemblyFilePattern} files.");
        }

        return new ClassLibraryFiles(root, files
            .OrderBy(path => Path.GetDirectoryName(path) == root ? 0 : 1)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList());
    }
}
