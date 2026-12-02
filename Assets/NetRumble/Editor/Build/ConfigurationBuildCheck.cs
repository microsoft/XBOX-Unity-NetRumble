// Stops a NetRumble GDK player build when an XBOX ID or the PlayFab title ID is missing, a placeholder or mismatched.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.Xbox;
using Unity.Microsoft.GDK.Tools;
using Unity.Microsoft.GDK.Tools.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The build check of NetRumble's XBOX and PlayFab settings. Before each player
    /// build that targets the Microsoft GDK, it checks the game configuration, the importer's copy
    /// of it in the .meta file, and the PlayFab adapter settings. When it finds a problem, it stops
    /// the build with a message that lists every problem.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game configuration is the one source of the XBOX identifiers, and the PlayFab adapter
    /// settings asset is the one source of the PlayFab title IDs. The check reads both, and it
    /// changes no file. It reads the game configuration with the file rules of the game.
    /// </para>
    /// <para>
    /// It runs before the pre-build steps of Unity's GDK packages, which write files into the
    /// project, so a stopped build leaves none of those files behind. A build that does not
    /// target the Microsoft GDK uses no game configuration, so the check only logs that it did
    /// not run.
    /// </para>
    /// <para>
    /// A build targets the Microsoft GDK when Unity's GDK tools support its build target, and the
    /// active GDK settings have "Build for Microsoft GDK" on for it. The tools keep one profile
    /// for each group of build targets, so a Mac or a Linux build reads the same profile as a
    /// Windows build. So the check first asks the tools whether they support the build target
    /// itself, as their own pre-build step does, and only then reads the profile.
    /// </para>
    /// </remarks>
    internal sealed class ConfigurationBuildCheck : IPreprocessBuildWithReport
    {
        /// <summary>Before the pre-build steps of Unity's GDK packages, which run at 25 and 50.</summary>
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            GdkSettingsAsset.PlatformGdkSettings? platform = GdkSettingsOf(report.summary.platform);

            if (platform is null)
            {
                Debug.Log("NetRumble build check: not run, because this build does not target the Microsoft GDK.");
                return;
            }

            List<string> problems = ProblemsOf(platform);

            if (problems.Count > 0)
            {
                throw new BuildFailedException(Describe(problems));
            }

            Debug.Log(
                "NetRumble build check: "
                    + "the game configuration, the importer's copy of it and the PlayFab adapter settings pass.");
        }

        /// <summary>
        /// The active GDK settings of <paramref name="target"/>, or null when a build for that
        /// target does not use the Microsoft GDK.
        /// </summary>
        internal static GdkSettingsAsset.PlatformGdkSettings? GdkSettingsOf(BuildTarget target)
        {
            if (!GDKPlatformManager.SupportsBuildTarget(target))
            {
                return null;
            }

            GdkSettingsAsset.PlatformGdkSettings? settings = GdkSettings.GetActivePlatformSettings(target);
            return settings is { targetMicrosoftGdk: true } ? settings : null;
        }

        /// <summary>
        /// The problems of the game configuration that <paramref name="platform"/> names, of the
        /// importer's copy of it, and of the PlayFab adapter settings. The list is empty when they pass.
        /// </summary>
        internal static List<string> ProblemsOf(GdkSettingsAsset.PlatformGdkSettings platform)
        {
            var problems = new List<string>();
            CheckGameConfig(platform.gameConfigAsset, problems);
            PlayFabSettingsRule.Check(FindPlayFabSettings(), problems);
            return problems;
        }

        /// <summary>The message that stops a build: each problem, and how to fix them.</summary>
        internal static string Describe(IReadOnlyCollection<string> problems)
        {
            var message = new StringBuilder();
            string count = problems.Count == 1 ? "1 problem" : $"{problems.Count} problems";
            message.AppendLine(
                $"NetRumble build check: the build stops, because the XBOX and PlayFab settings have {count}.");

            foreach (string problem in problems)
            {
                message.AppendLine("- " + problem);
            }

            message.Append(
                "Fix the game configuration in its .mgc file or in Project Settings > Microsoft GDK, "
                    + "and the PlayFab adapter ");
            message.Append(
                "settings in their asset. "
                    + "A stale copy in the .meta file of the game configuration needs an Editor step ");
            message.Append(
                "that saves the importer: never edit the .meta file by hand. README.md, \"The build check of the ");
            message.Append("XBOX and PlayFab settings\", explains both.");
            return message.ToString();
        }

        private static void CheckGameConfig(GameConfigAsset? asset, List<string> problems)
        {
            string path = asset == null ? string.Empty : AssetDatabase.GetAssetPath(asset);

            if (path.Length == 0)
            {
                problems.Add("The active GDK settings name no game configuration for this build target.");
                return;
            }

            if (!GameConfigFile.TryLoad(path, out GameConfigFile? file, out string? problem))
            {
                problems.Add(problem);
                return;
            }

            GameConfigRules.Check(file, problems);
            CheckImporterCopy(path, file, problems);
        }

        private static void CheckImporterCopy(string path, GameConfigFile file, List<string> problems)
        {
            string metaPath = AssetDatabase.GetTextMetaFilePathFromAssetPath(path);
            string metaName = Path.GetFileName(metaPath);
            string metaText;

            try
            {
                metaText = File.ReadAllText(metaPath);
            }
            catch (IOException failure)
            {
                // The file or its folder is missing, or another program holds the file.
                problems.Add(
                    $"{metaName} could not be read ({failure.GetType().Name}), so the importer's copy was not compared.");
                return;
            }
            catch (UnauthorizedAccessException)
            {
                problems.Add($"The Editor may not read {metaName}, so the importer's copy was not compared.");
                return;
            }

            if (ImporterCopy.TryRead(metaText, metaName, out ImporterCopy? copy))
            {
                copy.CompareWith(file, problems);
            }
            else
            {
                problems.Add(
                    $"{metaName} holds no fields of a scripted importer, so the importer's copy was not compared.");
            }
        }

        private static IReadOnlyList<KeyValuePair<string, KitSettings?>> FindPlayFabSettings()
        {
            var assets = new List<KeyValuePair<string, KitSettings?>>();

            // Only NetRumble's own folder: an asset in a package is not NetRumble's settings.
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(KitSettings), new[] { "Assets" }))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                assets.Add(
                    new KeyValuePair<string, KitSettings?>(
                        assetPath,
                        AssetDatabase.LoadAssetAtPath<KitSettings>(assetPath)));
            }

            return assets;
        }
    }
}
