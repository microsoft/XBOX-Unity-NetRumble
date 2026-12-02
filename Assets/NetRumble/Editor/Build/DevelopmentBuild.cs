// The development build of NetRumble's Windows GDK player: a batch method that waits for the GDK, builds, and records.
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
    /// EDITOR ONLY. The development build of NetRumble's Windows GDK player, the player of a test run.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Run it in batch mode without -quit, with the Windows target active and a new or empty
    /// output folder: <c>Unity.exe -batchmode -projectPath . -buildTarget Win64
    /// -executeMethod NetRumble.Editor.Build.DevelopmentBuild.Run -netRumbleDevelopmentOut
    /// &lt;folder&gt; -logFile &lt;log&gt;</c>. The method ends the Editor itself: with 0 when the
    /// player is built, and with 1 when the build is refused or fails.
    /// </para>
    /// <para>
    /// First it checks the settings of a NetRumble player (<see cref="GdkPlayerSettings"/>), the
    /// XBOX and PlayFab settings, and the output folder, and it refuses the build with every
    /// problem at once. Then it waits in the Editor's update loop for the GDK libraries and for
    /// Unity Search's indexes, in the flow that the release build shares
    /// (<see cref="GdkLibraryBuildFlow"/>). -quit ends the Editor before that loop, with no player
    /// and no failing exit code, so the method refuses a command line with -quit.
    /// </para>
    /// <para>
    /// After the wait it checks again, reads the commit with Git, and warns about each problem of
    /// the GDK edition and its libraries that a release build refuses (<see cref="GdkEditionCheck"/>).
    /// It builds the player with the option Development into the output folder. Then it writes the
    /// build record next to the executable (<see cref="BuildRecord"/>). When Git gives no commit,
    /// the player still builds, and its record says so.
    /// </para>
    /// </remarks>
    public static class DevelopmentBuild
    {
        /// <summary>The command-line option that names the output folder.</summary>
        public const string OutputOption = "-netRumbleDevelopmentOut";

        private const string LogName = "NetRumble development build";
        private const string Pointer =
            "README.md, \"The development build\", gives the settings of a development build.";

        // A development player, as a test run launches it.
        // Unity adds the options of the platform itself.
        private const BuildOptions Options = BuildOptions.Development;

        // The checks, the wait for the GDK libraries and the end of the Editor, which the release build shares.
        private static readonly GdkLibraryBuildFlow Flow =
            new GdkLibraryBuildFlow(LogName, "NetRumble.DevelopmentBuild", Build);

        /// <summary>
        /// The batch entry point. It checks, starts the wait for the GDK libraries,
        /// and the end of the build ends the Editor.
        /// </summary>
        public static void Run() => Flow.Start(Check, Pointer);

        // Unity runs this after each load of the scripts. It does nothing unless a wait of this build was running.
        [InitializeOnLoadMethod]
        private static void ResumeAfterReload() => Flow.ResumeAfterReload();

        // The checks before the wait: the settings of a NetRumble player,
        // the XBOX and PlayFab settings, and the output folder.
        private static string? Check(IReadOnlyList<string> commandLine, ICollection<string> problems)
        {
            GdkPlayerSettings settings = GdkPlayerSettings.Read();
            BuildOutputFolder? output = CheckedOutput(commandLine, settings, problems);
            ReadGameConfig(settings, problems);
            return output?.Name;
        }

        private static bool Build(IReadOnlyList<string> commandLine)
        {
            // The wait can take minutes, so the method checks again with what the Editor holds now.
            var problems = new List<string>();
            GdkPlayerSettings settings = GdkPlayerSettings.Read();
            BuildOutputFolder? output = CheckedOutput(commandLine, settings, problems);
            ReleaseGameConfig? config = ReadGameConfig(settings, problems);

            if (output is null || config is null || problems.Count > 0)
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
            GdkEditionCheck.ForWindows(commandLine, projectRoot, editionProblems)
                .WarnForDevelopment(LogName, editionProblems);

            string executable = Path.Combine(output.Folder, settings.ExecutableName);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = settings.SceneArray(),
                locationPathName = executable,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = Options,
            });

            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError(
                    $"{LogName}: Unity's build ended with {report.summary.result} and {report.summary.totalErrors} errors, so the method wrote no build record. The log above has the errors.");
                return false;
            }

            config.PlaceImagesInto(output.Folder, settings.ShellVisualsMode, "next to the executable", problems);
            if (problems.Count > 0)
            {
                Debug.LogError(
                    BuildProblemText.Describe(
                        LogName,
                        "failed after Unity's build, so it wrote no build record",
                        problems,
                        Pointer));
                return false;
            }

            BuildRecord record = BuildRecord.Of(BuildKind.Development, commit, report.summary.guid, DateTime.UtcNow);
            BuildRecordWriter.WriteBeside(executable, record);
            Debug.Log(
                $"{LogName}: done. The player is in {output.Name}, with the build record {BuildRecord.FileName}: {DescribeSource(commit)}, build GUID {record.BuildGuid}.");
            return true;
        }

        // Checks the settings of a NetRumble player, the XBOX and PlayFab settings,
        // and the output folder. Each problem goes into problems.
        private static BuildOutputFolder? CheckedOutput(
            IReadOnlyList<string> commandLine,
            GdkPlayerSettings settings,
            ICollection<string> problems)
        {
            BuildOutputFolder? output =
                BuildOutputFolder.FromCommandLine(commandLine, OutputOption, Application.dataPath, problems);
            settings.Check(problems);

            if (settings.Gdk != null)
            {
                foreach (string problem in ConfigurationBuildCheck.ProblemsOf(settings.Gdk))
                {
                    problems.Add(problem);
                }
            }

            return output;
        }

        private static ReleaseGameConfig? ReadGameConfig(GdkPlayerSettings settings, ICollection<string> problems)
        {
            if (settings.Gdk is null)
            {
                return null;
            }

            string path = settings.Gdk.gameConfigAsset == null
                ? string.Empty
                : AssetDatabase.GetAssetPath(settings.Gdk.gameConfigAsset);
            return path.Length == 0 ? null : ReleaseGameConfig.Load(path, settings.ExecutableName, problems);
        }

        private static string DescribeSource(SourceCommit commit)
        {
            if (!commit.IsRead)
            {
                return "commit unknown";
            }

            return $"commit {commit.Id}, "
                + (commit.WorkingTreeClean ? "clean working tree" : "working tree with changes that no commit has");
        }
    }
}
