// The Build Type that a NetRumble console build method needs in the build settings of Unity's console module.
#nullable enable

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The Build Type of a console player in the build settings of Unity's console module: the player
    /// that the module links, the Development Player for a devkit or the Master Player for a package.
    /// </summary>
    /// <remarks>
    /// Unity's console module keeps the Build Type in the Editor's build settings of the console,
    /// and a build takes its player from there, whatever the build options say.
    /// So each console build method names the Build Type that it needs, and the build sets it
    /// in the module's settings for that build only (<see cref="ConsoleModuleBuildType"/>).
    /// </remarks>
    internal sealed class ConsoleBuildType
    {
        /// <summary>The Development Player: logging, script debugging and the profiler, for a devkit.</summary>
        public static readonly ConsoleBuildType Development =
            new ConsoleBuildType("Development Player", "Development", 0);

        /// <summary>The Master Player, with no development features, for a package.</summary>
        public static readonly ConsoleBuildType Master = new ConsoleBuildType("Master Player", "Master", 1);

        private ConsoleBuildType(string displayName, string name, int subtarget)
        {
            DisplayName = displayName;
            Name = name;
            Subtarget = subtarget;
        }

        /// <summary>The name of the Build Type in the module's build settings.</summary>
        public string DisplayName { get; }

        /// <summary>
        /// The name of the value in the module's GameCoreBuildSubtarget,
        /// which the build manifest of a console release records.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// The value of the Build Type in the module's settings, a value of the module's GameCoreBuildSubtarget.
        /// </summary>
        public int Subtarget { get; }
    }
}
