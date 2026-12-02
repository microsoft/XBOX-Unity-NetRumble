// One version of the repository's code for the release checks: the working tree, or a commit that Git reads.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace ReleaseCheck;

/// <summary>The files of one version of the repository that the release checks read: code, assembly definitions and rules.</summary>
internal interface ISourceTree
{
    /// <summary>What the tree is, for messages: "the working tree", or the commit.</summary>
    string Name { get; }

    /// <summary>
    /// The paths in the repository, with '/' between their parts, of the files under <paramref name="folder"/> whose names
    /// end with <paramref name="extension"/>, in ordinal order. A folder that the tree does not have is a configuration error.
    /// </summary>
    IReadOnlyList<string> Files(string folder, string extension);

    /// <summary>The text of a file of <see cref="Files"/>.</summary>
    string ReadText(string path);
}

/// <summary>The working tree of the repository, as the file system has it.</summary>
internal sealed class WorkingTree : ISourceTree
{
    private readonly string _repository;

    /// <param name="repository">The full path of the repository.</param>
    public WorkingTree(string repository)
    {
        _repository = repository;
    }

    public string Name => "the working tree";

    public IReadOnlyList<string> Files(string folder, string extension)
    {
        string root = Path.GetFullPath(Path.Combine(_repository, folder));
        if (!Directory.Exists(root))
        {
            throw new ConfigurationException($"The folder {folder} does not exist in the repository.");
        }
        var files = new List<string>();
        foreach (string file in Directory.EnumerateFiles(root, "*" + extension, SearchOption.AllDirectories))
        {
            files.Add(Path.GetRelativePath(_repository, file).Replace('\\', '/'));
        }
        files.Sort(StringComparer.Ordinal);
        return files;
    }

    public string ReadText(string path) => File.ReadAllText(Path.Combine(_repository, path));
}

/// <summary>
/// The files of one commit, which Git gives as a tar archive of the folders that a check names. Only the code files, the
/// assembly definitions and the JSON files stay in memory, so the other assets of the folders cost nothing.
/// </summary>
internal sealed class CommitTree : ISourceTree
{
    private static readonly string[] KeptExtensions = { ".cs", ".asmdef", ".json" };

    private readonly Dictionary<string, string> _texts;
    private readonly HashSet<string> _folders;

    private CommitTree(string commit, Dictionary<string, string> texts, HashSet<string> folders)
    {
        Commit = commit;
        _texts = texts;
        _folders = folders;
    }

    /// <summary>The full hash of the commit.</summary>
    public string Commit { get; }

    public string Name => "the base " + Commit.Substring(0, 7);

    /// <summary>The full hash of <paramref name="revision"/>, which must name a commit of the repository.</summary>
    public static string Resolve(string repository, string revision)
    {
        if (revision.StartsWith("-", StringComparison.Ordinal))
        {
            throw new ConfigurationException($"The base '{revision}' is not a commit.");
        }
        try
        {
            return Git.Text(repository, "rev-parse", "--verify", "--quiet", revision + "^{commit}").Trim();
        }
        catch (ConfigurationException)
        {
            throw new ConfigurationException($"The base '{revision}' is not a commit of the repository.");
        }
    }

    /// <summary>The text of one file of <paramref name="commit"/>.</summary>
    public static string ReadFile(string repository, string commit, string path)
        => Git.Text(repository, "show", commit + ":" + path);

    /// <summary>Reads the files under <paramref name="folders"/> at <paramref name="commit"/>, a full hash.</summary>
    public static CommitTree Read(string repository, string commit, IReadOnlyCollection<string> folders)
    {
        var arguments = new List<string> { "archive", "--format=tar", commit, "--" };
        arguments.AddRange(folders);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        Git.Run(repository, arguments, stream =>
        {
            using var reader = new TarReader(stream, leaveOpen: true);
            while (reader.GetNextEntry() is TarEntry entry)
            {
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null || !Kept(entry.Name))
                {
                    continue;
                }
                using var text = new StreamReader(entry.DataStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: -1, leaveOpen: true);
                texts[entry.Name] = text.ReadToEnd();
            }
        });
        return new CommitTree(commit, texts, new HashSet<string>(folders, StringComparer.Ordinal));
    }

    public IReadOnlyList<string> Files(string folder, string extension)
    {
        if (!_folders.Contains(folder))
        {
            throw new ConfigurationException($"The check did not read the folder {folder} of {Name}.");
        }
        var files = new List<string>();
        string prefix = folder + "/";
        foreach (string path in _texts.Keys)
        {
            if (path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                files.Add(path);
            }
        }
        files.Sort(StringComparer.Ordinal);
        return files;
    }

    public string ReadText(string path)
        => _texts.TryGetValue(path, out string? text) ? text : throw new ConfigurationException($"{Name} has no file {path}.");

    private static bool Kept(string path)
    {
        foreach (string extension in KeptExtensions)
        {
            if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>Runs Git in the repository with an argument list, never through a shell.</summary>
internal static class Git
{
    /// <summary>The standard output of a Git command, as text. A failure of Git is a configuration error.</summary>
    public static string Text(string repository, params string[] arguments)
    {
        string text = string.Empty;
        Run(repository, arguments, stream =>
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: -1, leaveOpen: true);
            text = reader.ReadToEnd();
        });
        return text;
    }

    /// <summary>Runs a Git command and gives its standard output to <paramref name="read"/>, which must read it to the end.</summary>
    public static void Run(string repository, IReadOnlyList<string> arguments, Action<Stream> read)
    {
        var start = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("-C");
        start.ArgumentList.Add(repository);
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new ConfigurationException("Git did not start.");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ConfigurationException($"Git did not start, so the check cannot read the base: {e.Message}");
        }

        using (process)
        {
            Task<string> errors = process.StandardError.ReadToEndAsync();
            read(process.StandardOutput.BaseStream);
            process.StandardOutput.BaseStream.CopyTo(Stream.Null);
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                string message = errors.Result.Trim();
                throw new ConfigurationException($"git {arguments[0]} failed with exit code {process.ExitCode}{(message.Length > 0 ? ": " + message : ".")}");
            }
        }
    }
}
