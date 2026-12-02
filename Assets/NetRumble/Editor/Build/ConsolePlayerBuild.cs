// The Unity build of a NetRumble console player, which the console development and release builds share.
#nullable enable

using UnityEditor;
using UnityEditor.Build.Reporting;

namespace NetRumble.Editor.Build
{
    /// <summary>EDITOR ONLY. The Unity build of a NetRumble console player.</summary>
    /// <remarks>
    /// <para>
    /// The options name the console's build target and group, the enabled scenes, the output folder
    /// and the options of the kind of build. Unity's console module owns everything else of a
    /// console build: it takes the player from the Build Type of its own settings, which the build
    /// sets to the Build Type of its kind for this build only (<see cref="ConsoleModuleBuildType"/>),
    /// and it deploys nothing, because no option asks it to run the player.
    /// </para>
    /// <para>
    /// The module makes this layout in the output folder (the first console compile, with
    /// Unity 6000.3.24f1): the folder Loose, which a devkit and a package take, with the executable
    /// named after the product, MicrosoftGame.Config, GameOS.Xvd, the libraries of the GDK and of
    /// the plugins, and Data (with Data/Native/GameAssembly.dll and IL2CPP's metadata in
    /// Data/Native/Data/Metadata); and beside it the folders Symbols and GeneratedCpp, and the
    /// debug information of Burst, which must not ship.
    /// </para>
    /// </remarks>
    internal static class ConsolePlayerBuild
    {
        /// <summary>The folder of the output folder that holds the loose layout of the player.</summary>
        public const string LayoutFolderName = "Loose";

        /// <summary>Builds the player of <paramref name="settings"/> into <paramref name="folder"/>.</summary>
        /// <param name="settings">The checked settings of the console player.</param>
        /// <param name="folder">The output folder, new or empty.</param>
        /// <param name="options">The options of the kind of build.</param>
        public static BuildReport Build(ConsolePlayerSettings settings, string folder, BuildOptions options)
        {
            var buildOptions = new BuildPlayerOptions
            {
                scenes = settings.SceneArray(),
                // Unity's console module makes the folder Loose and the folders beside it in this folder.
                locationPathName = folder,
                target = settings.Target.BuildTarget,
                targetGroup = settings.Target.BuildTargetGroup,
                options = options,
            };

            using (ConsoleModuleBuildType.Begin(settings.BuildType))
            {
                return BuildPipeline.BuildPlayer(buildOptions);
            }
        }
    }
}
