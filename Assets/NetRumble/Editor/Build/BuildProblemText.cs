// The one message of a NetRumble build method that stops: the outcome, each problem, and where settings are explained.
#nullable enable

using System.Collections.Generic;
using System.Text;

namespace NetRumble.Editor.Build
{
    /// <summary>EDITOR ONLY. The message of a build method that refuses a build or fails after it.</summary>
    internal static class BuildProblemText
    {
        /// <summary>
        /// The message: one line with the outcome and the number of problems, each problem once, and the pointer.
        /// </summary>
        /// <param name="build">The name of the build method in the log, such as "NetRumble release build".</param>
        /// <param name="outcome">What happened, such as "refused".</param>
        /// <param name="problems">The problems, maybe with repeats.</param>
        /// <param name="pointer">The sentence that names the document that explains the settings.</param>
        public static string Describe(string build, string outcome, IEnumerable<string> problems, string pointer)
        {
            // Two checks can find the same problem, such as a game
            // configuration that cannot be read. Each one shows once.
            var distinct = new List<string>();

            foreach (string problem in problems)
            {
                if (!distinct.Contains(problem))
                {
                    distinct.Add(problem);
                }
            }

            var message = new StringBuilder();
            string count = distinct.Count == 1 ? "1 problem" : $"{distinct.Count} problems";
            message.AppendLine($"{build}: {outcome}, because of {count}.");

            foreach (string problem in distinct)
            {
                message.AppendLine("- " + problem);
            }

            message.Append(pointer);
            return message.ToString();
        }
    }
}
