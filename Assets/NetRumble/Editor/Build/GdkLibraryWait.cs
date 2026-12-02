// The wait of a player build in the Editor's update loop, until the GDK libraries and Unity Search's indexes are ready.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>How the wait for the GDK libraries ended.</summary>
    internal enum GdkLibraryWaitEnd
    {
        /// <summary>The libraries are there, and they stayed the same while the Editor was idle.</summary>
        Ready,

        /// <summary>The libraries were not ready in time.</summary>
        TimedOut,

        /// <summary>The libraries were there, but an index of Unity Search was not ready in time.</summary>
        SearchIndexNotReady,

        /// <summary>The scripts of the project do not compile.</summary>
        CompileFailed,
    }

    /// <summary>
    /// EDITOR ONLY. Waits in the Editor's update loop until the GDK libraries in the project's
    /// Assets/Plugins/GDK folder are there and stay the same, and Unity Search's indexes are ready,
    /// then reports the end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unity's GDK package and the PlayFab SDK's Editor tool copy the GDK libraries into
    /// Assets/Plugins/GDK, and both start that copy from the Editor's update loop. A batch launch
    /// reaches that loop only after its -executeMethod method has returned, so a player that the
    /// method built at once could lack the libraries, for example in a new worktree.
    /// </para>
    /// <para>
    /// Unity Search starts to index the project from the same loop. In a new worktree, Unity's asset
    /// import workers make that first index, and a build that ends while a worker imports fails
    /// (<see cref="SearchIndexState"/>). So the wait counts an index that is not ready as work of the
    /// Editor.
    /// </para>
    /// <para>
    /// The wait looks twice a second. It ends with Ready when the folder holds GdkEdition.json and
    /// at least one library, and has stayed the same for 15 seconds while the Editor neither
    /// compiled, imported nor indexed. It ends with CompileFailed when the scripts do not compile.
    /// After 600 seconds, it ends with SearchIndexNotReady when the libraries are there but an index
    /// is not ready, and with TimedOut otherwise. The limit leaves room for the first index of a new
    /// worktree, which comes on top of the copy of the libraries.
    /// </para>
    /// <para>
    /// A console player holds none of these Windows libraries. So the wait of a console build
    /// (<see cref="BeginForConsole"/>) asks for the console libraries instead: at least one library in
    /// the folder ConsoleGDK beside Assets/Plugins/GDK, where the PlayFab SDK's Editor tool copies the
    /// console builds of the PlayFab and Party libraries (SDK patch 9). Both folders must stay the
    /// same, and the indexes must be ready.
    /// </para>
    /// </remarks>
    internal sealed class GdkLibraryWait
    {
        /// <summary>How long the libraries must stay the same, in seconds.</summary>
        public const double SettleSeconds = 15.0;

        /// <summary>How long the wait lasts at most, in seconds.</summary>
        public const double TimeoutSeconds = 600.0;

        private const double LookIntervalSeconds = 0.5;
        private const string EditionFileName = "GdkEdition.json";

        // The folder of the console copies, beside Assets/Plugins/GDK: TargetGdkConsolePluginPath of SDK patch 9.
        internal const string ConsoleFolderName = "ConsoleGDK";

        private readonly string _folder;
        private readonly string? _consoleFolder;
        private readonly double _startedAt;
        private readonly string _logName;
        private readonly Action<GdkLibraryWaitEnd> _onEnd;
        private string _lastSnapshot = string.Empty;
        private string _indexesNotReady = string.Empty;
        private bool _indexReadFailed;
        private double _unchangedSince;
        private double _nextLookAt;

        private GdkLibraryWait(
            string folder,
            string? consoleFolder,
            double startedAt,
            string logName,
            Action<GdkLibraryWaitEnd> onEnd)
        {
            _folder = folder;
            _consoleFolder = consoleFolder;
            _startedAt = startedAt;
            _logName = logName;
            _onEnd = onEnd;
            _unchangedSince = EditorApplication.timeSinceStartup;
        }

        private enum EditorWork
        {
            Idle,
            Busy,
            Indexing,
            CompileFailed,
        }

        /// <summary>Starts a wait in the Editor's update loop.</summary>
        /// <param name="folder">The full path of the project's Assets/Plugins/GDK folder.</param>
        /// <param name="startedAt">The start of the wait, in the Editor's
        /// seconds since its start. A resumed wait keeps its start.</param>
        /// <param name="logName">The name of the build in the log line of the end,
        /// such as "NetRumble release build".</param>
        /// <param name="onEnd">Gets the end of the wait, once.</param>
        public static void Begin(string folder, double startedAt, string logName, Action<GdkLibraryWaitEnd> onEnd)
        {
            var wait = new GdkLibraryWait(folder, null, startedAt, logName, onEnd);
            EditorApplication.update += wait.Look;
        }

        /// <summary>
        /// Starts the wait of a console build in the Editor's update loop: as <see cref="Begin"/>, but the libraries
        /// that must be there are the console copies of the PlayFab SDK's Editor tool, in the folder ConsoleGDK beside
        /// <paramref name="folder"/>. The Windows libraries need not be there.
        /// </summary>
        /// <param name="folder">The full path of the project's Assets/Plugins/GDK folder.</param>
        /// <param name="startedAt">The start of the wait, in the Editor's
        /// seconds since its start. A resumed wait keeps its start.</param>
        /// <param name="logName">The name of the build in the log line of the end,
        /// such as "NetRumble console release build".</param>
        /// <param name="onEnd">Gets the end of the wait, once.</param>
        public static void BeginForConsole(
            string folder,
            double startedAt,
            string logName,
            Action<GdkLibraryWaitEnd> onEnd)
        {
            string consoleFolder = Path.Combine(Path.GetDirectoryName(folder) ?? folder, ConsoleFolderName);
            var wait = new GdkLibraryWait(folder, consoleFolder, startedAt, logName, onEnd);
            EditorApplication.update += wait.Look;
        }

        // The end of the wait after one look, or null to look again. It reads nothing and changes nothing.
        private static GdkLibraryWaitEnd? EndAfter(
            double waitedSeconds,
            double unchangedSeconds,
            EditorWork work,
            bool librariesThere)
        {
            if (work == EditorWork.CompileFailed)
            {
                return GdkLibraryWaitEnd.CompileFailed;
            }

            if (waitedSeconds > TimeoutSeconds)
            {
                return librariesThere && work == EditorWork.Indexing
                    ? GdkLibraryWaitEnd.SearchIndexNotReady
                    : GdkLibraryWaitEnd.TimedOut;
            }

            bool settled = work == EditorWork.Idle && librariesThere && unchangedSeconds >= SettleSeconds;
            return settled ? GdkLibraryWaitEnd.Ready : (GdkLibraryWaitEnd?)null;
        }

        private static EditorWork CurrentWork(bool indexesReady)
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return EditorWork.Busy;
            }

            if (EditorUtility.scriptCompilationFailed)
            {
                return EditorWork.CompileFailed;
            }

            return indexesReady ? EditorWork.Idle : EditorWork.Indexing;
        }

        // The names and the sizes of the files of the folder, in order,
        // whether it holds GdkEdition.json, and its count of libraries.
        private static (string Text, bool Edition, int Libraries) Snapshot(string folder)
        {
            try
            {
                if (!Directory.Exists(folder))
                {
                    return ("no folder", false, 0);
                }

                string[] files = Directory.GetFiles(folder);
                Array.Sort(files, StringComparer.Ordinal);
                var text = new StringBuilder();
                bool edition = false;
                int libraries = 0;

                foreach (string file in files)
                {
                    string name = Path.GetFileName(file);

                    if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    edition |= string.Equals(name, EditionFileName, StringComparison.OrdinalIgnoreCase);
                    libraries += name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                    text.Append(name).Append(':')
                        .Append(new FileInfo(file).Length.ToString(CultureInfo.InvariantCulture)).Append(
                        ';');
                }

                return (text.ToString(), edition, libraries);
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                // A tool writes the folder now. The next look sees it again.
                return ("changing", false, 0);
            }
        }

        // The text of the watched folders, and whether the libraries of the build are there: the Windows libraries
        // with GdkEdition.json, or for a console build, at least one console library.
        private (string Text, bool LibrariesThere) SnapshotOfBuild()
        {
            (string text, bool edition, int libraries) = Snapshot(_folder);

            if (_consoleFolder is null)
            {
                return (text, edition && libraries > 0);
            }

            (string consoleText, _, int consoleLibraries) = Snapshot(_consoleFolder);
            return (text + " " + ConsoleFolderName + ": " + consoleText, consoleLibraries > 0);
        }

        private void Look()
        {
            double now = EditorApplication.timeSinceStartup;

            if (now < _nextLookAt)
            {
                return;
            }

            _nextLookAt = now + LookIntervalSeconds;
            IReadOnlyList<string>? indexesNotReady = ReadIndexesNotReady();

            if (indexesNotReady != null)
            {
                ReportIndexes(indexesNotReady, now);
            }

            EditorWork work = CurrentWork(indexesNotReady != null && indexesNotReady.Count == 0);
            (string text, bool librariesThere) = SnapshotOfBuild();

            if (work != EditorWork.Idle || !string.Equals(text, _lastSnapshot, StringComparison.Ordinal))
            {
                _lastSnapshot = text;
                _unchangedSince = now;
            }

            GdkLibraryWaitEnd? end = EndAfter(now - _startedAt, now - _unchangedSince, work, librariesThere);

            if (end is null)
            {
                return;
            }

            EditorApplication.update -= Look;
            Debug.Log(
                $"{_logName}: the wait for the GDK libraries ended with {end.Value} after {(now - _startedAt).ToString("F0", CultureInfo.InvariantCulture)} s. The libraries folder holds: {_lastSnapshot}");
            _onEnd(end.Value);
        }

        // The indexes that are not ready, or null when Unity Search could not say. An exception here
        // would stop each look, and the batch Editor would never end, so the wait logs the first one
        // and counts the indexes as not ready: the wait then ends at its time limit, with the reason.
        private IReadOnlyList<string>? ReadIndexesNotReady()
        {
            try
            {
                return SearchIndexState.NotReady();
            }
            catch (Exception failure)
            {
                if (!_indexReadFailed)
                {
                    _indexReadFailed = true;
                    Debug.LogException(failure);
                    Debug.LogWarning(
                        $"{_logName}: Unity Search could not say whether its indexes are ready, so the wait counts them as not ready.");
                }

                return null;
            }
        }

        // Logs each change of the indexes that are not ready, so that the log shows when the wait
        // for Unity Search began and ended. An index that is ready at the first look gives no line.
        private void ReportIndexes(IReadOnlyList<string> indexesNotReady, double now)
        {
            string names = string.Join(", ", indexesNotReady);

            if (string.Equals(names, _indexesNotReady, StringComparison.Ordinal))
            {
                return;
            }

            _indexesNotReady = names;
            string waited = (now - _startedAt).ToString("F0", CultureInfo.InvariantCulture);

            if (indexesNotReady.Count == 0)
            {
                Debug.Log($"{_logName}: Unity Search's indexes are ready after {waited} s of the wait.");
                return;
            }

            string which = indexesNotReady.Count == 1 ? $"index {names} is" : $"indexes {names} are";
            Debug.Log(
                $"{_logName}: Unity Search's {which} not ready after {waited} s of the wait, so the wait goes on.");
        }
    }
}
