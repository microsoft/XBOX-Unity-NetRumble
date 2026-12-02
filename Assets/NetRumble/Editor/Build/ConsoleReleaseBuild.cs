// The release build of NetRumble's console player: a batch build method that checks, builds, and writes its records.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using Unity.Microsoft.GDK.Tools;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The release build of NetRumble's console player, the player that a console
    /// package holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Run it in batch mode without -quit, with the console's target active, the console and a new
    /// or empty output folder on the command line: <c>Unity.exe -batchmode -projectPath .
    /// -buildTarget GameCoreXboxSeries -executeMethod NetRumble.Editor.Build.ConsoleReleaseBuild.Run
    /// -netRumbleConsole XboxSeries -netRumbleReleaseOut &lt;folder&gt; -logFile &lt;log&gt;</c>.
    /// The method ends the Editor itself: with 0 when the player is built, and with 1 when the build
    /// is refused or fails.
    /// </para>
    /// <para>
    /// First it asks Unity whether this Editor has the build module of the console
    /// (<see cref="ConsoleBuildStart"/>). Without it, the method ends the Editor at once, with one
    /// line that names the module. Then it checks the settings of a console player
    /// (<see cref="ConsolePlayerSettings"/>), the rules of a release player that the Windows release
    /// build keeps too (<see cref="ReleaseSettings.CheckReleaseRules"/>), the Editor's own
    /// development build settings, the XBOX and PlayFab settings, the game configuration with the
    /// rules of a package (<see cref="ReleaseGameConfig"/>), the commit and the output folder, and
    /// it refuses the build with every problem at once.
    /// </para>
    /// <para>
    /// Then it waits as the console development build does, checks again, and builds the Master
    /// Player into the folder "player" of the output folder, as the Windows release build builds
    /// into its folder "player". Unity's console module takes the player from the Build Type of
    /// its own settings, so the build sets the Master Player for itself
    /// (<see cref="ConsoleModuleBuildType"/>).
    /// </para>
    /// <para>
    /// After the build, the method puts the images of the shell visuals into the loose layout, as
    /// the Windows release build does when Unity's GDK tools do not copy them: the console entry of
    /// the GDK settings keeps the shell visuals mode Disabled. It
    /// writes the build record into the player folder, beside the loose layout, as the console
    /// development build does, and the build manifest "release-build.json" next to the player
    /// folder (<see cref="ConsoleReleaseBuildManifest"/>). It writes both only when the whole build
    /// succeeds. The console package tool and the release check read the manifest.
    /// </para>
    /// </remarks>
    public static class ConsoleReleaseBuild
    {
        private const string LogName = "NetRumble console release build";
        private const string Pointer = "README.md, \"The console builds\", gives the settings of a console build.";

        // A full rebuild that stops at the first build error, as for the Windows release player. A release player never
        // reuses the results of an earlier build.
        private const BuildOptions Options = BuildOptions.CleanBuildCache | BuildOptions.StrictMode;

        // Microsoft GDK Tools for XBOX writes the game configuration
        // of the package into the loose layout during the build.
        private const string PackageGameConfig = "MicrosoftGame.config";

        // The checks, the wait and the end of the Editor,
        // which the Windows builds share, with a wait for the console libraries.
        private static readonly GdkLibraryBuildFlow Flow =
            GdkLibraryBuildFlow.ForConsole(LogName, "NetRumble.ConsoleReleaseBuild", Build);

        /// <summary>
        /// The batch entry point. It checks the console's module,
        /// the checks and the wait follow, and the end of the build ends the Editor.
        /// </summary>
        public static void Run() => ConsoleBuildStart.Run(Flow, LogName, Check, Pointer);

        // Unity runs this after each load of the scripts. It does nothing unless a wait of this build was running.
        [InitializeOnLoadMethod]
        private static void ResumeAfterReload() => Flow.ResumeAfterReload();

        // The checks before the wait are the checks before the build, so a refusal comes at once.
        private static string? Check(IReadOnlyList<string> commandLine, ICollection<string> problems)
            => Inputs.Read(commandLine, problems).Output?.Name;

        private static bool Build(IReadOnlyList<string> commandLine)
        {
            // The wait can take minutes, so the method checks again with what the Editor holds now.
            var problems = new List<string>();
            Inputs inputs = Inputs.Read(commandLine, problems);
            ReleaseOutput? output = inputs.Output;
            ConsolePlayerSettings? settings = inputs.Settings;
            ReleaseGameConfig? config = inputs.Config;
            GdkEditionCheck? edition = inputs.Edition;

            // The PlayFab SDK copies the libraries during the wait, so the check of the libraries comes after it.
            GdkLibraryRecord[] libraries = edition?.CheckLibraries(problems) ?? Array.Empty<GdkLibraryRecord>();

            if (problems.Count > 0 || output is null || settings is null || config is null || edition is null)
            {
                Debug.LogError(BuildProblemText.Describe(LogName, "refused after the wait", problems, Pointer));
                return false;
            }

            LogEdition(edition);
            Directory.CreateDirectory(output.PlayerFolder);
            BuildReport report = ConsolePlayerBuild.Build(settings, output.PlayerFolder, Options);

            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError(
                    $"{LogName}: Unity's build ended with {report.summary.result} and {report.summary.totalErrors} errors, so the method wrote no build record and no build manifest. The log above has the errors.");
                return false;
            }

            string layout = Path.Combine(output.PlayerFolder, ConsolePlayerBuild.LayoutFolderName);
            config.PlaceImagesInto(
                layout,
                settings.ShellVisualsMode,
                $"next to the executable in the folder {ConsolePlayerBuild.LayoutFolderName}",
                problems);

            if (!File.Exists(Path.Combine(layout, PackageGameConfig)))
            {
                problems.Add(
                    $"Microsoft GDK Tools for XBOX wrote no {PackageGameConfig} into the folder {ConsolePlayerBuild.LayoutFolderName}.");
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

            ResolvedPackageRecord[] resolvedPackages = ResolvedPackageRecord.Capture(Application.dataPath);
            // The record and the manifest take the commit,
            // the build GUID and the time from one place, so both say the same.
            BuildRecord record =
                BuildRecord.Of(BuildKind.ConsoleRelease, inputs.Commit, report.summary.guid, DateTime.UtcNow);
            BuildRecordWriter.WriteInto(output.PlayerFolder, record);
            ConsoleReleaseBuildManifest manifest = ConsoleReleaseBuildManifest.From(
                report,
                settings,
                config,
                record,
                inputs.Commit,
                resolvedPackages,
                edition,
                libraries);

            manifest.WriteTo(output.ManifestPath);
            Debug.Log(
                $"{LogName}: done. The {settings.BuildType.DisplayName} of the {settings.PlayerName} is in {output.Name}/{ReleaseOutput.PlayerFolderName}, with its loose layout in {ConsolePlayerBuild.LayoutFolderName} and the build record {BuildRecord.FileName}, build GUID {record.BuildGuid}. The build manifest is {output.Name}/{ReleaseOutput.ManifestFileName}.");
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

        // The inputs of a console release build after their checks: the output folder, the settings, the game
        // configuration, the commit and the GDK edition. The build may start only when the checks add no problem.
        private sealed class Inputs
        {
            private Inputs(
                ReleaseOutput? output,
                ConsolePlayerSettings? settings,
                ReleaseGameConfig? config,
                SourceCommit commit,
                GdkEditionCheck? edition)
            {
                Output = output;
                Settings = settings;
                Config = config;
                Commit = commit;
                Edition = edition;
            }

            public ReleaseOutput? Output { get; }

            public ConsolePlayerSettings? Settings { get; }

            public ReleaseGameConfig? Config { get; }

            public SourceCommit Commit { get; }

            public GdkEditionCheck? Edition { get; }

            // Reads the inputs from the command line, the Editor and Git,
            // and adds each problem of a console release build to problems.
            public static Inputs Read(IReadOnlyList<string> commandLine, ICollection<string> problems)
            {
                ReleaseOutput? output = ReleaseOutput.FromCommandLine(
                    commandLine,
                    ReleaseBuild.OutputOption,
                    Application.dataPath,
                    problems);
                ConsolePlayerSettings? settings =
                    ConsolePlayerSettings.FromCommandLine(commandLine, ConsoleBuildType.Master, problems);
                ReleaseGameConfig? config = null;
                GdkEditionCheck? edition = null;

                if (settings != null)
                {
                    ReleaseSettings.CheckReleaseRules(settings, Options, problems);
                    settings.CheckReleaseEditorSettings(problems);
                    config = LoadGameConfig(settings, problems);
                    edition = GdkEditionCheck.ForConsole(
                        commandLine,
                        Path.GetDirectoryName(Application.dataPath) ?? string.Empty,
                        settings.Target,
                        problems);
                }

                SourceCommit commit = SourceCommit.Read(Application.dataPath);

                if (!commit.IsRead)
                {
                    problems.Add(
                        $"{commit.Problem} The release build records the commit, so it needs Git on the PATH and the project in a Git repository.");
                }

                return new Inputs(output, settings, config, commit, edition);
            }

            // The game configuration of the console, with the rules of a package.
            // The checks of the settings have already named a missing GDK entry or a missing game configuration.
            private static ReleaseGameConfig? LoadGameConfig(
                ConsolePlayerSettings settings,
                ICollection<string> problems)
            {
                GdkSettingsAsset.PlatformGdkSettings? gdk = settings.Gdk;
                string path = gdk == null || gdk.gameConfigAsset == null
                    ? string.Empty
                    : AssetDatabase.GetAssetPath(gdk.gameConfigAsset);
                return path.Length == 0 ? null : ReleaseGameConfig.Load(path, settings.ExecutableName, problems);
            }
        }
    }
}