// The rules that make a NetRumble player a release player, over the settings of the Windows GDK player.
#nullable enable

using System.Collections.Generic;
using Unity.Microsoft.GDK.Tools;
using UnityEditor;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The settings that decide whether a build of NetRumble is a release player,
    /// read once from the Editor, and the rules of a release build.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A release player is a player of NetRumble, with the rules that every player build keeps
    /// (<see cref="GdkPlayerSettings"/>). It has no development option, no project define that
    /// turns on development code, and no Debug configuration of IL2CPP. The development
    /// assemblies and the development code of NetRumble and the PlayFab adapter compile when UNITY_EDITOR
    /// or DEVELOPMENT_BUILD is defined, so a project define with one of those names would put them
    /// into a release player.
    /// </para>
    /// <para>
    /// The rules read only the values that <see cref="Read"/> took, and they change nothing.
    /// </para>
    /// </remarks>
    internal sealed class ReleaseSettings
    {
        /// <summary>The Windows build setting that copies the PDB files next to the player.</summary>
        public const string CopyPdbFilesSetting = "CopyPDBFiles";

        // The build options of development players, of player connections and of tests.
        private const BuildOptions DevelopmentOptions =
            BuildOptions.Development | BuildOptions.AllowDebugging | BuildOptions.ConnectWithProfiler
            | BuildOptions.EnableDeepProfilingSupport | BuildOptions.ConnectToHost
            | BuildOptions.WaitForPlayerConnection | BuildOptions.BuildScriptsOnly | BuildOptions.AutoRunPlayer
            | BuildOptions.IncludeTestAssemblies | BuildOptions.EnableCodeCoverage;

        // The project defines that turn on development, debug or test code in a player.
        private static readonly string[] DevelopmentDefines =
            { "DEVELOPMENT_BUILD", "UNITY_EDITOR", "DEBUG", "UNITY_INCLUDE_TESTS" };

        private readonly GdkPlayerSettings _player;

        private ReleaseSettings(GdkPlayerSettings player)
        {
            _player = player;
        }

        /// <summary>The active GDK settings for Windows, or null when "Build for Microsoft GDK" is off.</summary>
        public GdkSettingsAsset.PlatformGdkSettings? Gdk => _player.Gdk;

        /// <summary>The file name of the executable: the product name with ".exe".</summary>
        public string ExecutableName => _player.ExecutableName;

        /// <summary>The scripting backend of a release player. The release build sets it for its own build.</summary>
        public const ScriptingImplementation Backend = ScriptingImplementation.IL2CPP;

        /// <summary>The C++ configuration of IL2CPP for the Windows player.</summary>
        public Il2CppCompilerConfiguration Il2CppConfiguration => _player.Il2CppConfiguration;

        /// <summary>The shell visuals mode of the active GDK settings, or Disabled without them.</summary>
        public GdkSettingsAsset.ShellVisualsMode ShellVisualsMode => _player.ShellVisualsMode;

        /// <summary>Reads the settings from the Editor.</summary>
        public static ReleaseSettings Read() => new ReleaseSettings(GdkPlayerSettings.Read());

        /// <summary>A copy of the paths of the enabled scenes of the build list, for the options of a build.</summary>
        public string[] SceneArray() => _player.SceneArray();

        /// <summary>
        /// Adds a problem for each rule of a release build that the settings or <paramref name="options"/> break.
        /// </summary>
        public void Check(BuildOptions options, ICollection<string> problems)
        {
            _player.Check(problems);
            CheckReleaseRules(_player, options, problems);
        }

        /// <summary>
        /// Adds a problem for each rule of a release player that <paramref name="player"/> or
        /// <paramref name="options"/> break: no Debug configuration of IL2CPP, no define that turns on
        /// development code, and no development option. The console release build keeps them too.
        /// </summary>
        internal static void CheckReleaseRules(
            IPlayerCodeSettings player,
            BuildOptions options,
            ICollection<string> problems)
        {
            if (player.Il2CppConfiguration == Il2CppCompilerConfiguration.Debug)
            {
                problems.Add("The C++ configuration of IL2CPP is Debug. A release player uses Release or Master.");
            }

            foreach (string define in DevelopmentDefines)
            {
                if (player.HasDefine(define))
                {
                    problems.Add(
                        $"The scripting defines of the {player.PlayerName} hold {define}, which turns on development code. Remove it from the Player settings.");
                }
            }

            BuildOptions development = options & DevelopmentOptions;

            if (development != 0)
            {
                problems.Add(
                    $"The build options hold {development}. A release build has no development, debugging, profiling, player connection or test option.");
            }
        }
    }
}
