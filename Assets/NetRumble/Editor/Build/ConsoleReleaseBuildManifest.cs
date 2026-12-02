// The build manifest of a console release build: what the build was, for the package tool and the release check.
#nullable enable

using System;
using System.IO;
using System.Text;
using Unity.Microsoft.GDK.Tools;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The build manifest of a console release build, "release-build.json": the
    /// commit and the changes of the working tree, the tool versions, the GDK edition and
    /// libraries, the options and the Build
    /// Type that Unity's build used, the identity of the package, the place of the loose layout,
    /// and the PlayFab SDK that Unity resolved.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It has the fields of the Windows build manifest (<see cref="ReleaseBuildManifest"/>) and
    /// three more: the Build Type of Unity's console module, the folder of the loose layout in the
    /// player folder, and the changes of the working tree. It also records the state of
    /// .git/info/exclude and the packages that Unity resolved. The console package tool applies the
    /// traceability rule to this evidence. The kind differs from the Windows kind, so no tool takes
    /// one manifest for the other.
    /// </para>
    /// <para>
    /// The release check fails a manifest that names a development build, script debugging, a profiler connection,
    /// deep profiling or a Build Type other than the Master Player. The field names are the contract with the
    /// release check and the console package tool, so change them together, and raise the schema version.
    /// The manifest holds no path of this PC: the changed paths and package paths are relative to the repository.
    /// </para>
    /// </remarks>
    [Serializable]
    internal sealed class ConsoleReleaseBuildManifest
    {
        /// <summary>The kind of the file, for the tools that read it.</summary>
        public const string ManifestKind = "NetRumble console release build";

        /// <summary>The version of the fields of the file.</summary>
        public const int SchemaVersion = 4;

        // Unity's JsonUtility writes these fields, in this order, with these names. Only JsonUtility reads them.
#pragma warning disable CS0414 // The code assigns these fields and never reads them: JsonUtility does.
        [SerializeField] private int schemaVersion = SchemaVersion;
        [SerializeField] private string kind = ManifestKind;
        [SerializeField] private string builtUtc = string.Empty;
        [SerializeField] private string commit = string.Empty;
        [SerializeField] private bool workingTreeClean;
        [SerializeField] private string[] workingTreeChanges = Array.Empty<string>();
        [SerializeField] private bool gitInfoExcludeHasEntries;
        [SerializeField] private bool gitInfoExcludeRead;
        [SerializeField] private ResolvedPackageRecord[] resolvedPackages = Array.Empty<ResolvedPackageRecord>();
        [SerializeField] private string unityVersion = string.Empty;
        [SerializeField] private string gdkToolsVersion = string.Empty;
        [SerializeField] private string gdkEdition = string.Empty;
        [SerializeField] private bool gdkEditionValidated;
        [SerializeField] private GdkLibraryRecord[] gdkLibraries = Array.Empty<GdkLibraryRecord>();
        [SerializeField] private string buildGuid = string.Empty;
        [SerializeField] private string buildTarget = string.Empty;
        [SerializeField] private string buildOptions = string.Empty;
        [SerializeField] private bool developmentBuild;
        [SerializeField] private bool scriptDebugging;
        [SerializeField] private bool profilerConnection;
        [SerializeField] private bool deepProfiling;
        [SerializeField] private string consoleBuildType = string.Empty;
        [SerializeField] private string scriptingBackend = string.Empty;
        [SerializeField] private string il2cppConfiguration = string.Empty;
        [SerializeField] private string shellVisualsMode = string.Empty;
        [SerializeField] private string[] shellVisuals = Array.Empty<string>();
        [SerializeField] private string identityName = string.Empty;
        [SerializeField] private string identityVersion = string.Empty;
        [SerializeField] private string playerFolder = ReleaseOutput.PlayerFolderName;
        [SerializeField] private string layoutFolder = ConsolePlayerBuild.LayoutFolderName;
        [SerializeField] private string executable = string.Empty;
        [SerializeField] private PlayFabSdkRecord playFabSdk = new PlayFabSdkRecord();
#pragma warning restore CS0414

        private ConsoleReleaseBuildManifest()
        {
        }

        /// <summary>The manifest of a build that succeeded.</summary>
        /// <param name="report">Unity's report of the build: its options and its target.</param>
        /// <param name="settings">The settings that the build read before it started,
        /// with the Build Type that the build set.</param>
        /// <param name="config">The game configuration of the build.</param>
        /// <param name="record">The build record of the build, which gives the commit,
        /// the build GUID, the Unity version and the time, so both files say the same.</param>
        /// <param name="source">The commit that the build read, with the changes of the working tree.</param>
        /// <param name="packages">The packages that Unity resolved.</param>
        /// <param name="edition">The GDK edition that the build used.</param>
        /// <param name="libraries">The GDK libraries of the build, in Assets/Plugins/ConsoleGDK.</param>
        public static ConsoleReleaseBuildManifest From(
            BuildReport report,
            ConsolePlayerSettings settings,
            ReleaseGameConfig config,
            BuildRecord record,
            SourceCommit source,
            ResolvedPackageRecord[] packages,
            GdkEditionCheck edition,
            GdkLibraryRecord[] libraries)
        {
            BuildOptions options = report.summary.options;

            return new ConsoleReleaseBuildManifest
            {
                builtUtc = record.BuiltUtc,
                commit = record.Commit,
                workingTreeClean = record.WorkingTreeClean,
                workingTreeChanges = source.ChangedPathArray(),
                gitInfoExcludeHasEntries = source.GitInfoExcludeHasEntries,
                gitInfoExcludeRead = source.GitInfoExcludeRead,
                resolvedPackages = (ResolvedPackageRecord[])packages.Clone(),
                unityVersion = record.UnityVersion,
                gdkToolsVersion = UnityEditor.PackageManager.PackageInfo.FindForAssembly(
                    typeof(GdkSettingsAsset).Assembly)?.version
                    ?? "unknown",
                gdkEdition = edition.Edition,
                gdkEditionValidated = edition.Validated,
                gdkLibraries = (GdkLibraryRecord[])libraries.Clone(),
                buildGuid = record.BuildGuid,
                buildTarget = report.summary.platform.ToString(),
                buildOptions = options.ToString(),
                developmentBuild = (options & BuildOptions.Development) != 0,
                scriptDebugging = (options & BuildOptions.AllowDebugging) != 0,
                profilerConnection = (options & BuildOptions.ConnectWithProfiler) != 0,
                deepProfiling = (options & BuildOptions.EnableDeepProfilingSupport) != 0,
                consoleBuildType = settings.BuildType.Name,
                scriptingBackend = settings.Backend.ToString(),
                il2cppConfiguration = settings.Il2CppConfiguration.ToString(),
                shellVisualsMode = settings.ShellVisualsMode.ToString(),
                shellVisuals = config.ImageArray(),
                identityName = config.IdentityName,
                identityVersion = config.IdentityVersion,
                executable = settings.ExecutableName,
                playFabSdk = record.PlayFabSdk,
            };
        }

        /// <summary>Writes the manifest as JSON, in UTF-8 without a byte order mark.</summary>
        public void WriteTo(string path)
            => File.WriteAllText(path, JsonUtility.ToJson(this, prettyPrint: true) + "\n", new UTF8Encoding(false));
    }
}
