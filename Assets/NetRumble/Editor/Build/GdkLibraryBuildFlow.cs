// The batch flow of the build methods: the checks, the wait for the GDK and search indexes, the build, and the exit.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The batch flow of a NetRumble player build: the checks of the command line and
    /// of the build, the wait for the GDK libraries and for Unity Search's indexes, the build, and
    /// the end of the Editor with the result.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unity's GDK package and the PlayFab SDK's Editor tool copy the GDK libraries into
    /// Assets/Plugins/GDK from the Editor's update loop, which a batch launch reaches only after
    /// its -executeMethod method has returned, and Unity Search indexes the project from that loop
    /// (<see cref="GdkLibraryWait"/>). So the method of a build starts this flow and returns. The
    /// wait runs in the loop, then the flow calls the build, and it ends the Editor: with 0 when
    /// the player is built, and with 1 when the build is refused or fails. -quit ends the Editor
    /// before that loop, with no player and no failing exit code, so the flow refuses a command
    /// line with -quit.
    /// </para>
    /// <para>
    /// A reload of the scripts during the wait clears every static field. The stage and the start
    /// of the wait stay in the Editor's session, under the keys of the build, so each build method
    /// resumes its own wait from an InitializeOnLoadMethod with <see cref="ResumeAfterReload"/>.
    /// </para>
    /// <para>
    /// The flow of a console build (<see cref="ForConsole"/>) waits in the same way, but for the console
    /// copies of the PlayFab SDK's libraries in Assets/Plugins/ConsoleGDK, not for the Windows libraries
    /// (<see cref="GdkLibraryWait.BeginForConsole"/>).
    /// </para>
    /// </remarks>
    internal sealed class GdkLibraryBuildFlow
    {
        private const string QuitOption = "-quit";
        private const string WaitingStage = "waiting-for-gdk-libraries";
        private const string WindowsLibraries = "the GDK libraries in Assets/Plugins/GDK";
        private const string ConsoleLibraries = "the GDK libraries in Assets/Plugins/GDK and Assets/Plugins/ConsoleGDK";
        private const string PartyLibrary = "Party.dll";
        private const string MissingPartyProblem =
            "Assets/Plugins/GDK has no Party.dll after the wait for the GDK libraries. "
                + "The player needs it for PlayFab Party. "
                + "The PlayFab SDK's Editor tool copies it from the GDK only when Unity's GDK Discovery works. "
                + "A GDK edition with no GRDK registry key, such as GDK 2610 in its default layout, stops Discovery. "
                + "Opt into the legacy layout when reinstalling that edition to add the GRDK key, "
                + "or uninstall it. Then build again.";
        private const string MissingLibraryPointer =
            "docs/troubleshooting.md, \"Discovery throws a null reference when the Editor opens\", "
                + "gives the cause and the fix.";

        private readonly string _logName;
        private readonly string _stageKey;
        private readonly string _startKey;
        private readonly Func<IReadOnlyList<string>, bool> _build;
        private readonly Action<string, double, string, Action<GdkLibraryWaitEnd>> _beginWait;
        private readonly string _libraries;
        private readonly Action<ICollection<string>> _checkLibraries;

        /// <summary>The flow of one build method.</summary>
        /// <param name="logName">The name of the build in the log, such as "NetRumble release build".</param>
        /// <param name="sessionKey">The first part of the build's keys
        /// in the Editor's session, one for each build method.</param>
        /// <param name="build">Checks again and builds after the wait. It gets the command line,
        /// logs each problem itself, and returns true when the player is built.</param>
        public GdkLibraryBuildFlow(string logName, string sessionKey, Func<IReadOnlyList<string>, bool> build)
            : this(logName, sessionKey, build, GdkLibraryWait.Begin, WindowsLibraries, CheckWindowsLibraries)
        {
        }

        private GdkLibraryBuildFlow(
            string logName,
            string sessionKey,
            Func<IReadOnlyList<string>, bool> build,
            Action<string, double, string, Action<GdkLibraryWaitEnd>> beginWait,
            string libraries,
            Action<ICollection<string>> checkLibraries)
        {
            _logName = logName;
            _stageKey = sessionKey + ".Stage";
            _startKey = sessionKey + ".WaitStart";
            _build = build;
            _beginWait = beginWait;
            _libraries = libraries;
            _checkLibraries = checkLibraries;
        }

        /// <summary>
        /// The flow of a console build method, whose wait asks for the console
        /// libraries of the PlayFab SDK, not for the Windows GDK libraries.
        /// </summary>
        /// <param name="logName">The name of the build in the log, such as "NetRumble console release build".</param>
        /// <param name="sessionKey">The first part of the build's keys
        /// in the Editor's session, one for each build method.</param>
        /// <param name="build">Checks again and builds after the wait,
        /// as for <see cref="GdkLibraryBuildFlow(string, string, Func{IReadOnlyList{string}, bool})"/>.</param>
        public static GdkLibraryBuildFlow ForConsole(
            string logName,
            string sessionKey,
            Func<IReadOnlyList<string>, bool> build)
            => new GdkLibraryBuildFlow(
                logName,
                sessionKey,
                build,
                GdkLibraryWait.BeginForConsole,
                ConsoleLibraries,
                _ => { });

        /// <summary>
        /// Checks the command line and the build, then starts the wait. After a problem, it logs
        /// every problem at once and ends the Editor with 1.
        /// </summary>
        /// <param name="check">Adds each problem of the build to the list,
        /// and returns the name of the output folder, or null when it has none.</param>
        /// <param name="pointer">The sentence that names the document that explains the settings of the build.</param>
        public void Start(Func<IReadOnlyList<string>, ICollection<string>, string?> check, string pointer)
        {
            try
            {
                string[] commandLine = Environment.GetCommandLineArgs();
                var problems = new List<string>();

                if (HasOption(commandLine, QuitOption))
                {
                    problems.Add(
                        "The command line has -quit, which ends the Editor before the wait for the GDK libraries. "
                            + "Leave it out: the method ends the Editor itself.");
                }

                string? outputName = check(commandLine, problems);

                if (outputName is null || problems.Count > 0)
                {
                    Debug.LogError(BuildProblemText.Describe(_logName, "refused", problems, pointer));
                    EditorApplication.Exit(1);
                    return;
                }

                double now = EditorApplication.timeSinceStartup;
                SessionState.SetString(_stageKey, WaitingStage);
                SessionState.SetFloat(_startKey, (float)now);
                Debug.Log(
                    $"{_logName}: the checks pass. The method waits in the Editor's update loop until {_libraries} stay the same for {GdkLibraryWait.SettleSeconds} s and Unity Search's indexes are ready, then it builds into {outputName}.");
                _beginWait(LibrariesFolder(), now, _logName, AfterWait);
            }
            catch (Exception failure)
            {
                // Whatever stops the build, the batch run must end with a failing exit code.
                Debug.LogException(failure);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Resumes the wait of this build after a reload of the scripts.
        /// It does nothing when no wait of this build runs in the Editor's session.
        /// </summary>
        public void ResumeAfterReload()
        {
            if (!string.Equals(SessionState.GetString(_stageKey, string.Empty), WaitingStage, StringComparison.Ordinal))
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            Debug.Log($"{_logName}: the scripts reloaded during the wait for the GDK libraries, so the wait goes on.");
            _beginWait(LibrariesFolder(), SessionState.GetFloat(_startKey, (float)now), _logName, AfterWait);
        }

        private static bool HasOption(IReadOnlyList<string> commandLine, string option)
        {
            foreach (string argument in commandLine)
            {
                if (string.Equals(argument, option, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        // The Editor's Application.dataPath is the project's Assets folder.
        private static string LibrariesFolder() => Path.Combine(Application.dataPath, "Plugins", "GDK");

        private static void CheckWindowsLibraries(ICollection<string> problems)
        {
            if (!File.Exists(Path.Combine(LibrariesFolder(), PartyLibrary)))
            {
                problems.Add(MissingPartyProblem);
            }
        }

        private bool LibrariesComplete()
        {
            var problems = new List<string>();
            _checkLibraries(problems);

            if (problems.Count == 0)
            {
                return true;
            }

            Debug.LogError(
                BuildProblemText.Describe(_logName, "refused after the wait", problems, MissingLibraryPointer));
            return false;
        }

        private void AfterWait(GdkLibraryWaitEnd end)
        {
            SessionState.EraseString(_stageKey);
            SessionState.EraseFloat(_startKey);
            bool built = false;

            try
            {
                if (end == GdkLibraryWaitEnd.Ready)
                {
                    built = LibrariesComplete() && _build(Environment.GetCommandLineArgs());
                }
                else
                {
                    Debug.LogError(StopText(end));
                }
            }
            catch (Exception failure)
            {
                Debug.LogException(failure);
            }

            EditorApplication.Exit(built ? 0 : 1);
        }

        // The error line of a wait that did not end with Ready.
        private string StopText(GdkLibraryWaitEnd end) => end switch
        {
            GdkLibraryWaitEnd.CompileFailed
                => $"{_logName}: stopped, because the scripts do not compile. The log above has the errors.",
            GdkLibraryWaitEnd.SearchIndexNotReady
                => $"{_logName}: stopped, because Unity Search's index of the project was not ready within {GdkLibraryWait.TimeoutSeconds} s. Unity's asset import workers make that index in a new worktree, and a build that ends while a worker imports fails, because Unity stops the worker by force. The log above names the index.",
            _
                => $"{_logName}: stopped, because {_libraries} were not ready within {GdkLibraryWait.TimeoutSeconds} s. Unity's GDK package and the PlayFab SDK's Editor tool copy them, and the log above says why they did not. "
                    + "Run tools/gdk-setup/Test-GdkSetup.ps1, with -Console for a console build, "
                    + "and do the steps of each warning. "
                    + "When the log above has a null reference in GdkRegistryData, " + MissingLibraryPointer,
        };
    }
}
