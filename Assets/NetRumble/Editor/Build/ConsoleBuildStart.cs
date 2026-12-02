// The start of a console build method: one line and exit code 1 at once when this Editor has no console build module.
#nullable enable

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace NetRumble.Editor.Build
{
    /// <summary>EDITOR ONLY. The start of a console build method.</summary>
    /// <remarks>
    /// An Editor without Unity's build module of a console cannot build that console's player. So a
    /// console build method first asks Unity for the module of the console that the command line
    /// names (<see cref="ConsoleTarget.IsModuleInstalled"/>), before any check reads the project
    /// and before the flow writes its stage into the Editor's session. Without the module, it logs
    /// one fixed line that names the module, with no stack trace, and ends the Editor with exit code
    /// 1. With the module, or when the command line names no console, the flow of the build starts,
    /// and its checks name every problem at once.
    /// </remarks>
    internal static class ConsoleBuildStart
    {
        // The line goes in as an argument, never as the format, so a brace stays text.
        private const string LineFormat = "{0}";

        /// <summary>The module check, then the checks and the wait of <paramref name="flow"/>.</summary>
        /// <param name="flow">The flow of the console build method.</param>
        /// <param name="logName">The name of the build in the log,
        /// such as "NetRumble console development build".</param>
        /// <param name="check">The checks of the build before the wait,
        /// as <see cref="GdkLibraryBuildFlow.Start"/> takes them.</param>
        /// <param name="pointer">The sentence that names the document that explains the settings of the build.</param>
        public static void Run(
            GdkLibraryBuildFlow flow,
            string logName,
            Func<IReadOnlyList<string>, ICollection<string>, string?> check,
            string pointer)
        {
            try
            {
                // A problem of the option itself waits for the checks of the flow, which name every problem at once.
                ConsoleTarget? console =
                    ConsoleTarget.FromCommandLine(Environment.GetCommandLineArgs(), new List<string>());

                if (console != null && !console.IsModuleInstalled())
                {
                    Debug.LogFormat(
                        LogType.Error,
                        LogOption.NoStacktrace,
                        null,
                        LineFormat,
                        console.MissingModuleLine(logName));
                    EditorApplication.Exit(1);
                    return;
                }
            }
            catch (Exception failure)
            {
                // Whatever stops the build, the batch run must end with a failing exit code.
                Debug.LogException(failure);
                EditorApplication.Exit(1);
                return;
            }

            flow.Start(check, pointer);
        }
    }
}
