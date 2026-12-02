// The output folder of a release build, and the places of the player and of the build manifest in it.
#nullable enable

using System.Collections.Generic;
using System.IO;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The output folder of a release build, and the places of the player and of the
    /// build manifest in it.
    /// </summary>
    /// <remarks>
    /// The player goes into the folder "player", and the build manifest next to that folder, so no
    /// package holds the manifest. <see cref="BuildOutputFolder"/> checks the folder.
    /// </remarks>
    internal sealed class ReleaseOutput
    {
        /// <summary>The folder of the player in the output folder.</summary>
        public const string PlayerFolderName = "player";

        /// <summary>The file name of the build manifest in the output folder.</summary>
        public const string ManifestFileName = "release-build.json";

        private readonly BuildOutputFolder _folder;

        private ReleaseOutput(BuildOutputFolder folder)
        {
            _folder = folder;
        }

        /// <summary>The full path of the output folder.</summary>
        public string Folder => _folder.Folder;

        /// <summary>The last part of the folder's path, for the log.</summary>
        public string Name => _folder.Name;

        /// <summary>The full path of the player's folder.</summary>
        public string PlayerFolder => Path.Combine(Folder, PlayerFolderName);

        /// <summary>The full path of the build manifest.</summary>
        public string ManifestPath => Path.Combine(Folder, ManifestFileName);

        /// <summary>
        /// Finds the output folder that <paramref name="option"/> names on the command line, and
        /// checks it.
        /// </summary>
        /// <param name="commandLine">The arguments of the Editor.</param>
        /// <param name="option">The option that names the folder.</param>
        /// <param name="assetsFolder">The project's Assets folder.</param>
        /// <param name="problems">Gets a problem when the folder is missing or unusable.</param>
        /// <returns>The output folder, or null after a problem.</returns>
        public static ReleaseOutput? FromCommandLine(
            IReadOnlyList<string> commandLine,
            string option,
            string assetsFolder,
            ICollection<string> problems)
        {
            BuildOutputFolder? folder = BuildOutputFolder.FromCommandLine(commandLine, option, assetsFolder, problems);
            return folder is null ? null : new ReleaseOutput(folder);
        }
    }
}
