// The output folder of a NetRumble player build, from the command line: new or empty, and outside the Assets folder.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The output folder that the command line of a build method names, after its
    /// checks.
    /// </summary>
    /// <remarks>
    /// The folder must be new or empty, so that no file of an earlier build stays next to the new
    /// player, and no file of an earlier build can reach a package. It must be outside the
    /// project's Assets folder, because Unity imports everything there. The messages name only the
    /// last part of the folder's path, because a full path can hold the name of the user's own
    /// folder.
    /// </remarks>
    internal sealed class BuildOutputFolder
    {
        private BuildOutputFolder(string folder)
        {
            Folder = folder;
            Name = Path.GetFileName(folder);
        }

        /// <summary>The full path of the output folder.</summary>
        public string Folder { get; }

        /// <summary>The last part of the folder's path, for the log.</summary>
        public string Name { get; }

        /// <summary>
        /// Finds the output folder that <paramref name="option"/> names on the command line, and
        /// checks it.
        /// </summary>
        /// <param name="commandLine">The arguments of the Editor.</param>
        /// <param name="option">The option that names the folder.</param>
        /// <param name="assetsFolder">The project's Assets folder.</param>
        /// <param name="problems">Gets a problem when the folder is missing or unusable.</param>
        /// <returns>The output folder, or null after a problem.</returns>
        public static BuildOutputFolder? FromCommandLine(
            IReadOnlyList<string> commandLine,
            string option,
            string assetsFolder,
            ICollection<string> problems)
        {
            var positions = new List<int>();

            for (int i = 0; i < commandLine.Count; i++)
            {
                if (string.Equals(commandLine[i], option, StringComparison.OrdinalIgnoreCase))
                {
                    positions.Add(i);
                }
            }

            if (positions.Count != 1)
            {
                problems.Add(positions.Count == 0
                    ? $"The command line names no output folder. Add {option} and a new or empty folder."
                    : $"The command line has {option} {positions.Count} times. Name one output folder.");
                return null;
            }

            int valueAt = positions[0] + 1;

            if (valueAt >= commandLine.Count || commandLine[valueAt].StartsWith("-", StringComparison.Ordinal))
            {
                problems.Add($"The command line has no folder after {option}.");
                return null;
            }

            return Check(commandLine[valueAt], assetsFolder, problems);
        }

        private static BuildOutputFolder? Check(string value, string assetsFolder, ICollection<string> problems)
        {
            string folder;

            try
            {
                folder = Path.GetFullPath(value);
            }
            catch (Exception failure) when (failure is ArgumentException
                || failure is NotSupportedException
                || failure is PathTooLongException)
            {
                problems.Add($"The output folder is not a valid path ({failure.GetType().Name}).");
                return null;
            }

            if (string.Equals(folder, Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("The output folder is the root of a drive. Choose a folder.");
                return null;
            }

            folder = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var output = new BuildOutputFolder(folder);

            if (IsInside(folder, Path.GetFullPath(assetsFolder)))
            {
                problems.Add(
                    $"The output folder {output.Name} is inside the project's Assets folder, which Unity imports. Choose a folder outside it.");
                return null;
            }

            if (File.Exists(folder))
            {
                problems.Add($"The output folder {output.Name} is a file.");
                return null;
            }

            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            {
                problems.Add(
                    $"The output folder {output.Name} is not empty. A build needs a new or empty folder, so that no file of an earlier build stays next to the new player or reaches a package.");
                return null;
            }

            return output;
        }

        private static bool IsInside(string folder, string parent)
        {
            string trimmed = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            // Windows paths ignore case.
            return string.Equals(folder, trimmed, StringComparison.OrdinalIgnoreCase)
                || folder.StartsWith(trimmed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
    }
}
