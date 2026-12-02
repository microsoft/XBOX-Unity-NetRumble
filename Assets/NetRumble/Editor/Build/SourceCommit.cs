// The commit that a player build builds, and whether the working tree is clean, read with Git for the build record.
#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The commit that a player build builds, and whether the working tree holds
    /// changes that no commit has; or why Git could not tell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The build record of each player names the commit, so a run and the results log of the
    /// certification can name the commit of each tested build. The package tool packs a release
    /// build only when its own commit is the same and both working trees are clean, so each
    /// package traces back to one commit.
    /// </para>
    /// <para>
    /// The class runs Git with fixed arguments in the project folder, and it waits a limited time
    /// for each answer. Without Git, or outside a Git repository, the commit is unread, and
    /// <see cref="Problem"/> says why in fixed text with no path. A release build then refuses to
    /// build, and a development build builds with a record that says so.
    /// </para>
    /// </remarks>
    internal sealed class SourceCommit
    {
        private const int TimeoutMilliseconds = 30_000;

        // The status of an entry of "git status --porcelain": two letters and a space before the path.
        private const int PorcelainStatusLength = 3;

        // With -z, Git ends each entry with a zero character and quotes no path, so a path with a space stays as it is.
        private const string StatusArguments = "status --porcelain -z";

        private const string FolderStatusArguments = "status --porcelain -z --ignored --untracked-files=all";

        private const string TreeEntryPrefix = "040000 tree ";

        // A commit ID of a SHA-1 or a SHA-256 repository.
        private static readonly Regex CommitId =
            new Regex("^[0-9a-f]{40}(?:[0-9a-f]{24})?$", RegexOptions.CultureInvariant);

        private readonly string _folder;

        private readonly string[] _changedPaths;

        private SourceCommit(
            string folder,
            string id,
            bool workingTreeClean,
            string problem,
            string[] changedPaths,
            bool gitInfoExcludeHasEntries,
            bool gitInfoExcludeRead)
        {
            _folder = folder;
            Id = id;
            WorkingTreeClean = workingTreeClean;
            Problem = problem;
            _changedPaths = changedPaths;
            GitInfoExcludeHasEntries = gitInfoExcludeHasEntries;
            GitInfoExcludeRead = gitInfoExcludeRead;
        }

        /// <summary>True when Git gave the commit and the state of the working tree.</summary>
        public bool IsRead => Problem.Length == 0;

        /// <summary>The full commit ID of HEAD, or empty when the commit is unread.</summary>
        public string Id { get; }

        /// <summary>
        /// True when Git lists no changed and no new file outside the ignored ones; false when the commit is unread.
        /// </summary>
        public bool WorkingTreeClean { get; }

        /// <summary>Why Git gave no commit, in fixed text with no path; empty when the commit is read.</summary>
        public string Problem { get; }

        /// <summary>True when the repository info/exclude has an active pattern.</summary>
        public bool GitInfoExcludeHasEntries { get; }

        /// <summary>True when the repository info/exclude state was read.</summary>
        public bool GitInfoExcludeRead { get; }

        /// <summary>
        /// A copy of the paths that Git lists as changed or new, from the root of the repository;
        /// empty when the working tree is clean or the commit is unread. A console build is never clean,
        /// because the console overlay changes shared files, so the build record of the console
        /// development build and the build manifest of the console release build keep these paths.
        /// </summary>
        public string[] ChangedPathArray() => (string[])_changedPaths.Clone();

        public string CleanFolderTree(string path)
        {
            if (!IsRead)
            {
                return string.Empty;
            }

            string? changes = RunGit(_folder, $"{FolderStatusArguments} -- \":(top,literal){path}\"", out _);
            if (changes is null || changes.Length > 0)
            {
                return string.Empty;
            }

            string? entry = RunGit(_folder, $"ls-tree --full-tree {Id} -- \"{path}\"", out _);
            if (entry is null || !entry.StartsWith(TreeEntryPrefix, StringComparison.Ordinal))
            {
                return string.Empty;
            }

            int start = TreeEntryPrefix.Length;
            int end = entry.IndexOf('\t', start);
            string tree = end < 0 ? string.Empty : entry.Substring(start, end - start);
            return CommitId.IsMatch(tree) ? tree : string.Empty;
        }

        /// <summary>
        /// Reads the commit and the state of the working tree of the repository that holds <paramref name="folder"/>.
        /// </summary>
        public static SourceCommit Read(string folder)
        {
            string? head = RunGit(folder, "rev-parse HEAD", out string problem)?.Trim();

            if (head is null)
            {
                return Unread(problem);
            }

            if (!CommitId.IsMatch(head))
            {
                return Unread("Git gave no commit ID for HEAD.");
            }

            string? changes = RunGit(folder, StatusArguments, out problem);
            if (changes is null)
            {
                return Unread(problem);
            }

            bool hasInfoExcludeEntries = HasInfoExcludeEntries(folder, out bool infoExcludeRead);
            return new SourceCommit(
                folder,
                head,
                changes.Length == 0,
                string.Empty,
                PathsOf(changes),
                hasInfoExcludeEntries,
                infoExcludeRead);
        }

        private static SourceCommit Unread(string problem)
            => new SourceCommit(string.Empty, string.Empty, false, problem, Array.Empty<string>(), true, false);

        /// <summary>
        /// The text of a file in the commit at HEAD, or null with the reason in <paramref name="problem"/>.
        /// </summary>
        /// <param name="folder">A folder of the repository.</param>
        /// <param name="path">The path of the file from the root of the repository, with forward slashes.</param>
        /// <param name="problem">Why Git gave no text, in fixed text with no path of this PC.</param>
        public static string? ReadAtHead(string folder, string path, out string problem)
            => RunGit(folder, $"show \"HEAD:{path}\"", out problem);

        // Resolve Git's possibly relative git-path result against its working folder, not Unity's current directory.
        // Any path or read error leaves the state unknown so a console traceability check refuses it.
        private static bool HasInfoExcludeEntries(string folder, out bool read)
        {
            read = false;
            string? excludePath = RunGit(folder, "rev-parse --git-path info/exclude", out _)?.Trim();
            if (excludePath is null)
            {
                return true;
            }

            try
            {
                string absoluteFolder = Path.GetFullPath(folder);
                string absolutePath = Path.IsPathRooted(excludePath)
                    ? Path.GetFullPath(excludePath)
                    : Path.GetFullPath(Path.Combine(absoluteFolder, excludePath));
                foreach (string line in File.ReadAllLines(absolutePath))
                {
                    if (line.Length > 0 && line[0] != '#')
                    {
                        read = true;
                        return true;
                    }
                }

                read = true;
                return false;
            }
            catch (FileNotFoundException)
            {
                read = true;
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                read = true;
                return false;
            }
            catch (Exception failure) when (failure is IOException
                || failure is UnauthorizedAccessException
                || failure is SecurityException
                || failure is ArgumentException
                || failure is NotSupportedException)
            {
                return true;
            }
        }

        // The path of each entry of "git status --porcelain -z". Git writes the paths from the root of
        // the repository in that format, whatever the working folder is. An entry of a rename or a copy,
        // R or C in its status, is followed by the entry of the earlier path, which has no status.
        private static string[] PathsOf(string porcelain)
        {
            var paths = new List<string>();
            bool earlierPathNext = false;

            foreach (string entry in porcelain.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (earlierPathNext)
                {
                    paths.Add(entry);
                    earlierPathNext = false;
                }
                else if (entry.Length > PorcelainStatusLength)
                {
                    paths.Add(entry.Substring(PorcelainStatusLength));
                    earlierPathNext = entry.IndexOfAny(new[] { 'R', 'C' }, 0, 2) >= 0;
                }
            }

            return paths.ToArray();
        }

        // The output of Git, or null with the reason in problem.
        private static string? RunGit(string folder, string arguments, out string problem)
        {
            problem = string.Empty;
            var start = new ProcessStartInfo("git", "-c core.excludesFile= " + arguments)
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            foreach (string name in start.EnvironmentVariables.Keys
                .Cast<string>()
                .Where(name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase))
                .ToArray())
            {
                start.EnvironmentVariables.Remove(name);
            }

            start.EnvironmentVariables["GIT_CONFIG_NOSYSTEM"] = "1";
            start.EnvironmentVariables["GIT_CONFIG_GLOBAL"] = "NUL";

            try
            {
                using (Process process =
                    Process.Start(start) ?? throw new InvalidOperationException("Git did not start."))
                {
                    Task<string> output = process.StandardOutput.ReadToEndAsync();

                    // Git's error text can name the user's own folder, so the problem gets only the exit code.
                    // Reading the text still empties the pipe, so a long error text cannot block Git.
                    _ = process.StandardError.ReadToEndAsync();

                    if (!process.WaitForExit(TimeoutMilliseconds))
                    {
                        process.Kill();
                        problem = $"\"git {arguments}\" did not end within {TimeoutMilliseconds / 1000} seconds.";
                        return null;
                    }

                    if (process.ExitCode != 0)
                    {
                        problem = $"\"git {arguments}\" failed with exit code {process.ExitCode}.";
                        return null;
                    }

                    return output.Result;
                }
            }
            catch (Exception failure) when (failure is Win32Exception || failure is InvalidOperationException)
            {
                problem = $"Git could not run ({failure.GetType().Name}).";
                return null;
            }
        }
    }
}
