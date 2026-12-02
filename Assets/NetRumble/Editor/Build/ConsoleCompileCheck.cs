// Compiles a console's player scripts without a build, and checks that the target's console Editor assembly loaded.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>EDITOR ONLY. The compile check of NetRumble's console assemblies.</summary>
    /// <remarks>
    /// <para>
    /// Run it in batch mode with the console overlay enabled and the console's target active:
    /// <c>Unity.exe -batchmode -projectPath . -buildTarget GameCoreXboxSeries -executeMethod
    /// NetRumble.Editor.Build.ConsoleCompileCheck.Run -netRumbleConsole XboxSeries -logFile &lt;log&gt;</c>.
    /// It ends the Editor with 0 when everything compiles, and with 1 otherwise.
    /// </para>
    /// <para>
    /// The Editor compiles the console Editor assembly of the active target when it loads, and that
    /// assembly registers <see cref="ConsoleModule.Settings"/>. The check then compiles the player
    /// scripts as a release player and as a development player, and each one must hold
    /// <c>NetRumble.Console</c>. It builds no player and needs no devkit.
    /// </para>
    /// </remarks>
    public static class ConsoleCompileCheck
    {
        private const string LogName = "NetRumble console compile";
        private const string ConsoleAssembly = "NetRumble.Console.dll";
        private const string OutputFolder = "Temp/NetRumbleConsoleCompile";
        private static readonly string GdkSettingsScriptPath = Path.Combine(Application.dataPath, "GDKSettings.cs");
        private static readonly string GdkSettingsMetaPath = $"{GdkSettingsScriptPath}.meta";

        // A line goes in as an argument, never as the format, so a brace stays text.
        private const string LineFormat = "{0}";

        /// <summary>Runs the check and ends the Editor with its exit code.</summary>
        public static void Run()
        {
            int exitCode = 1;

            try
            {
                exitCode = Check() ? 0 : 1;
            }
            catch (Exception failure)
            {
                Debug.LogException(failure);
            }

            EditorApplication.Exit(exitCode);
        }

        private static bool Check()
        {
            var problems = new List<string>();
            ConsoleTarget? console = ConsoleTarget.FromCommandLine(Environment.GetCommandLineArgs(), problems);

            if (console == null)
            {
                return Fail(problems);
            }

            if (!console.IsModuleInstalled())
            {
                Log(LogType.Error, console.MissingModuleLine(LogName));
                return false;
            }

            if (EditorUserBuildSettings.activeBuildTarget != console.BuildTarget)
            {
                problems.Add(
                    $"The active build target is {EditorUserBuildSettings.activeBuildTarget}. Start the Editor with -buildTarget {console.CommandLineTarget}.");
                return Fail(problems);
            }

            if (HasLeftoverGdkSettings())
            {
                problems.Add(
                    "Delete the leftover Assets/GDKSettings.cs and Assets/GDKSettings.cs.meta before this check. " +
                    "A leftover script compiles Assembly-CSharp and can hide console compile failures.");
                return Fail(problems);
            }

            if (ConsoleModule.Settings == null)
            {
                problems.Add($"No console Editor assembly registered the settings of {console.ModuleName}.");
            }

            int release = Compile(console, ScriptCompilationOptions.None, "release", problems);
            int development = Compile(console, ScriptCompilationOptions.DevelopmentBuild, "development", problems);

            if (problems.Count > 0)
            {
                return Fail(problems);
            }

            Log(
                LogType.Log,
                $"{LogName}: passed for the {console.PlayerName}: {release} assemblies in the release player, {development} in the development player.");
            return true;
        }

        private static bool HasLeftoverGdkSettings()
            => File.Exists(GdkSettingsScriptPath) || File.Exists(GdkSettingsMetaPath);

        private static int Compile(
            ConsoleTarget console,
            ScriptCompilationOptions options,
            string kind,
            ICollection<string> problems)
        {
            var settings = new ScriptCompilationSettings
            {
                target = console.BuildTarget,
                group = console.BuildTargetGroup,
                options = options,
            };

            try
            {
                ScriptCompilationResult result = PlayerBuildInterface.CompilePlayerScripts(settings, OutputFolder);

                if (!result.assemblies.Contains(ConsoleAssembly))
                {
                    problems.Add(
                        $"The {kind} player scripts of the {console.PlayerName} did not compile {ConsoleAssembly}. The compiler errors are above.");
                }

                return result.assemblies.Count;
            }
            finally
            {
                if (Directory.Exists(OutputFolder))
                {
                    Directory.Delete(OutputFolder, true);
                }
            }
        }

        private static bool Fail(IEnumerable<string> problems)
        {
            foreach (string problem in problems)
            {
                Log(LogType.Error, $"{LogName}: {problem}");
            }

            return false;
        }

        private static void Log(LogType type, string line)
            => Debug.LogFormat(type, LogOption.NoStacktrace, null, LineFormat, line);
    }
}
