// The Editor settings of NetRumble's Windows GDK player, read once, with the rules that every player build keeps.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using Unity.Microsoft.GDK.Tools;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Compilation;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The settings of NetRumble's Windows GDK player, read once from the Editor, and
    /// the rules that the development build and the release build both keep.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every player of NetRumble is a player for Windows x64 with "Build for Microsoft GDK" on,
    /// and every assembly of the player compiles with the define of the GDK. The rules accept
    /// both scripting backends: the release build builds with IL2CPP itself. Unity's GDK
    /// tools make no package and install none: the package tool makes the package of a release
    /// build itself.
    /// </para>
    /// <para>
    /// The rules read only the values that <see cref="Read"/> took, and they change nothing. The
    /// release build adds its own rules in <see cref="ReleaseSettings"/>. The console builds read
    /// the console's settings with the reads and the rule of the GDK define here
    /// (<see cref="ConsolePlayerSettings"/>).
    /// </para>
    /// </remarks>
    internal sealed class GdkPlayerSettings : IPlayerCodeSettings
    {
        /// <summary>
        /// The define that "Build for Microsoft GDK" adds. Without it, NetRumble's XBOX code compiles without the GDK.
        /// </summary>
        internal const string GdkDefine = "MICROSOFT_GDK_SUPPORT";

        // The Windows build setting that makes a Visual Studio solution in place of a player.
        private const string CreateSolutionSetting = "CreateSolution";

        // A few names show where the define is missing, and the message stays one line.
        private const int AssemblyNamesShown = 3;

        private string[] _defines = Array.Empty<string>();
        private string[] _scenes = Array.Empty<string>();
        private KeyValuePair<string, string[]>[] _playerAssemblies = Array.Empty<KeyValuePair<string, string[]>>();

        private GdkPlayerSettings()
        {
        }

        /// <summary>The active GDK settings for Windows, or null when "Build for Microsoft GDK" is off.</summary>
        public GdkSettingsAsset.PlatformGdkSettings? Gdk { get; private set; }

        /// <summary>The name of the player in a message.</summary>
        public string PlayerName => "Windows player";

        /// <summary>The file name of the executable: the product name with ".exe".</summary>
        public string ExecutableName { get; private set; } = string.Empty;

        /// <summary>The C++ configuration of IL2CPP for the Windows player.</summary>
        public Il2CppCompilerConfiguration Il2CppConfiguration { get; private set; }

        /// <summary>The shell visuals mode of the active GDK settings, or Disabled without them.</summary>
        public GdkSettingsAsset.ShellVisualsMode ShellVisualsMode
            => Gdk?.shellVisualsMode ?? GdkSettingsAsset.ShellVisualsMode.Disabled;

        private BuildTarget ActiveTarget { get; set; }

        private string ProductName { get; set; } = string.Empty;

        private string? BuildProfileName { get; set; }

        private bool CreatesSolution { get; set; }

        /// <summary>Reads the settings from the Editor.</summary>
        public static GdkPlayerSettings Read()
        {
            NamedBuildTarget standalone = NamedBuildTarget.Standalone;
            BuildProfile? profile = BuildProfile.GetActiveBuildProfile();

            // Unity reads "Create Visual Studio Solution" under the name of the Windows x64 target,
            // and Unity's GDK tools read it under the name of the Standalone group. Either one makes a solution.
            string targetName = BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneWindows64);
            bool createsSolution = IsOn(EditorUserBuildSettings.GetPlatformSettings(targetName, CreateSolutionSetting))
                || IsOn(
                    EditorUserBuildSettings.GetPlatformSettings(
                        BuildTargetGroup.Standalone.ToString(),
                        CreateSolutionSetting));

            return new GdkPlayerSettings
            {
                Gdk = ConfigurationBuildCheck.GdkSettingsOf(BuildTarget.StandaloneWindows64),
                ActiveTarget = EditorUserBuildSettings.activeBuildTarget,
                Il2CppConfiguration = PlayerSettings.GetIl2CppCompilerConfiguration(standalone),
                ProductName = PlayerSettings.productName ?? string.Empty,
                ExecutableName = (PlayerSettings.productName ?? string.Empty) + ".exe",
                BuildProfileName = profile == null ? null : profile.name,
                CreatesSolution = createsSolution,
                _defines = SplitDefines(PlayerSettings.GetScriptingDefineSymbols(standalone)),
                _scenes = EnabledScenes(),
                _playerAssemblies = PlayerAssemblies(),
            };
        }

        /// <summary>A copy of the paths of the enabled scenes of the build list, for the options of a build.</summary>
        public string[] SceneArray() => (string[])_scenes.Clone();

        /// <summary>True when the scripting defines of the Windows player hold <paramref name="define"/>.</summary>
        public bool HasDefine(string define) => Array.IndexOf(_defines, define) >= 0;

        /// <summary>Adds a problem for each rule of a NetRumble player that the settings break.</summary>
        public void Check(ICollection<string> problems)
        {
            if (Gdk is null)
            {
                problems.Add(
                    "\"Build for Microsoft GDK\" is off for Windows in the active GDK settings. "
                        + "NetRumble's players are GDK players.");
            }
            else if (Gdk.createPackage || Gdk.sideloadPackage)
            {
                problems.Add(
                    "The active GDK settings let Unity's GDK tools make a package or install it on this PC. "
                        + "NetRumble's build methods build the player only, and the package tool makes the package, "
                        + "so turn both off.");
            }

            if (ActiveTarget != BuildTarget.StandaloneWindows64)
            {
                problems.Add(
                    $"The active build target is {ActiveTarget}. Start the Editor with -buildTarget Win64, so that the defines of the Windows player apply.");
            }

            CheckGdkDefine(PlayerName, HasDefine(GdkDefine), _playerAssemblies, problems);
            CheckExecutableName(problems);

            if (BuildProfileName != null)
            {
                problems.Add(
                    $"The build profile \"{BuildProfileName}\" is active. NetRumble's build methods use the settings of the Windows platform, so make that platform active.");
            }

            if (CreatesSolution)
            {
                problems.Add(
                    "\"Create Visual Studio Solution\" is on for Windows. "
                        + "NetRumble's build methods make a player, not a solution.");
            }

            if (_scenes.Length == 0)
            {
                problems.Add("The build list has no enabled scene.");
            }
        }

        /// <summary>
        /// Adds a problem when the scripting defines of the player lack the GDK define, and when an
        /// assembly of the player compiles without it. Each assembly of a GDK player needs it.
        /// </summary>
        /// <param name="player">The name of the player in the message, such as "Windows player".</param>
        /// <param name="hasDefine">True when the scripting defines of the player hold the GDK define.</param>
        /// <param name="playerAssemblies">The compile defines of each assembly of the player.</param>
        /// <param name="problems">Gets the problems.</param>
        internal static void CheckGdkDefine(
            string player,
            bool hasDefine,
            IReadOnlyList<KeyValuePair<string, string[]>> playerAssemblies,
            ICollection<string> problems)
        {
            if (!hasDefine)
            {
                problems.Add(
                    $"The scripting defines of the {player} have no {GdkDefine}, so the XBOX code would compile without the GDK. \"Build for Microsoft GDK\" adds it.");
            }

            var without = new List<string>();

            foreach (KeyValuePair<string, string[]> assembly in playerAssemblies)
            {
                if (Array.IndexOf(assembly.Value, GdkDefine) < 0)
                {
                    without.Add(assembly.Key);
                }
            }

            if (without.Count > 0)
            {
                string shown = string.Join(", ", without.GetRange(0, Math.Min(AssemblyNamesShown, without.Count)));
                string count = without.Count == 1
                    ? "1 player assembly compiles"
                    : $"{without.Count} player assemblies compile";
                problems.Add($"{count} without {GdkDefine}, such as {shown}. Each assembly of a GDK player needs it.");
            }
        }

        private void CheckExecutableName(ICollection<string> problems)
        {
            if (ProductName.Trim().Length == 0 || ProductName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                problems.Add(
                    $"The product name \"{ProductName}\" cannot name the executable. Unity names the executable and its data folder after it.");
            }
        }

        private static bool IsOn(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

        /// <summary>The items of a list of scripting defines, without empty items and the spaces around them.</summary>
        internal static string[] SplitDefines(string? defines)
        {
            var items = new List<string>();

            foreach (string item in (defines ?? string.Empty)
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = item.Trim();

                if (trimmed.Length > 0)
                {
                    items.Add(trimmed);
                }
            }

            return items.ToArray();
        }

        /// <summary>The paths of the enabled scenes of the build list.</summary>
        internal static string[] EnabledScenes()
        {
            var scenes = new List<string>();

            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled && !string.IsNullOrEmpty(scene.path))
                {
                    scenes.Add(scene.path);
                }
            }

            return scenes.ToArray();
        }

        /// <summary>The compile defines of each assembly that a player of the active build target holds.</summary>
        internal static KeyValuePair<string, string[]>[] PlayerAssemblies()
        {
            var assemblies = new List<KeyValuePair<string, string[]>>();

            foreach (UnityEditor.Compilation.Assembly assembly in CompilationPipeline.GetAssemblies(
                AssembliesType.Player))
            {
                assemblies.Add(
                    new KeyValuePair<string, string[]>(assembly.name, assembly.defines ?? Array.Empty<string>()));
            }

            return assemblies.ToArray();
        }
    }
}
