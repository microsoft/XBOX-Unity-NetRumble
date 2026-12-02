// The Build Type of Unity's console module during a console build, set for the build and then put back.
#nullable enable

using System;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. Sets the Build Type of a console build method in the build settings of Unity's
    /// console module for one build, and gives the module its earlier Build Type back when the scope
    /// ends.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unity's console module takes the player from the Build Type of its own build settings,
    /// whatever the options of a build say. Its pre-build step looks for the variation of that Build
    /// Type, and its build program links the player of that variation: Variations/release for the
    /// Development Player, Variations/master for the Master Player
    /// (GameCorePreBuildProcessor.PrepareForBuild, PostProcessGameCorePlayer.GetDataForBuildProgramFor
    /// and GameCoreTargetExtension.VariationPathFor, which read GameCoreSettings.BuildSubtarget, in
    /// UnityEditor.GameCoreCommon.Extensions.dll of Unity 6000.3.24f1). Microsoft GDK Tools for XBOX
    /// reads the same value when it writes the console's MicrosoftGame.config
    /// (XboxPlatformBuilder.CreateManifest in com.unity.microsoft.gdk.tools.xbox 1.0.6).
    /// </para>
    /// <para>
    /// So each console build method sets its own Build Type for its build. The value is a build
    /// setting of the Editor, which a build does not change for good, so the scope gives the earlier
    /// value back, as the Windows release build gives "Copy PDB files" back. Without the module's
    /// settings (<see cref="ConsoleModule"/>) the scope does nothing: a console build never starts
    /// in such an Editor, because the rules of the console player refuse it first.
    /// </para>
    /// </remarks>
    internal sealed class ConsoleModuleBuildType : IDisposable
    {
        private readonly IConsoleModuleSettings? _settings;
        private readonly int _before;
        private bool _ended;

        private ConsoleModuleBuildType(IConsoleModuleSettings? settings)
        {
            _settings = settings;
            _before = settings?.BuildSubtarget ?? 0;
        }

        /// <summary>Sets <paramref name="buildType"/> in the module's build settings until the scope ends.</summary>
        /// <exception cref="InvalidOperationException">The module does not report <paramref name="buildType"/>
        /// after the set. The earlier value is back before the exception.</exception>
        public static ConsoleModuleBuildType Begin(ConsoleBuildType buildType)
        {
            IConsoleModuleSettings? settings = ConsoleModule.Settings;
            var scope = new ConsoleModuleBuildType(settings);

            if (settings is null)
            {
                return scope;
            }

            settings.BuildSubtarget = buildType.Subtarget;

            if (settings.BuildSubtarget != buildType.Subtarget)
            {
                string kept = settings.BuildSubtargetName;
                scope.Dispose();
                throw new InvalidOperationException(
                    $"Unity's console module kept the Build Type {kept} after the build set the {buildType.DisplayName}, so the build did not start.");
            }

            return scope;
        }

        /// <summary>Gives the module its earlier Build Type back.</summary>
        public void Dispose()
        {
            if (_settings is not null && !_ended)
            {
                _ended = true;
                _settings.BuildSubtarget = _before;
            }
        }
    }
}
