// The values of the game configuration that the game uses at run time: its title ID, its SCID and its sandboxes.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using NetRumble.Platform;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The values of the game configuration that NetRumble checks and uses: the title ID, the
    /// SCID and the sandboxes of the title.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game configuration is the one source of these values. Unity's GDK tools keep it as an
    /// asset, and a GDK build writes it next to the game as MicrosoftGame.config. The SCID and
    /// the sandboxes are extended attributes, named Scid and SandboxIds, because the
    /// configuration has no elements for them. SandboxIds holds a list, with commas between the
    /// sandboxes. <see cref="GameConfigFile"/> reads the file, with the same rules as the build
    /// check.
    /// </para>
    /// <para>
    /// In the Editor, the Gaming Runtime reads the game configuration that the GDK tools give to
    /// Play Mode, and in a player MicrosoftGame.config in the game's folder: <see cref="FindFile"/>
    /// finds that file. A console player also looks beside its executable and in its working
    /// folder (<see cref="TryFind"/>), because the layout of a console player is not known yet.
    /// </para>
    /// </remarks>
    internal sealed class GameConfig
    {
        /// <summary>The name of the game configuration in the folder of a player.</summary>
        public const string FileName = "MicrosoftGame.config";

#if UNITY_EDITOR
        // Unity's GDK tools store the path of the active game configuration under this key when Play Mode starts,
        // and Unity's start of the Gaming Runtime reads it. The tools store nothing when the active GDK settings
        // name no game configuration for the active build target, and they delete the key when the Editor is back
        // in Edit Mode.
        private const string PlayModePathKey = "PlaymodeMgcPath";
#endif

        private readonly string[] _sandboxes;

        private GameConfig(uint titleId, string? scid, string[] sandboxes)
        {
            TitleId = titleId;
            Scid = scid;
            _sandboxes = sandboxes;
        }

        /// <summary>The XBOX title ID.</summary>
        public uint TitleId { get; }

        /// <summary>
        /// The service configuration ID (SCID), which the XBOX saves and XBOX services need. Null
        /// when the configuration names none.
        /// </summary>
        public string? Scid { get; }

        /// <summary>The first sandbox of the title. A message to the player names this one.</summary>
        public string FirstSandbox => _sandboxes[0];

        /// <summary>
        /// The path of the game configuration that the Gaming Runtime of this game reads. Null in
        /// the Editor when the GDK tools give no game configuration to Play Mode.
        /// </summary>
        public static string? FindFile()
        {
#if UNITY_EDITOR
            string path = UnityEngine.PlayerPrefs.GetString(PlayModePathKey, string.Empty);
            return string.IsNullOrWhiteSpace(path) ? null : path;
#else
            // The data folder of a player is in the game's folder, beside the game's executable.
            return Path.Combine(Path.GetDirectoryName(UnityEngine.Application.dataPath) ?? string.Empty, FileName);
#endif
        }

        /// <summary>
        /// Reads the game configuration from the first of its places that holds the file: in the Editor, the game
        /// configuration that the GDK tools give to Play Mode; in a player, MicrosoftGame.config in the game's folder
        /// (<see cref="FindFile"/>); and in a console player then also beside the executable and in the working folder.
        /// </summary>
        /// <remarks>
        /// A place whose file is there but gives no values ends the search, because the game never mixes two files. A
        /// missing file or folder moves the search to the next place.
        /// </remarks>
        /// <param name="place">The place of the file that the game read, or None when no place holds the file.</param>
        /// <param name="config">The values, or null when no file gives them.</param>
        /// <param name="problem">Null, or why no file gives the values, for the log.
        /// With no file, the problem of the first place.</param>
        /// <returns>True when the file gives the title ID and at least one sandbox.</returns>
        public static bool TryFind(
            out GameConfigPlace place,
            [NotNullWhen(true)] out GameConfig? config,
            [NotNullWhen(false)] out string? problem)
        {
            string? firstProblem = null;

            foreach ((GameConfigPlace candidate, string filePath) in Places())
            {
                if (TryRead(filePath, out config, out problem, out bool missing))
                {
                    place = candidate;
                    return true;
                }

                if (!missing)
                {
                    place = candidate;
                    return false;
                }

                firstProblem ??= problem;
            }

            place = GameConfigPlace.None;
            config = null;
            problem = firstProblem ?? "Play Mode has no active game configuration.";
            return false;
        }

        /// <summary>
        /// True when <paramref name="sandbox"/> is one of the sandboxes of the title, letter for letter.
        /// </summary>
        public bool Lists(string sandbox) => Array.IndexOf(_sandboxes, sandbox) >= 0;

        // The places of the game configuration, in the order of the search.
        // The first one is the file of FindFile, the file that the Gaming Runtime of a PC player reads.
        private static IEnumerable<(GameConfigPlace Place, string FilePath)> Places()
        {
            string? path = FindFile();

            if (path is not null)
            {
#if UNITY_EDITOR
                yield return (GameConfigPlace.PlayMode, path);
#else
                yield return (GameConfigPlace.GameFolder, path);
#endif
            }

            if (!DevicePlatform.IsConsole)
            {
                yield break;
            }

            // Where a console player keeps MicrosoftGame.config is not known yet,
            // so a console player also looks beside its executable, where MonoGame NetRumble's
            // console build reads its configuration file and Godot NetRumble looks in a loose build,
            // and then in its working folder: a relative path names a file there.
            string executableFolder = AppContext.BaseDirectory;

            if (!string.IsNullOrEmpty(executableFolder))
            {
                yield return (GameConfigPlace.ExecutableFolder, Path.Combine(executableFolder, FileName));
            }

            yield return (GameConfigPlace.WorkingFolder, FileName);
        }

        // Reads the values of the game configuration in the file at path.
        // missing is true when the file or its folder is missing, so that the search can go on to the next place.
        private static bool TryRead(
            string path,
            [NotNullWhen(true)] out GameConfig? config,
            [NotNullWhen(false)] out string? problem,
            out bool missing)
        {
            config = null;

            if (!GameConfigFile.TryLoad(path, out var file, out problem, out missing))
            {
                return false;
            }

            if (!GameConfigFile.TryParseTitleId(file.TitleId, out uint titleId))
            {
                problem = "The game configuration has no TitleId of 8 hexadecimal digits.";
                return false;
            }

            string[] sandboxes = GameConfigFile.Sandboxes(file.SandboxIds);

            if (sandboxes.Length == 0)
            {
                problem =
                    "The game configuration names no sandbox: it has no extended attribute SandboxIds with a value.";
                return false;
            }

            string? scid = file.Scid?.Trim();
            config = new GameConfig(titleId, string.IsNullOrEmpty(scid) ? null : scid, sandboxes);
            return true;
        }
    }

    /// <summary>
    /// Where the game found its game configuration, for the start-up's outcome line.
    /// The place never comes with its path, because a path can hold the name of the user's own folder.
    /// </summary>
    public enum GameConfigPlace : byte
    {
        /// <summary>The title check read no game configuration, because the Gaming Runtime does not run.</summary>
        NotRead = 0,

        /// <summary>
        /// No place holds the file: Play Mode has no game configuration, or no place of the player has the file.
        /// </summary>
        None = 1,

        /// <summary>In the Editor: the game configuration that Unity's GDK tools give to Play Mode.</summary>
        PlayMode = 2,

        /// <summary>
        /// In a player: MicrosoftGame.config in the game's folder,
        /// the folder of the data folder. The only place of a PC player.
        /// </summary>
        GameFolder = 3,

        /// <summary>In a console player only: MicrosoftGame.config in the folder of the executable.</summary>
        ExecutableFolder = 4,

        /// <summary>In a console player only: MicrosoftGame.config in the working folder of the process.</summary>
        WorkingFolder = 5,
    }
}
