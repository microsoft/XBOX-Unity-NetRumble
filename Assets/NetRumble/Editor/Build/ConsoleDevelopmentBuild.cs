// The development build of NetRumble's console player: a batch build method that checks, waits, builds and records.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The development build of NetRumble's console player, for an XBOX devkit.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Run it in batch mode without -quit, with the console's target active, the console and a new
    /// or empty output folder on the command line: <c>Unity.exe -batchmode -projectPath .
    /// -buildTarget GameCoreXboxSeries -executeMethod NetRumble.Editor.Build.ConsoleDevelopmentBuild.Run
    /// -netRumbleConsole XboxSeries -netRumbleDevelopmentOut &lt;folder&gt; -logFile &lt;log&gt;</c>.
    /// The method ends the Editor itself: with 0 when the player is built, and with 1 when the build
    /// is refused or fails.
    /// </para>
    /// <para>
    /// First it asks Unity whether this Editor has the build module of the console
    /// (<see cref="ConsoleBuildStart"/>). Without it, the method ends the Editor at once, with one
    /// line that names the module. Then it checks the settings of a console player
    /// (<see cref="ConsolePlayerSettings"/>), the XBOX and PlayFab settings, and the output folder,
    /// and it refuses the build with every problem at once.
    /// </para>
    /// <para>
    /// Then it waits in the flow of the Windows builds (<see cref="GdkLibraryBuildFlow"/>), for an
    /// idle Editor, Unity Search's indexes and the console copies of the PlayFab SDK's libraries,
    /// but not for the Windows GDK libraries, which a console player does not hold. After the wait
    /// it checks again, reads the commit with Git, and warns about each problem of the GDK edition
    /// and its libraries that a release build refuses (<see cref="GdkEditionCheck"/>). It builds the
    /// Development Player with the option Development into the output folder, and writes the build
    /// record there (<see cref="BuildRecord"/>).
    /// A console build never has a clean working tree, because the console overlay changes shared
    /// files of the project. The record also lists changed paths, the .git/info/exclude state and
    /// the packages that Unity resolved (<see cref="BuildRecord.WithConsoleTraceability"/>).
    /// Unity's console module takes the player from the Build Type of its own settings, so the
    /// build sets the Development Player for itself (<see cref="ConsoleModuleBuildType"/>). The
    /// module puts the player's loose layout into the folder Loose of the output folder
    /// (<see cref="ConsolePlayerBuild"/>), so the build record stays beside that layout and never
    /// reaches a devkit.
    /// </para>
    /// </remarks>
    public static class ConsoleDevelopmentBuild
    {
        private const string LogName = "NetRumble console development build";
        private const string Pointer = "README.md, \"The console builds\", gives the settings of a console build.";

        // A development player, as for Windows. Unity's console module adds the options of the platform itself.
        private const BuildOptions Options = BuildOptions.Development;

        // The checks, the wait and the end of the Editor,
        // which the Windows builds share, with a wait for the console libraries.
        private static readonly GdkLibraryBuildFlow Flow =
            GdkLibraryBuildFlow.ForConsole(LogName, "NetRumble.ConsoleDevelopmentBuild", Build);

        /// <summary>
        /// The batch entry point. It checks the console's module,
        /// the checks and the wait follow, and the end of the build ends the Editor.
        /// </summary>
        public static void Run() => ConsoleBuildStart.Run(Flow, LogName, Check, Pointer);

        // Unity runs this after each load of the scripts. It does nothing unless a wait of this build was running.
        [InitializeOnLoadMethod]
        private static void ResumeAfterReload() => Flow.ResumeAfterReload();

        // The checks before the wait: the console and its settings,
        // the XBOX and PlayFab settings, and the output folder.
        private static string? Check(IReadOnlyList<string> commandLine, ICollection<string> problems)
            => CheckedOutput(commandLine, problems, out _)?.Name;

        private static bool Build(IReadOnlyList<string> commandLine)
        {
            // The wait can take minutes, so the method checks again with what the Editor holds now.
            var problems = new List<string>();
            BuildOutputFolder? output = CheckedOutput(commandLine, problems, out ConsolePlayerSettings? settings);

            if (output is null || settings is null || problems.Count > 0)
            {
                Debug.LogError(BuildProblemText.Describe(LogName, "refused after the wait", problems, Pointer));
                return false;
            }

            SourceCommit commit = SourceCommit.Read(Application.dataPath);

            if (!commit.IsRead)
            {
                Debug.LogWarning(
                    $"{LogName}: {commit.Problem} The player builds, and its build record says that its commit is unknown.");
            }

            var editionProblems = new List<string>();
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            GdkEditionCheck.ForConsole(commandLine, projectRoot, settings.Target, editionProblems)
                .WarnForDevelopment(LogName, editionProblems);

            BuildReport report = ConsolePlayerBuild.Build(settings, output.Folder, Options);

            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError(
                    $"{LogName}: Unity's build ended with {report.summary.result} and {report.summary.totalErrors} errors, so the method wrote no build record. The log above has the errors.");
                return false;
            }

            ResolvedPackageRecord[] resolvedPackages = ResolvedPackageRecord.Capture(Application.dataPath);
            BuildRecord record = BuildRecord.WithConsoleTraceability(
                BuildKind.ConsoleDevelopment,
                commit,
                report.summary.guid,
                DateTime.UtcNow,
                resolvedPackages);
            BuildRecordWriter.WriteInto(output.Folder, record);
            Debug.Log(
                $"{LogName}: done. The {settings.PlayerName} is in {output.Name}, with the build record {BuildRecord.FileName}, build GUID {record.BuildGuid}.");
            return true;
        }

        // Checks the console and its settings, the XBOX and PlayFab settings,
        // and the output folder. Each problem goes into problems.
        private static BuildOutputFolder? CheckedOutput(
            IReadOnlyList<string> commandLine,
            ICollection<string> problems,
            out ConsolePlayerSettings? settings)
        {
            BuildOutputFolder? output = BuildOutputFolder.FromCommandLine(
                commandLine,
                DevelopmentBuild.OutputOption,
                Application.dataPath,
                problems);
            settings = ConsolePlayerSettings.FromCommandLine(commandLine, ConsoleBuildType.Development, problems);
            return output;
        }
    }
}
