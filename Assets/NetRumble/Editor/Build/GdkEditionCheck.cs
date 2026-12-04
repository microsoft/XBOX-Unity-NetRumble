// The GDK edition of a player build and the GDK libraries of that edition, checked before the build.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PlayFab.Tools;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The GDK edition that a player build uses, and whether it is the validated edition: the
    /// edition of Assets/Plugins/GDK/GdkEdition.json in the commit at HEAD.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A PC build uses the edition of GdkEdition.json in the working tree. The PlayFab SDK rewrites that file when
    /// its edition is not installed. A console build uses the edition of the console module's override file, which
    /// Enable-ConsoleOverlay.ps1 -GdkEdition writes, or else the edition that the console module asks for.
    /// </para>
    /// <para>
    /// A release build refuses another edition unless its command line names that edition after
    /// <see cref="Option"/>. It always refuses a missing GDK library, and a library that is not the file of the
    /// edition: the PlayFab SDK copies a library only when it is missing, so a change of edition can leave the
    /// libraries of the old edition. The PlayFab SDK's <see cref="GdkConstants"/> names the PC libraries it needs. A
    /// development build only warns. tools/gdk-setup/Test-GdkSetup.ps1 makes the same checks outside Unity.
    /// </para>
    /// </remarks>
    internal sealed class GdkEditionCheck
    {
        /// <summary>The option that names another edition than the validated one, to build with it.</summary>
        public const string Option = "-netRumbleGdkEdition";

        private const string TrackerPath = "Assets/Plugins/GDK/GdkEdition.json";
        private const string OverlayDefinitionPath = "tools/console-overlay/netrumble-console-overlay.json";
        private const string SetupScript = "tools/gdk-setup/Test-GdkSetup.ps1";
        private const string PcDoc = "docs/building.md#the-gdk-edition";
        private const string ConsoleDoc = "docs/console.md#the-gdk-edition";
        private const string ReleasesUrl = "https://github.com/microsoft/GDK/releases";

        // The registry keys that the GDK installer writes, which GDK Discovery reads too.
        private const string EditionsKey = @"SOFTWARE\WOW6432Node\Microsoft\GDK";

        // GdkConstants.TargetGdkConsolePluginPath and RequiredGdkConsoleBinaries of the PlayFab SDK. The SDK compiles
        // them only with the console define, which NetRumble's code does not name (docs/platform-defines.md).
        private const string ConsolePluginPath = "Assets/Plugins/ConsoleGDK";
        private static readonly string[] ConsoleLibraries =
        {
            "Party.dll", "PlayFabCore.dll", "PlayFabGameSave.dll", "PlayFabMultiplayer.dll", "PlayFabServices.dll",
        };

        private static readonly Regex EditionText = new Regex("^[0-9]{6}$", RegexOptions.CultureInvariant);

        private readonly string _projectRoot;
        private readonly bool _console;

        private GdkEditionCheck(string projectRoot, bool console, string edition, bool validated)
        {
            _projectRoot = projectRoot;
            _console = console;
            Edition = edition;
            Validated = validated;
        }

        /// <summary>The edition that the build uses, as six digits, or empty when the check cannot read it.</summary>
        public string Edition { get; }

        /// <summary>True when the build uses the validated edition.</summary>
        public bool Validated { get; }

        /// <summary>Checks the edition of a PC build.</summary>
        /// <param name="commandLine">The arguments of the Editor, which may hold <see cref="Option"/>.</param>
        /// <param name="projectRoot">The folder of the Unity project, the root of the repository.</param>
        /// <param name="problems">Gets each problem, with the steps that fix it.</param>
        public static GdkEditionCheck ForWindows(
            IReadOnlyList<string> commandLine,
            string projectRoot,
            ICollection<string> problems)
        {
            string validated = ValidatedEdition(projectRoot, problems);
            string used = ReadTracker(File.Exists(Path.Combine(projectRoot, TrackerPath))
                ? File.ReadAllText(Path.Combine(projectRoot, TrackerPath))
                : string.Empty);

            if (used.Length == 0)
            {
                problems.Add(
                    $"{TrackerPath} is missing or names no GDK edition. Fix: close the Unity Editor, run "
                    + $"git restore {TrackerPath}, open the project in the Editor, and build again.");
            }

            string otherEdition =
                $"{TrackerPath} names GDK edition {used}, not the validated edition {validated}. The PlayFab SDK "
                + $"changes the file when edition {validated} is not installed. Fix: install GDK edition {validated} "
                + $"with its PC parts if it is missing ({ReleasesUrl}). Close the Unity Editor, run git restore "
                + $"{TrackerPath}, and run {SetupScript}, which lists the libraries to delete. To build with edition "
                + $"{used} on purpose, add {Option} {used} ({PcDoc}).";
            return Finish(commandLine, projectRoot, false, used, TrackerPath, validated, otherEdition, problems);
        }

        /// <summary>Checks the edition of a console build.</summary>
        /// <param name="commandLine">The arguments of the Editor, which may hold <see cref="Option"/>.</param>
        /// <param name="projectRoot">The folder of the Unity project, the root of the repository.</param>
        /// <param name="target">The console, which names the override file of its module.</param>
        /// <param name="problems">Gets each problem, with the steps that fix it.</param>
        public static GdkEditionCheck ForConsole(
            IReadOnlyList<string> commandLine,
            string projectRoot,
            ConsoleTarget target,
            ICollection<string> problems)
        {
            string validated = ValidatedEdition(projectRoot, problems);
            string overridePath = Path.Combine(projectRoot, target.EditionOverrideFile);
            string used;
            string source;
            string otherEdition;
            const string Reset = "run tools/console-overlay/Disable-ConsoleOverlay.ps1, then Enable-ConsoleOverlay.ps1 "
                + "without -GdkEdition";

            if (File.Exists(overridePath))
            {
                source = target.EditionOverrideFile;
                used = EditionOrEmpty(File.ReadAllText(overridePath).Trim());
                if (used.Length == 0)
                {
                    problems.Add($"{source} names no GDK edition. Fix: {Reset}.");
                }

                otherEdition = $"{source} names GDK edition {used}, not the validated edition {validated}. Fix: "
                    + $"{Reset}. To build with edition {used} on purpose, add {Option} {used} ({ConsoleDoc}).";
            }
            else
            {
                source = $"moduleEdition in {OverlayDefinitionPath}";
                used = ModuleEdition(projectRoot, problems);
                otherEdition = $"The console module asks for GDK edition {used} ({source}), not the validated "
                    + $"edition {validated}. Fix: use the console packages of edition {validated}, and set "
                    + $"moduleEdition to {validated}. To build with edition {used} on purpose, add {Option} {used} "
                    + $"({ConsoleDoc}).";
            }

            return Finish(commandLine, projectRoot, true, used, source, validated, otherEdition, problems);
        }

        /// <summary>
        /// Checks that each GDK library that the PlayFab SDK needs is in the project, and that each library there is
        /// the file of the edition. Gives the SHA-256 of each library that is there.
        /// </summary>
        /// <param name="problems">Gets each problem, with the steps that fix it.</param>
        public GdkLibraryRecord[] CheckLibraries(ICollection<string> problems)
        {
            string relative = _console ? ConsolePluginPath : GdkConstants.TargetGdkPluginPath;
            string[] required = _console ? ConsoleLibraries : GdkConstants.RequiredGdkBinaries;
            string folder = Path.Combine(_projectRoot, relative);
            string reopen = _console
                ? "open the project in the Unity Editor with the console's build target active"
                : "open the project in the Unity Editor";
            string? sourceFolder = Edition.Length == 0 ? null : EditionLibraryFolder(Edition, _console);

            if (Edition.Length > 0 && sourceFolder is null)
            {
                string parts = _console ? "XBOX extensions (the GXDK)" : "PC parts (the GRDK)";
                problems.Add(
                    $"GDK edition {Edition} is not installed with its {parts}, so the build cannot check the "
                    + $"libraries in {relative}. Fix: install GDK edition {Edition} with its {parts} ({ReleasesUrl}).");
            }

            var records = new List<GdkLibraryRecord>();
            var missing = new List<string>();
            var stale = new List<string>();

            foreach (string name in required)
            {
                if (!File.Exists(Path.Combine(folder, name)))
                {
                    missing.Add(name);
                }
            }

            string[] present = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.dll") : Array.Empty<string>();
            Array.Sort(present, StringComparer.OrdinalIgnoreCase);
            foreach (string path in present)
            {
                string name = Path.GetFileName(path);
                string hash = Sha256(path);
                records.Add(new GdkLibraryRecord(name, hash));
                string original = sourceFolder is null ? string.Empty : Path.Combine(sourceFolder, name);
                if (original.Length > 0 && File.Exists(original) && Sha256(original) != hash)
                {
                    stale.Add(name);
                }
            }

            if (missing.Count > 0)
            {
                problems.Add(
                    $"{missing.Count} GDK libraries are missing from {relative}: {string.Join(", ", missing)}. The "
                    + "PlayFab SDK copies them when the Unity Editor opens the project, but not in batch mode with "
                    + $"-quit. Fix: {reopen}, wait until the import ends, close the Editor, and build again.");
            }

            if (stale.Count > 0)
            {
                problems.Add(
                    $"{stale.Count} GDK libraries in {relative} are not the files of GDK edition {Edition}: "
                    + $"{string.Join(", ", stale)}. The PlayFab SDK copies a library only when it is missing, so these "
                    + $"stay from another edition. Fix: close the Unity Editor, delete these files from {relative}, "
                    + $"{reopen}, wait until the import ends, and close the Editor. Then run {SetupScript}.");
            }

            return records.ToArray();
        }

        /// <summary>
        /// Checks the libraries too, and logs each problem as a warning, for a development build.
        /// </summary>
        /// <param name="logName">The name of the build method in the log.</param>
        /// <param name="problems">The problems that the check of the edition found.</param>
        public void WarnForDevelopment(string logName, List<string> problems)
        {
            CheckLibraries(problems);
            foreach (string problem in problems)
            {
                Debug.LogWarning($"{logName}: {problem} A release build refuses this.");
            }
        }

        private static GdkEditionCheck Finish(
            IReadOnlyList<string> commandLine,
            string projectRoot,
            bool console,
            string used,
            string source,
            string validated,
            string otherEdition,
            ICollection<string> problems)
        {
            string chosen = OptionValue(commandLine, problems);
            bool known = used.Length > 0 && validated.Length > 0;

            if (known && used != validated && chosen.Length == 0)
            {
                problems.Add(otherEdition);
            }

            if (used.Length > 0 && chosen.Length > 0 && chosen != used)
            {
                problems.Add(
                    $"{Option} names GDK edition {chosen}, but the build uses edition {used} ({source}). Fix: pass "
                    + $"{Option} {used}, or remove {Option} and build with the validated edition {validated}.");
            }

            return new GdkEditionCheck(projectRoot, console, used, known && used == validated);
        }

        // The edition of GdkEdition.json in the commit at HEAD, or empty after a problem.
        private static string ValidatedEdition(string projectRoot, ICollection<string> problems)
        {
            string? text = SourceCommit.ReadAtHead(projectRoot, TrackerPath, out string problem);
            string edition = ReadTracker(text ?? string.Empty);
            if (edition.Length == 0)
            {
                string why = text is null ? $" {problem}" : string.Empty;
                problems.Add(
                    $"The commit at HEAD has no {TrackerPath} with a GDK edition, so the build cannot tell the "
                    + $"validated edition.{why} Fix: build from a commit of NetRumble that has the file.");
            }

            return edition;
        }

        // The edition that the console module asks for, from the definition of the console overlay.
        private static string ModuleEdition(string projectRoot, ICollection<string> problems)
        {
            string path = Path.Combine(projectRoot, OverlayDefinitionPath);
            string edition = string.Empty;
            if (File.Exists(path))
            {
                edition = EditionOrEmpty(
                    JsonUtility.FromJson<OverlayDefinition>(File.ReadAllText(path))?.gdkEditionOverride?.moduleEdition);
            }

            if (edition.Length == 0)
            {
                problems.Add(
                    $"{OverlayDefinitionPath} names no moduleEdition, so the build cannot tell the console edition. "
                    + $"Fix: run git restore {OverlayDefinitionPath}.");
            }

            return edition;
        }

        // The value after Option, or empty when the command line has no Option.
        private static string OptionValue(IReadOnlyList<string> commandLine, ICollection<string> problems)
        {
            string value = string.Empty;
            int count = 0;

            for (int i = 0; i < commandLine.Count; i++)
            {
                if (string.Equals(commandLine[i], Option, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                    value = i + 1 < commandLine.Count ? commandLine[i + 1] : string.Empty;
                }
            }

            if (count > 1)
            {
                problems.Add($"The command line has {Option} {count} times. Name one GDK edition.");
                return string.Empty;
            }

            if (count == 1 && EditionOrEmpty(value).Length == 0)
            {
                problems.Add($"{Option} needs a GDK edition of six digits after it, such as 260400.");
                return string.Empty;
            }

            return value;
        }

        private static string ReadTracker(string json)
        {
            if (json.Trim().Length == 0)
            {
                return string.Empty;
            }

            try
            {
                int edition = JsonUtility.FromJson<Tracker>(json)?.GdkEdition ?? 0;
                return edition > 0 ? EditionOrEmpty(edition.ToString(CultureInfo.InvariantCulture)) : string.Empty;
            }
            catch (ArgumentException)
            {
                return string.Empty;
            }
        }

        private static string EditionOrEmpty(string? text)
            => text != null && EditionText.IsMatch(text) ? text : string.Empty;

        // The folder of the edition's libraries: windows\bin\x64 for a PC, or xbox\bin\x64 for a console.
        private static string? EditionLibraryFolder(string edition, bool console)
        {
            string bin = console ? @"xbox\bin\x64" : @"windows\bin\x64";
            foreach (string part in new[] { "GRDK", "GXDK" })
            {
                try
                {
                    using (RegistryKey? roots =
                        Registry.LocalMachine.OpenSubKey($@"{EditionsKey}\{edition}\{part}\Installed Roots"))
                    {
                        string root = roots?.GetValue("GDKInstallPath") as string ?? string.Empty;
                        string folder = root.Length == 0 ? string.Empty : Path.Combine(root, edition, bin);
                        if (folder.Length > 0 && Directory.Exists(folder))
                        {
                            return folder;
                        }
                    }
                }
                catch (Exception failure) when (failure is SecurityException
                    || failure is IOException
                    || failure is UnauthorizedAccessException)
                {
                    return null;
                }
            }

            return null;
        }

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        // The fields of GdkEdition.json that JsonUtility reads.
        [Serializable]
        private sealed class Tracker
        {
            public int GdkEdition;
        }

        // The fields of the console overlay's definition that JsonUtility reads.
        [Serializable]
        private sealed class OverlayDefinition
        {
            public EditionOverride? gdkEditionOverride;
        }

        [Serializable]
        private sealed class EditionOverride
        {
            public string moduleEdition = string.Empty;
        }
    }

    /// <summary>A GDK library of a build, with the SHA-256 of the file, for the build manifest.</summary>
    [Serializable]
    internal sealed class GdkLibraryRecord
    {
#pragma warning disable CS0414 // JsonUtility reads these fields.
        [SerializeField] private string name;
        [SerializeField] private string sha256;
#pragma warning restore CS0414

        public GdkLibraryRecord(string name, string sha256)
        {
            this.name = name;
            this.sha256 = sha256;
        }
    }
}
