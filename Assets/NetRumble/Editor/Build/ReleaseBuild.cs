// The release build of NetRumble's PC player: a batch method that checks, waits, builds, and writes its records.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The release build of NetRumble's Windows GDK player, the player that a PC
    /// package holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Run it in batch mode without -quit, with the Windows target active and a new or empty
    /// output folder: <c>Unity.exe -batchmode -projectPath . -buildTarget Win64
    /// -executeMethod NetRumble.Editor.Build.ReleaseBuild.Run -netRumbleReleaseOut &lt;folder&gt;
    /// -logFile &lt;log&gt;</c>. The method ends the Editor itself: with 0 when the player is
    /// built, and with 1 when the build is refused or fails.
    /// </para>
    /// <para>
    /// Before it builds, the method checks the settings that make a release player, the commit,
    /// and the game configuration with the build check of the XBOX and PlayFab settings. When one
    /// of them fails, it refuses the build, and its message lists every problem at once. So it
    /// never makes a development player, and never a player that the build check would stop.
    /// </para>
    /// <para>
    /// Then it waits in the Editor's update loop for the GDK libraries and for Unity Search's
    /// indexes, in the flow that the development build shares (<see cref="GdkLibraryBuildFlow"/>),
    /// so the player never lacks the libraries, and the build never ends while Unity's asset import
    /// workers still index a new worktree. -quit ends the Editor before that loop, with no player
    /// and no failing exit code, so the method refuses a command line with -quit. After the wait
    /// it checks again, and then it builds.
    /// </para>
    /// <para>
    /// The output folder gets the player in its folder "player", and the build manifest
    /// "release-build.json" next to that folder, so no package holds the manifest. The method
    /// writes the manifest only when the whole build succeeds. The package tool and the release
    /// check read it. The manifest also records the PlayFab SDK copy that the build used, from
    /// the copy's marker. When the build finds no valid marker, the method logs a warning, and
    /// that record is empty.
    /// </para>
    /// <para>
    /// Next to the executable, the method writes the build record (<see cref="BuildRecord"/>), as
    /// the development build does, so a tested package names its commit. The manifest takes the
    /// commit, the build GUID and the time from that record.
    /// </para>
    /// <para>
    /// The images of the shell visuals must be next to the executable. Unity's GDK tools copy them
    /// in the shell visuals modes CopyOnly and RunMakePriAndCopy. With the mode Disabled, the
    /// method copies them itself. It then checks each image.
    /// </para>
    /// <para>
    /// A release player is an IL2CPP player, whatever backend the Player settings hold, so the
    /// release check and the package tool find IL2CPP's metadata and symbols.
    /// </para>
    /// </remarks>
    public static class ReleaseBuild
    {
        /// <summary>The command-line option that names the output folder.</summary>
        public const string OutputOption = "-netRumbleReleaseOut";

        private const string LogName = "NetRumble release build";
        private const string Pointer =
            "docs/building.md, \"Build a release player\", gives the settings of a release build.";

        // A full rebuild that stops at the first build error.
        // A release player never reuses the results of an earlier build.
        private const BuildOptions Options = BuildOptions.CleanBuildCache | BuildOptions.StrictMode;

        // Unity's GDK tools write the game configuration of the package next to the executable after the build.
        private const string PackageGameConfig = "MicrosoftGame.config";

        // The checks, the wait for the GDK libraries and the end of the Editor, which the development build shares.
        private static readonly GdkLibraryBuildFlow Flow =
            new GdkLibraryBuildFlow(LogName, "NetRumble.ReleaseBuild", Build);

        /// <summary>
        /// The batch entry point. It checks, starts the wait for the GDK libraries,
        /// and the end of the build ends the Editor.
        /// </summary>
        public static void Run() => Flow.Start(Check, Pointer);

        // Unity runs this after each load of the scripts. It does nothing unless a wait of this build was running.
        [InitializeOnLoadMethod]
        private static void ResumeAfterReload() => Flow.ResumeAfterReload();

        // The checks before the wait are the checks before the build, so a refusal comes at once.
        private static string? Check(IReadOnlyList<string> commandLine, ICollection<string> problems)
            => ReleaseInputs.Read(commandLine, problems).Output?.Name;

        private static bool Build(IReadOnlyList<string> commandLine)
        {
            // The wait can take minutes, so the method checks again with what the Editor holds now.
            var problems = new List<string>();
            ReleaseInputs inputs = ReleaseInputs.Read(commandLine, problems);
            ReleaseOutput? output = inputs.Output;
            ReleaseGameConfig? config = inputs.Config;

            // The PlayFab SDK copies the libraries during the wait, so the check of the libraries comes after it.
            GdkLibraryRecord[] libraries = inputs.Edition.CheckLibraries(problems);

            if (problems.Count > 0 || output is null || config is null)
            {
                Debug.LogError(BuildProblemText.Describe(LogName, "refused after the wait", problems, Pointer));
                return false;
            }

            ReleaseSettings settings = inputs.Settings;
            LogEdition(inputs.Edition);
            Directory.CreateDirectory(output.PlayerFolder);
            BuildReport report = BuildPlayer(settings, output);

            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError(
                    $"{LogName}: Unity's build ended with {report.summary.result} and {report.summary.totalErrors} errors. The log above has them.");
                return false;
            }

            config.PlaceImagesInto(output.PlayerFolder, settings.ShellVisualsMode, "next to the executable", problems);
            if (!File.Exists(Path.Combine(output.PlayerFolder, PackageGameConfig)))
            {
                problems.Add($"Unity's GDK tools wrote no {PackageGameConfig} next to the executable.");
            }

            if (problems.Count > 0)
            {
                Debug.LogError(
                    BuildProblemText.Describe(
                        LogName,
                        "failed after Unity's build, so it wrote no build record and no build manifest",
                        problems,
                        Pointer));
                return false;
            }

            // The record and the manifest take the commit,
            // the build GUID and the time from one place, so both say the same.
            BuildRecord record = BuildRecord.Of(BuildKind.Release, inputs.Commit, report.summary.guid, DateTime.UtcNow);
            BuildRecordWriter.WriteBeside(Path.Combine(output.PlayerFolder, settings.ExecutableName), record);
            ReleaseBuildManifest manifest =
                ReleaseBuildManifest.From(report, settings, config, record, inputs.Commit, inputs.Edition, libraries);

            manifest.WriteTo(output.ManifestPath);
            Debug.Log(
                $"{LogName}: done. The player is in {output.Name}/{ReleaseOutput.PlayerFolderName}, with the build record {BuildRecord.FileName}, and the build manifest is {output.Name}/{ReleaseOutput.ManifestFileName}.");
            return true;
        }

        private static void LogEdition(GdkEditionCheck edition)
        {
            if (edition.Validated)
            {
                Debug.Log($"{LogName}: builds with GDK edition {edition.Edition}, the validated edition.");
                return;
            }

            Debug.LogWarning(
                $"{LogName}: builds with GDK edition {edition.Edition}, which is not the validated edition, because "
                + $"the command line names it after {GdkEditionCheck.Option}. The build manifest says so.");
        }

        private static BuildReport BuildPlayer(ReleaseSettings settings, ReleaseOutput output)
        {
            var options = new BuildPlayerOptions
            {
                scenes = settings.SceneArray(),
                locationPathName = Path.Combine(output.PlayerFolder, settings.ExecutableName),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = Options,
            };

            // Unity keeps "Copy PDB files" in the Editor's own build settings, not in the options of a build.
            // The release build turns it off and sets the IL2CPP backend for this build only,
            // and gives the Editor its own values back afterwards.
            string platform = BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneWindows64);
            string copyPdbFiles =
                EditorUserBuildSettings.GetPlatformSettings(platform, ReleaseSettings.CopyPdbFilesSetting);
            ScriptingImplementation backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);

            try
            {
                EditorUserBuildSettings.SetPlatformSettings(platform, ReleaseSettings.CopyPdbFilesSetting, "false");
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ReleaseSettings.Backend);
                return BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, backend);
                EditorUserBuildSettings.SetPlatformSettings(
                    platform,
                    ReleaseSettings.CopyPdbFilesSetting,
                    copyPdbFiles);
                // The Editor can exit right after the build, so the restored backend goes to ProjectSettings.asset now.
                AssetDatabase.SaveAssets();
            }
        }

        // The inputs of a release build after their checks: the output folder, the settings, the game
        // configuration, the commit and the GDK edition. The build may start only when the checks add no problem.
        private sealed class ReleaseInputs
        {
            private ReleaseInputs(
                ReleaseOutput? output,
                ReleaseSettings settings,
                ReleaseGameConfig? config,
                SourceCommit commit,
                GdkEditionCheck edition)
            {
                Output = output;
                Settings = settings;
                Config = config;
                Commit = commit;
                Edition = edition;
            }

            public ReleaseOutput? Output { get; }

            public ReleaseSettings Settings { get; }

            public ReleaseGameConfig? Config { get; }

            public SourceCommit Commit { get; }

            public GdkEditionCheck Edition { get; }

            // Reads the inputs from the command line, the Editor and Git,
            // and adds each problem of a release build to problems.
            public static ReleaseInputs Read(IReadOnlyList<string> commandLine, ICollection<string> problems)
            {
                ReleaseOutput? output =
                    ReleaseOutput.FromCommandLine(commandLine, OutputOption, Application.dataPath, problems);
                ReleaseSettings settings = ReleaseSettings.Read();
                settings.Check(Options, problems);
                ReleaseGameConfig? config = CheckGameConfig(settings, problems);
                SourceCommit commit = SourceCommit.Read(Application.dataPath);

                if (!commit.IsRead)
                {
                    problems.Add(
                        $"{commit.Problem} The release build records the commit, so it needs Git on the PATH and the project in a Git repository.");
                }

                GdkEditionCheck edition = GdkEditionCheck.ForWindows(
                    commandLine,
                    Path.GetDirectoryName(Application.dataPath) ?? string.Empty,
                    problems);
                return new ReleaseInputs(output, settings, config, commit, edition);
            }

            private static ReleaseGameConfig? CheckGameConfig(ReleaseSettings settings, ICollection<string> problems)
            {
                if (settings.Gdk is null)
                {
                    // The settings check has already named the problem: the build does not target the Microsoft GDK.
                    return null;
                }

                foreach (string problem in ConfigurationBuildCheck.ProblemsOf(settings.Gdk))
                {
                    problems.Add(problem);
                }

                string path = settings.Gdk.gameConfigAsset == null
                    ? string.Empty
                    : AssetDatabase.GetAssetPath(settings.Gdk.gameConfigAsset);

                // The settings check of the build has already named a missing game configuration.
                return path.Length == 0 ? null : ReleaseGameConfig.Load(path, settings.ExecutableName, problems);
            }
        }
    }
}
