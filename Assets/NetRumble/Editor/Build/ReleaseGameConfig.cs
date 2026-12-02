// The game configuration of a release build, with the package-only rules: version, PC invite executable and visuals.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NetRumble.Adapters.Xbox;
using Unity.Microsoft.GDK.Tools;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The game configuration of a release build, with the rules that only a PC
    /// package needs. The build check of the XBOX and PlayFab settings checks the identifiers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The version of a PC package has four numbers from 0 to 65535, and its last number is 0.
    /// NetRumble writes each number without leading zeros, as 1.0.1.0.
    /// </para>
    /// <para>
    /// PC invites start the executable that MultiplayerProtocol names, so it must be the
    /// executable of the build.
    /// </para>
    /// <para>
    /// The shell visuals name image files, which the package holds next to the executable. The
    /// release build takes them from the folder of the game configuration, where Unity's GDK
    /// tools keep them, so each one must be a plain file name in that folder.
    /// </para>
    /// </remarks>
    internal sealed class ReleaseGameConfig
    {
        private const int VersionParts = 4;

        private readonly string[] _images;
        private readonly string _folder;

        private ReleaseGameConfig(GameConfigFile file, string folder, string[] images)
        {
            IdentityName = file.IdentityName ?? string.Empty;
            IdentityVersion = file.IdentityVersion ?? string.Empty;
            _folder = folder;
            _images = images;
        }

        /// <summary>The Name of Identity, the first part of the package's full name.</summary>
        public string IdentityName { get; }

        /// <summary>The Version of Identity: 1.0.N.0, where N counts the packages.</summary>
        public string IdentityVersion { get; }

        /// <summary>A copy of the file names of the shell visuals' images.</summary>
        public string[] ImageArray() => (string[])_images.Clone();

        /// <summary>
        /// Reads the game configuration at <paramref name="assetPath"/>, and checks the rules of a release build.
        /// </summary>
        /// <param name="assetPath">The project path of the game configuration.</param>
        /// <param name="executableName">The file name of the executable that the build makes.</param>
        /// <param name="problems">Gets a problem for each rule that the configuration breaks.</param>
        /// <returns>The configuration, or null when it breaks a rule.</returns>
        public static ReleaseGameConfig? Load(string assetPath, string executableName, ICollection<string> problems)
        {
            if (!GameConfigFile.TryLoad(assetPath, out GameConfigFile? file, out string? problem))
            {
                problems.Add(problem);
                return null;
            }

            int before = problems.Count;
            string folder = Path.GetDirectoryName(Path.GetFullPath(assetPath)) ?? string.Empty;
            CheckVersion(file.IdentityVersion, problems);
            CheckExecutable(file.MultiplayerProtocolExecutable, executableName, problems);
            string[] images = CheckImages(file.ShellVisualsImages(), folder, problems);
            return problems.Count == before ? new ReleaseGameConfig(file, folder, images) : null;
        }

        /// <summary>
        /// Copies each image of the shell visuals from the folder of
        /// the game configuration into <paramref name="playerFolder"/>.
        /// </summary>
        public void CopyImagesInto(string playerFolder)
        {
            foreach (string image in _images)
            {
                File.Copy(Path.Combine(_folder, image), Path.Combine(playerFolder, image), overwrite: true);
            }
        }

        /// <summary>The images of the shell visuals that <paramref name="playerFolder"/> does not hold.</summary>
        public IReadOnlyList<string> ImagesMissingFrom(string playerFolder)
        {
            var missing = new List<string>();

            foreach (string image in _images)
            {
                if (!File.Exists(Path.Combine(playerFolder, image)))
                {
                    missing.Add(image);
                }
            }

            return missing;
        }

        /// <summary>Copies shell visuals when Unity does not, then checks that every image is present.</summary>
        public void PlaceImagesInto(
            string playerFolder,
            GdkSettingsAsset.ShellVisualsMode mode,
            string location,
            ICollection<string> problems)
        {
            if (mode == GdkSettingsAsset.ShellVisualsMode.Disabled)
            {
                CopyImagesInto(playerFolder);
            }

            foreach (string missing in ImagesMissingFrom(playerFolder))
            {
                problems.Add($"The image {missing} of the shell visuals is not {location}.");
            }
        }

        private static void CheckVersion(string? version, ICollection<string> problems)
        {
            string[] parts = (version ?? string.Empty).Split('.');

            if (parts.Length != VersionParts || !Array.TrueForAll(parts, IsVersionNumber))
            {
                problems.Add(
                    $"Identity has the version \"{version}\". A package version has four numbers from 0 to 65535, such as 1.0.1.0.");
            }
            else if (parts[VersionParts - 1] != "0")
            {
                problems.Add(
                    $"Identity has the version \"{version}\". The last number of the version of a PC package is 0.");
            }
        }

        // A number from 0 to 65535, written without a sign, spaces or leading zeros.
        private static bool IsVersionNumber(string part)
            => ushort.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out ushort number)
            && part == number.ToString(CultureInfo.InvariantCulture);

        private static void CheckExecutable(
            string? protocolExecutable,
            string executableName,
            ICollection<string> problems)
        {
            string named = protocolExecutable?.Trim() ?? string.Empty;

            if (named.Length == 0)
            {
                problems.Add(
                    "DesktopRegistration has no MultiplayerProtocol with an Executable, so a PC invite cannot start "
                        + "the game.");
            }
            else if (!string.Equals(named, executableName, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(
                    $"MultiplayerProtocol names {named}, but the build makes {executableName}. A PC invite starts the file that MultiplayerProtocol names.");
            }
        }

        private static string[] CheckImages(
            IReadOnlyList<KeyValuePair<string, string>> images,
            string folder,
            ICollection<string> problems)
        {
            var names = new List<string>();

            if (images.Count == 0)
            {
                problems.Add("ShellVisuals names no image. A package needs the images of the shell visuals.");
            }

            foreach (KeyValuePair<string, string> image in images)
            {
                string name = image.Value.Trim();

                if (!IsPlainFileName(name))
                {
                    problems.Add(
                        $"ShellVisuals {image.Key} is \"{image.Value}\". The release build takes only the name of a file next to the game configuration.");
                }
                else if (!File.Exists(Path.Combine(folder, name)))
                {
                    problems.Add(
                        $"ShellVisuals {image.Key} names {name}, but the folder of the game configuration has no such file.");
                }
                else if (!names.Exists(known => string.Equals(known, name, StringComparison.OrdinalIgnoreCase)))
                {
                    names.Add(name);
                }
            }

            return names.ToArray();
        }

        private static bool IsPlainFileName(string name)
            => name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }
}
