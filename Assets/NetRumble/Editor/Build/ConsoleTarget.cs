// The XBOX consoles that NetRumble's console builds target, each with its Unity build target, group and build module.
#nullable enable

using System;
using System.Collections.Generic;
using UnityEditor;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. An XBOX console that a console build of NetRumble targets: its name on the
    /// command line, its Unity build target and group, and the Unity build module that builds for
    /// it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The console builds take the console from the option <see cref="Option"/>, as each build
    /// method takes its output folder from its own option. The names of the build targets and of
    /// the modules are Unity's own: <c>Editor\Unity.dll</c> of Unity 6000.3.25f1 pairs the module
    /// GameCoreScarlettSupport with the build target GameCoreXboxSeries, and the module
    /// GameCoreXboxOneSupport with GameCoreXboxOne.
    /// </para>
    /// <para>
    /// The parse of the command line and the text of a refusal read nothing from the Editor.
    /// Only <see cref="IsModuleInstalled"/> asks Unity.
    /// </para>
    /// </remarks>
    internal sealed class ConsoleTarget
    {
        /// <summary>The command-line option that names the console.</summary>
        public const string Option = "-netRumbleConsole";

        /// <summary>XBOX Series X|S.</summary>
        public static readonly ConsoleTarget XboxSeries = new ConsoleTarget(
            "XboxSeries",
            "XBOX Series X|S",
            BuildTarget.GameCoreXboxSeries,
            BuildTargetGroup.GameCoreXboxSeries,
            "GameCoreXboxSeries",
            "GameCoreScarlettSupport",
            "ProjectSettings/gdk_edition_GameCoreScarlett");

        /// <summary>XBOX One.</summary>
        public static readonly ConsoleTarget XboxOne = new ConsoleTarget(
            "XboxOne",
            "XBOX One",
            BuildTarget.GameCoreXboxOne,
            BuildTargetGroup.GameCoreXboxOne,
            "GameCoreXboxOne",
            "GameCoreXboxOneSupport",
            "ProjectSettings/gdk_edition_GameCoreXboxOne");

        private static readonly ConsoleTarget[] All = { XboxSeries, XboxOne };

        private ConsoleTarget(
            string name,
            string displayName,
            BuildTarget target,
            BuildTargetGroup group,
            string commandLineTarget,
            string moduleName,
            string editionOverrideFile)
        {
            Name = name;
            DisplayName = displayName;
            BuildTarget = target;
            BuildTargetGroup = group;
            CommandLineTarget = commandLineTarget;
            ModuleName = moduleName;
            EditionOverrideFile = editionOverrideFile;
        }

        /// <summary>The name of the console after <see cref="Option"/>, such as XboxSeries.</summary>
        public string Name { get; }

        /// <summary>The name of the console in a message, such as "XBOX Series X|S".</summary>
        public string DisplayName { get; }

        /// <summary>The name of the console's player in a message, such as "XBOX Series X|S player".</summary>
        public string PlayerName => DisplayName + " player";

        /// <summary>Unity's build target of the console.</summary>
        public BuildTarget BuildTarget { get; }

        /// <summary>Unity's build target group of the console.</summary>
        public BuildTargetGroup BuildTargetGroup { get; }

        /// <summary>The value of the Editor's option -buildTarget that makes the console's target active.</summary>
        public string CommandLineTarget { get; }

        /// <summary>Unity's build module of the console, the folder of its playback engine.</summary>
        public string ModuleName { get; }

        /// <summary>
        /// The file in which the console's module reads a GDK edition other than its own, from the project root.
        /// Enable-ConsoleOverlay.ps1 -GdkEdition writes it.
        /// </summary>
        public string EditionOverrideFile { get; }

        /// <summary>
        /// Finds the console that <see cref="Option"/> names on the command line.
        /// </summary>
        /// <param name="commandLine">The arguments of the Editor.</param>
        /// <param name="problems">Gets a problem when the option is missing, repeated, or names no console.</param>
        /// <returns>The console, or null after a problem.</returns>
        public static ConsoleTarget? FromCommandLine(IReadOnlyList<string> commandLine, ICollection<string> problems)
        {
            var positions = new List<int>();

            for (int i = 0; i < commandLine.Count; i++)
            {
                if (string.Equals(commandLine[i], Option, StringComparison.OrdinalIgnoreCase))
                {
                    positions.Add(i);
                }
            }

            if (positions.Count != 1)
            {
                problems.Add(positions.Count == 0
                    ? $"The command line names no console. Add {Option} and one of: {Names()}."
                    : $"The command line has {Option} {positions.Count} times. Name one console.");
                return null;
            }

            int valueAt = positions[0] + 1;

            if (valueAt < commandLine.Count)
            {
                foreach (ConsoleTarget console in All)
                {
                    if (string.Equals(commandLine[valueAt], console.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        return console;
                    }
                }
            }

            // The message never repeats the value, because a value of the command line can hold any text.
            problems.Add($"The value after {Option} names no console of NetRumble. Name one of: {Names()}.");
            return null;
        }

        /// <summary>
        /// The one line of a console build that this Editor cannot make, because Unity's build module of
        /// the console is not installed. It names the module.
        /// </summary>
        /// <param name="logName">The name of the build in the log,
        /// such as "NetRumble console development build".</param>
        public string MissingModuleLine(string logName)
            => $"{logName}: refused, because this Editor has no Unity build module for {DisplayName} ({ModuleName}, build target {CommandLineTarget}).";

        /// <summary>
        /// True when this Editor has Unity's build module of the console. Unity's GDK tools ask Unity in
        /// the same way (GdkSettingsProvider.IsBuildTargetSupported).
        /// </summary>
        public bool IsModuleInstalled() => BuildPipeline.IsBuildTargetSupported(BuildTargetGroup, BuildTarget);

        private static string Names()
        {
            var names = new string[All.Length];

            for (int i = 0; i < All.Length; i++)
            {
                names[i] = All[i].Name;
            }

            return string.Join(", ", names);
        }
    }
}
