// Registers the build settings of Unity's XBOX One module with NetRumble's console builds.
#nullable enable

using NetRumble.Editor.Build;
using UnityEditor;
using UnityEditor.GameCore;

namespace NetRumble.Editor.Console
{
    /// <summary>EDITOR ONLY. The build settings of Unity's XBOX One module.</summary>
    /// <remarks>
    /// Only an Editor with the XBOX One target active compiles this assembly,
    /// and it registers the settings when the Editor loads.
    /// </remarks>
    [InitializeOnLoad]
    internal sealed class XboxOneModuleSettings : IConsoleModuleSettings
    {
        static XboxOneModuleSettings() => ConsoleModule.Register(new XboxOneModuleSettings());

        private static GameCoreSettings Settings => GameCoreXboxOneSettings.GetInstance();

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
