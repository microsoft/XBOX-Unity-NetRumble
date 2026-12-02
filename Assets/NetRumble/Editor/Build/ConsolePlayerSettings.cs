// The Editor settings of a NetRumble console player, read once, with the rules that every console build keeps.
#nullable enable

using System;
using System.Collections.Generic;
using Unity.Microsoft.GDK.Tools;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The settings of a NetRumble console player, read once from the Editor, and the
    /// rules that the console development build and the console release build both keep.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A console player is an IL2CPP player for one XBOX console (<see cref="ConsoleTarget"/>),
    /// with "Build for Microsoft GDK" on for that console, and every assembly of the player
    /// compiles with the define of the GDK, as for a Windows player
    /// (<see cref="GdkPlayerSettings"/>). Unity's GDK tools support a console only with Microsoft
    /// GDK Tools for XBOX, and the GDK settings need a console entry.
    /// Until both exist, the rule of the GDK settings refuses each console build.
    /// </para>
    /// <para>
    /// The rules read only the values that <see cref="Read"/> took, and they change nothing. Only
    /// an Editor with the console's target active has the settings of Unity's console module
    /// (<see cref="ConsoleModule"/>). Their rule is in <see cref="CheckConsoleModuleSettings"/>:
    /// the Deploy Method. The Build Type needs no rule, because the build sets the Build Type of
    /// its kind for itself (<see cref="ConsoleModuleBuildType"/>).
    /// </para>
    /// <para>
    /// A console release player has one rule more than a Windows one
    /// (<see cref="CheckReleaseEditorSettings"/>): Microsoft GDK Tools for XBOX opens the debug
    /// ports of a development player in the console's MicrosoftGame.config when one of the
    /// Editor's own development build settings is on, whatever the options of the build say.
    /// </para>
    /// </remarks>
    internal sealed class ConsolePlayerSettings : IPlayerCodeSettings
    {
        private string[] _defines = Array.Empty<string>();
        private string[] _scenes = Array.Empty<string>();
        private string[] _editorDevelopmentSettings = Array.Empty<string>();
        private KeyValuePair<string, string[]>[] _playerAssemblies = Array.Empty<KeyValuePair<string, string[]>>();
        private bool _hasModuleSettings;
        private string? _packageDeployMethod;

        private ConsolePlayerSettings(ConsoleTarget console, ConsoleBuildType buildType)
        {
            Target = console;
            BuildType = buildType;
        }

        /// <summary>The console of the player.</summary>
        public ConsoleTarget Target { get; }

        /// <summary>The Build Type that the build sets in the build settings of Unity's console module.</summary>
        public ConsoleBuildType BuildType { get; }

        /// <summary>
        /// The active GDK settings for the console, or null when "Build for
        /// Microsoft GDK" is off for it or Unity's GDK tools support no console.
        /// </summary>
        public GdkSettingsAsset.PlatformGdkSettings? Gdk { get; private set; }

        /// <summary>The name of the player in a message, such as "XBOX Series X|S player".</summary>
        public string PlayerName => Target.PlayerName;

        /// <summary>The file name of the executable: the product name with ".exe", as for the Windows player.</summary>
        public string ExecutableName { get; private set; } = string.Empty;

        /// <summary>The scripting backend of the console's player.</summary>
        public ScriptingImplementation Backend { get; private set; }

        /// <summary>The C++ configuration of IL2CPP for the console's player.</summary>
        public Il2CppCompilerConfiguration Il2CppConfiguration { get; private set; }

        /// <summary>The shell visuals mode of the console's GDK settings, or Disabled without them.</summary>
        public GdkSettingsAsset.ShellVisualsMode ShellVisualsMode
            => Gdk?.shellVisualsMode ?? GdkSettingsAsset.ShellVisualsMode.Disabled;

        private BuildTarget ActiveTarget { get; set; }

        private string? BuildProfileName { get; set; }

        /// <summary>
        /// Reads the settings of the console that the command line names, and adds each problem of a
        /// console player: of the command line, of the settings, and of the XBOX and PlayFab settings.
        /// </summary>
        /// <param name="commandLine">The arguments of the Editor.</param>
        /// <param name="buildType">The Build Type that the build sets
        /// in the build settings of Unity's console module.</param>
        /// <param name="problems">Gets each problem.</param>
        /// <returns>The settings, or null when the command line names no console.</returns>
        public static ConsolePlayerSettings? FromCommandLine(
            IReadOnlyList<string> commandLine,
            ConsoleBuildType buildType,
            ICollection<string> problems)
        {
            ConsoleTarget? console = ConsoleTarget.FromCommandLine(commandLine, problems);

            if (console is null)
            {
                return null;
            }

            ConsolePlayerSettings settings = Read(console, buildType);
            settings.Check(problems);

            if (settings.Gdk != null)
            {
                foreach (string problem in ConfigurationBuildCheck.ProblemsOf(settings.Gdk))
                {
                    problems.Add(problem);
                }
            }

            return settings;
        }

        /// <summary>
        /// Reads the settings of <paramref name="console"/> from the Editor.
        /// Read them only when this Editor has the console's module.
        /// </summary>
        public static ConsolePlayerSettings Read(ConsoleTarget console, ConsoleBuildType buildType)
        {
            NamedBuildTarget named = NamedBuildTarget.FromBuildTargetGroup(console.BuildTargetGroup);
            BuildProfile? profile = BuildProfile.GetActiveBuildProfile();

            var settings = new ConsolePlayerSettings(console, buildType)
            {
                Gdk = ConfigurationBuildCheck.GdkSettingsOf(console.BuildTarget),
                ActiveTarget = EditorUserBuildSettings.activeBuildTarget,
                Backend = PlayerSettings.GetScriptingBackend(named),
                Il2CppConfiguration = PlayerSettings.GetIl2CppCompilerConfiguration(named),
                ExecutableName = (PlayerSettings.productName ?? string.Empty) + ".exe",
                BuildProfileName = profile == null ? null : profile.name,
                _defines = GdkPlayerSettings.SplitDefines(PlayerSettings.GetScriptingDefineSymbols(named)),
                _scenes = GdkPlayerSettings.EnabledScenes(),
                _playerAssemblies = GdkPlayerSettings.PlayerAssemblies(),
                _editorDevelopmentSettings = EditorDevelopmentSettings(),
            };

            // The registered settings are of the console whose target is active, so they count only for that console.
            IConsoleModuleSettings? module = settings.ActiveTarget == console.BuildTarget
                ? ConsoleModule.Settings
                : null;
            settings._hasModuleSettings = module is not null;
            settings._packageDeployMethod = module is { DeployMakesPackage: true } ? module.DeployMethod : null;
            return settings;
        }

        /// <summary>A copy of the paths of the enabled scenes of the build list, for the options of a build.</summary>
        public string[] SceneArray() => (string[])_scenes.Clone();

        /// <summary>True when the scripting defines of the console's player hold <paramref name="define"/>.</summary>
        public bool HasDefine(string define) => Array.IndexOf(_defines, define) >= 0;

        /// <summary>Adds a problem for each rule of a NetRumble console player that the settings break.</summary>
        public void Check(ICollection<string> problems)
        {
            if (Gdk is null)
            {
                problems.Add(
                    $"\"Build for Microsoft GDK\" is off for {Target.DisplayName} in the active GDK settings, or Unity's GDK tools support no console in this project. A console build needs Microsoft GDK Tools for XBOX and a console entry in the GDK settings.");
            }
            else if (Gdk.createPackage || Gdk.sideloadPackage)
            {
                problems.Add(
                    $"The active GDK settings for {Target.DisplayName} let Unity's GDK tools make a package or install it. NetRumble's console build methods build the player only, so turn both off.");
            }

            if (ActiveTarget != Target.BuildTarget)
            {
                problems.Add(
                    $"The active build target is {ActiveTarget}. Start the Editor with -buildTarget {Target.CommandLineTarget}, so that the defines of the {PlayerName} apply.");
            }

            if (Backend != ScriptingImplementation.IL2CPP)
            {
                problems.Add(
                    $"The scripting backend of the {PlayerName} is {Backend}. NetRumble's players use IL2CPP.");
            }

            GdkPlayerSettings.CheckGdkDefine(
                PlayerName,
                HasDefine(GdkPlayerSettings.GdkDefine),
                _playerAssemblies,
                problems);

            if (BuildProfileName != null)
            {
                problems.Add(
                    $"The build profile \"{BuildProfileName}\" is active. NetRumble's build methods use the settings of the {Target.DisplayName} platform, so make that platform active.");
            }

            if (_scenes.Length == 0)
            {
                problems.Add("The build list has no enabled scene.");
            }

            CheckConsoleModuleSettings(problems);
        }

        /// <summary>
        /// Adds a problem when one of the Editor's own development build settings is on. A console
        /// release player keeps this rule beside the rules of every release player
        /// (<see cref="ReleaseSettings.CheckReleaseRules"/>).
        /// </summary>
        public void CheckReleaseEditorSettings(ICollection<string> problems)
        {
            if (_editorDevelopmentSettings.Length > 0)
            {
                problems.Add(
                    $"The Editor's build settings have {string.Join(", ", _editorDevelopmentSettings)} on. Microsoft GDK Tools for XBOX then opens the debug ports of a development player in the console's MicrosoftGame.config, whatever the options of the build say, so turn them off for a release build.");
            }
        }

        // The Editor's own development build settings that are on: the settings that make Microsoft GDK Tools
        // for XBOX add the debug ports to the console's MicrosoftGame.config (XboxPlatformBuilder.CreateManifest
        // in com.unity.microsoft.gdk.tools.xbox 1.0.6). The names are the properties of EditorUserBuildSettings.
        private static string[] EditorDevelopmentSettings()
        {
            var on = new List<string>();
            AddWhenOn(on, EditorUserBuildSettings.development, nameof(EditorUserBuildSettings.development));
            AddWhenOn(on, EditorUserBuildSettings.allowDebugging, nameof(EditorUserBuildSettings.allowDebugging));
            AddWhenOn(on, EditorUserBuildSettings.connectProfiler, nameof(EditorUserBuildSettings.connectProfiler));
            AddWhenOn(
                on,
                EditorUserBuildSettings.waitForPlayerConnection,
                nameof(EditorUserBuildSettings.waitForPlayerConnection));
            AddWhenOn(
                on,
                EditorUserBuildSettings.waitForManagedDebugger,
                nameof(EditorUserBuildSettings.waitForManagedDebugger));
            return on.ToArray();
        }

        private static void AddWhenOn(ICollection<string> names, bool on, string name)
        {
            if (on)
            {
                names.Add(name);
            }
        }

        // The setting that only Unity's console module gives, in its build settings of the console. NetRumble's console
        // build methods build the player only, so the module must make no package after the build. With another target
        // active, the rule of the active build target refuses the build.
        private void CheckConsoleModuleSettings(ICollection<string> problems)
        {
            if (ActiveTarget != Target.BuildTarget)
            {
                return;
            }

            if (!_hasModuleSettings)
            {
                problems.Add(
                    $"This Editor has no build settings of Unity's console module for {Target.DisplayName}, so the build cannot set its Build Type. The console Editor assembly of {Target.DisplayName} did not compile (docs/platform-defines.md).");
            }
            else if (_packageDeployMethod is not null)
            {
                problems.Add(
                    $"The Deploy Method of the {Target.DisplayName} build settings is {_packageDeployMethod}, so Unity's console module makes a package after the build. NetRumble's console build methods build the player only, so set it to Push.");
            }
        }
    }
}
