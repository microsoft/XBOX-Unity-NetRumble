// Registers the build settings of Unity's XBOX Series X|S module with NetRumble's console builds.
#nullable enable

using NetRumble.Editor.Build;
using UnityEditor;
using UnityEditor.GameCore;

namespace NetRumble.Editor.Console
{
    /// <summary>EDITOR ONLY. The build settings of Unity's XBOX Series X|S module.</summary>
    /// <remarks>
    /// Only an Editor with the XBOX Series X|S target active compiles this assembly,
    /// and it registers the settings when the Editor loads.
    /// </remarks>
    [InitializeOnLoad]
    internal sealed class XboxSeriesModuleSettings : IConsoleModuleSettings
    {
        static XboxSeriesModuleSettings() => ConsoleModule.Register(new XboxSeriesModuleSettings());

        private static GameCoreSettings Settings => GameCoreScarlettSettings.GetInstance();

        public int BuildSubtarget
        {
            get => (int)Settings.BuildSubtarget;
            set => Settings.BuildSubtarget = (GameCoreBuildSubtarget)value;
        }

        public string BuildSubtargetName => Settings.BuildSubtarget.ToString();

        public string DeployMethod => Settings.DeploymentMethod.ToString();

        public bool DeployMakesPackage
            => Settings.DeploymentMethod is GameCoreDeployMethod.Package or GameCoreDeployMethod.PackageStreaming;
    }
}
