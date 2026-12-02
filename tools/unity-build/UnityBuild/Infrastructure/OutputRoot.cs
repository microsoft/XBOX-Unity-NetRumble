using System;
using System.Collections.Generic;
using System.IO;

namespace UnityBuild.Infrastructure;

/// <summary>
/// A folder that the build writes into: the output folder, the cache, or a folder inside one of them. It owns the
/// paths that the build writes, moves or deletes: each one is an <see cref="OutputPath"/> from <see cref="Resolve"/>.
/// </summary>
internal sealed class OutputRoot
{
    private OutputRoot(string fullPath)
    {
        FullPath = fullPath;
    }

    public string FullPath { get; }

    /// <summary>A root that the command line names, such as --out or --cache. It is the one path that the build does not check.</summary>
    public static OutputRoot At(string path)
    {
        return new OutputRoot(Path.GetFullPath(path));
    }

    /// <summary>A checked folder inside another root, as a root of its own.</summary>
    public static OutputRoot Folder(OutputPath folder)
    {
        return new OutputRoot(folder.FullPath);
    }

    /// <summary>A path inside this folder. A path that leaves it, for example a rooted path or one with "..", stops the build (exit code 2).</summary>
    public OutputPath Resolve(params string[] relativeParts)
    {
        return OutputPath.Inside(this, relativeParts);
    }

    public OutputRoot Subfolder(params string[] relativeParts)
    {
        return Folder(Resolve(relativeParts));
    }

    public override string ToString()
    {
        return FullPath;
    }
}

/// <summary>A canonical full path inside an <see cref="OutputRoot"/>. Only <see cref="Inside"/> makes one, and it checks that.</summary>
internal sealed class OutputPath
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private OutputPath(OutputRoot root, string fullPath)
    {
        Root = root;
        FullPath = fullPath;
    }

    public OutputRoot Root { get; }

    public string FullPath { get; }

    /// <summary>The folder that holds this path: the root or a folder inside it.</summary>
    public string Folder => Path.GetDirectoryName(FullPath)!;

    /// <summary>
    /// Combines the parts under the root, makes the canonical full path, and compares it with the root plus a trailing
    /// separator, ignoring case on Windows. A path that is not strictly inside the root is a configuration error.
    /// </summary>
    public static OutputPath Inside(OutputRoot root, IReadOnlyList<string> relativeParts)
    {
        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine([root.FullPath, .. relativeParts]));
        }
        catch (ArgumentException e)
        {
            throw new BuildConfigurationException($"The build refused to write '{string.Join("/", relativeParts)}' in {root.FullPath}: it is not a valid path. {e.Message}", e);
        }
        string prefix = Path.EndsInDirectorySeparator(root.FullPath) ? root.FullPath : root.FullPath + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, PathComparison) || full.Length == prefix.Length)
        {
            throw new BuildConfigurationException($"The build refused to write {full}: it is not inside the folder {root.FullPath}.");
        }
        return new OutputPath(root, full);
    }

    /// <summary>The path with <paramref name="suffix"/> after its name, such as "build-report.json.partial", in the same root.</summary>
    public OutputPath WithSuffix(string suffix)
    {
        return Inside(Root, new[] { Path.GetRelativePath(Root.FullPath, FullPath) + suffix });
    }

    public override string ToString()
    {
        return FullPath;
    }
}
