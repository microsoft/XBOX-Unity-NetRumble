// The build record of a NetRumble player: the build method, the commit and Unity's build GUID, next to its executable.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityPackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The build record of one NetRumble player, "netrumble-build.json" next to its
    /// executable: which build method made the player, from which commit, and Unity's build GUID.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each build method makes its record with this type, and <see cref="BuildRecordWriter"/>
    /// writes it, so each record has the fields of schema version 4: the fields below and the
    /// PlayFab SDK that Unity resolved. A test run and the results log of the certification
    /// read them, so the field names are a contract: change them together with their readers, and
    /// raise the schema version.
    /// </para>
    /// <para>
    /// The console development build has schema version 5. It adds changed paths, both `.git/info/exclude`
    /// state flags, and the packages that Unity resolved. A test run reads each version that
    /// matches its platform.
    /// </para>
    /// <para>
    /// A development build whose commit Git cannot give still builds, and its record says so:
    /// "commitRead" is false, "commit" is empty, and "commitProblem" says why. A release build
    /// always has its commit, because it refuses to build without one.
    /// </para>
    /// <para>
    /// "buildGuid" is the GUID of Unity's build report, which Unity documents as the
    /// Application.buildGUID of the build: the GUID that the build line of the main menu shows.
    /// The record holds no path of this PC and no identity: the changed paths are paths in the
    /// repository.
    /// </para>
    /// </remarks>
    [Serializable]
    internal class BuildRecord
    {
        /// <summary>The file name of the record, next to the executable.</summary>
        public const string FileName = "netrumble-build.json";

        /// <summary>The version of the fields of the record.</summary>
        public const int SchemaVersion = 4;

        /// <summary>The version of the console record with paths, info/exclude state and resolved packages.</summary>
        public const int ConsoleTraceabilitySchemaVersion = 5;

        // Unity's JsonUtility writes these fields, in this order, with these names.
#pragma warning disable CS0414 // The code assigns some fields and never reads them: JsonUtility does.
        [SerializeField] private string tool = string.Empty;
        [SerializeField] private int schemaVersion = SchemaVersion;
        [SerializeField] private string kind = string.Empty;
        [SerializeField] private string commit = string.Empty;
        [SerializeField] private bool commitRead;
        [SerializeField] private string commitProblem = string.Empty;
        [SerializeField] private bool workingTreeClean;
        [SerializeField] private string buildGuid = string.Empty;
        [SerializeField] private string unityVersion = string.Empty;
        [SerializeField] private string builtUtc = string.Empty;
        [SerializeField] private PlayFabSdkRecord playFabSdk;
#pragma warning restore CS0414

        // Private, so only the record types of this class can derive from it.
        private BuildRecord(BuildKind buildKind, SourceCommit source, GUID guid, DateTime now, int version)
        {
            tool = buildKind.Tool;
            schemaVersion = version;
            kind = buildKind.Word;
            commit = source.Id;
            commitRead = source.IsRead;
            commitProblem = source.Problem;
            workingTreeClean = source.WorkingTreeClean;
            buildGuid = guid.ToString();
            unityVersion = Application.unityVersion;
            builtUtc = now.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            playFabSdk = PlayFabSdkRecord.Capture(source);
        }

        /// <summary>The full commit ID of the build, or empty when Git gave none.</summary>
        public string Commit => commit;

        /// <summary>True when the working tree held no change that no commit has.</summary>
        public bool WorkingTreeClean => workingTreeClean;

        /// <summary>The GUID of Unity's build report, as 32 hexadecimal digits.</summary>
        public string BuildGuid => buildGuid;

        /// <summary>The version of the Unity Editor that built the player.</summary>
        public string UnityVersion => unityVersion;

        /// <summary>The time of the record in UTC, such as 2026-10-17T05:10:00Z.</summary>
        public string BuiltUtc => builtUtc;

        /// <summary>The PlayFab SDK that Unity resolved for the build.</summary>
        public PlayFabSdkRecord PlayFabSdk => playFabSdk;

        /// <summary>The record of one build, with the fields of schema version 4.</summary>
        /// <param name="buildKind">The kind of the build, which names the build method too.</param>
        /// <param name="source">The commit that the build built, or why Git gave none.</param>
        /// <param name="guid">The GUID of Unity's build report.</param>
        /// <param name="now">The time of the record.</param>
        public static BuildRecord Of(BuildKind buildKind, SourceCommit source, GUID guid, DateTime now)
            => new BuildRecord(buildKind, source, guid, now, SchemaVersion);

        /// <summary>The console record with changed paths, info/exclude state and resolved packages.</summary>
        public static BuildRecord WithConsoleTraceability(
            BuildKind buildKind,
            SourceCommit source,
            GUID guid,
            DateTime now,
            ResolvedPackageRecord[] packages)
            => new ConsoleTraceabilityRecord(buildKind, source, guid, now, packages);

        [Serializable]
        private sealed class ConsoleTraceabilityRecord : BuildRecord
        {
#pragma warning disable CS0414 // JsonUtility reads these fields.
            [SerializeField] private string[] workingTreeChanges;
            [SerializeField] private bool gitInfoExcludeHasEntries;
            [SerializeField] private bool gitInfoExcludeRead;
            [SerializeField] private ResolvedPackageRecord[] resolvedPackages;
#pragma warning restore CS0414

            public ConsoleTraceabilityRecord(
                BuildKind buildKind,
                SourceCommit source,
                GUID guid,
                DateTime now,
                ResolvedPackageRecord[] packages)
                : base(buildKind, source, guid, now, ConsoleTraceabilitySchemaVersion)
            {
                workingTreeChanges = source.ChangedPathArray();
                gitInfoExcludeHasEntries = source.GitInfoExcludeHasEntries;
                gitInfoExcludeRead = source.GitInfoExcludeRead;
                resolvedPackages = (ResolvedPackageRecord[])packages.Clone();
            }
        }
    }

    /// <summary>
    /// The PlayFab SDK package that Unity resolved: its source, such as Git or Embedded, for a Git
    /// package its commit, and for the copy in Packages/microsoft.playfab.sdk the Git tree ID of
    /// that folder at the build commit, when the folder has no change that no commit has. A test
    /// run and the console overlay accept only the SDK that tools/release-dependencies.json records.
    /// </summary>
    [Serializable]
    internal sealed class PlayFabSdkRecord
    {
        private const string PackageName = "microsoft.playfab.sdk";
        private const string CopyPath = "Packages/" + PackageName;

#pragma warning disable CS0414 // JsonUtility reads these fields.
        [SerializeField] private string source = string.Empty;
        [SerializeField] private string commit = string.Empty;
        [SerializeField] private string hash = string.Empty;
#pragma warning restore CS0414

        /// <summary>The SDK package of the project, or an empty source when Unity resolved none.</summary>
        public static PlayFabSdkRecord Capture(SourceCommit build)
        {
            foreach (UnityPackageInfo info in UnityPackageInfo.GetAllRegisteredPackages())
            {
                if (info.name != PackageName)
                {
                    continue;
                }

                return new PlayFabSdkRecord
                {
                    source = info.source.ToString(),
                    commit = info.source == PackageSource.Git ? info.git?.hash ?? string.Empty : string.Empty,
                    hash = info.source == PackageSource.Embedded ? build.CleanFolderTree(CopyPath) : string.Empty,
                };
            }

            return new PlayFabSdkRecord();
        }
    }

    [Serializable]
    internal sealed class ResolvedPackageRecord
    {
#pragma warning disable CS0414 // JsonUtility reads these fields.
        [SerializeField] private string name = string.Empty;
        [SerializeField] private string source = string.Empty;
        [SerializeField] private string version = string.Empty;
        [SerializeField] private string path = string.Empty;
#pragma warning restore CS0414

        private ResolvedPackageRecord(
            UnityPackageInfo info,
            string projectRoot,
            IReadOnlyDictionary<string, string> localTarballPaths)
        {
            name = info.name ?? string.Empty;
            source = info.source.ToString();
            version = info.version ?? string.Empty;
            path = PackagePath(info, projectRoot, localTarballPaths);
        }

        public static ResolvedPackageRecord[] Capture(string projectAssetsPath)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(projectAssetsPath, ".."));
            UnityPackageInfo[] packages = UnityPackageInfo.GetAllRegisteredPackages();
            IReadOnlyDictionary<string, string> localTarballPaths = LocalTarballPaths(projectRoot, packages);
            var records = new ResolvedPackageRecord[packages.Length];

            for (int index = 0; index < packages.Length; index++)
            {
                records[index] = new ResolvedPackageRecord(packages[index], projectRoot, localTarballPaths);
            }

            Array.Sort(records, (left, right) => string.CompareOrdinal(left.name, right.name));
            return records;
        }

        private static string PackagePath(
            UnityPackageInfo info,
            string projectRoot,
            IReadOnlyDictionary<string, string> localTarballPaths)
        {
            string packageSource = info.source.ToString();
            if (packageSource.Equals("LocalTarball", StringComparison.OrdinalIgnoreCase))
            {
                return localTarballPaths.TryGetValue(info.name, out string? packagePath) ? packagePath : string.Empty;
            }

            if (!packageSource.Equals("Embedded", StringComparison.OrdinalIgnoreCase)
                && !packageSource.Equals("Local", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            string resolved = Path.GetFullPath(info.resolvedPath);
            string rootPrefix = projectRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!resolved.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            return resolved.Substring(rootPrefix.Length).Replace('\\', '/');
        }

        private static IReadOnlyDictionary<string, string> LocalTarballPaths(
            string projectRoot,
            UnityPackageInfo[] packages)
        {
            string manifestPath = Path.Combine(projectRoot, "Packages", "manifest.json");
            string text = File.ReadAllText(manifestPath);
            var paths = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (UnityPackageInfo package in packages)
            {
                if (!package.source.ToString().Equals("LocalTarball", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string reference = DependencyReference(text, package.name);
                if (!reference.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string relativeReference =
                    reference.Substring("file:".Length).Replace('/', Path.DirectorySeparatorChar);
                string absolutePath = Path.GetFullPath(Path.Combine(projectRoot, "Packages", relativeReference));
                string rootPrefix = projectRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (absolutePath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    paths[package.name] = absolutePath.Substring(rootPrefix.Length).Replace('\\', '/');
                }
            }

            return paths;
        }

        private static string DependencyReference(string manifest, string packageName)
        {
            string property = "\"" + Regex.Escape(packageName) + "\"\\s*:\\s*\"(?<value>[^\"\\\\]*)\"";
            Match match = Regex.Match(
                manifest,
                property,
                RegexOptions.CultureInvariant | RegexOptions.Singleline,
                TimeSpan.FromSeconds(2));
            return match.Success ? match.Groups["value"].Value : string.Empty;
        }
    }
}
