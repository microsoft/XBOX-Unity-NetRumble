// The outcome lines of the player's saves: the folder, reads, writes, commits and releases.
#nullable enable

using NetRumble.Adapters.Xbox;
using NetRumble.Platform.Storage;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the reports of the player's saves into outcome lines,
    /// through <see cref="OutcomeLog"/>. Each method writes the line of one report.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lines name a save by its fixed name, such as <c>profile</c>, and say whether Godot NetRumble's
    /// subfolder is there. They never hold a path, because the path of the save folder holds the player's IDs,
    /// and never the content of a save.
    /// </para>
    /// </remarks>
    internal static class SaveOutcomes
    {
        private const string Area = "saves";

        /// <summary>The end of one preparation of the save folder.</summary>
        public static void FolderEnded(SaveFolderEnd end)
        {
            switch (end.Outcome)
            {
                case SaveFolderOutcome.Ready when end.GodotFolderFound is { } found:
                    OutcomeLog.Write(
                        Area,
                        "folder",
                        "ready",
                        OutcomeFact.Word("godot-folder", found ? "found" : "not-found"));
                    return;

                case SaveFolderOutcome.Ready:
                    OutcomeLog.Write(Area, "folder", "ready");
                    return;

                case SaveFolderOutcome.Abandoned:
                    OutcomeLog.Write(Area, "folder", "abandoned");
                    return;

                default:
                    WriteFailedFolder(end);
                    return;
            }
        }

        /// <summary>
        /// The end of one read or write: worked for a save that is there or not there yet, failed,
        /// or canceled when the saves are no longer bound to the player. The status gives the exact answer.
        /// </summary>
        public static void FileEnded(SaveFileEnd end)
        {
            var step = end.Access == SaveAccess.Read ? "load" : "write";
            OutcomeLog.Write(Area, step, OutcomeOf(end.Status), FileFact(end.File), StatusFact(end.Status));
        }

        /// <summary>A release ended the binding of the saves or a preparation that ran.</summary>
        public static void Released() => OutcomeLog.Write(Area, "release", "worked");

        /// <summary>
        /// The game committed the saves while the player's account was still signed in:
        /// at the start of a sign-out, at a suspend or at the quit. The count says how many saves the commit wrote:
        /// the game writes the settings when they change, so a commit often has nothing left to write.
        /// </summary>
        public static void Committed(int writtenFiles)
            => OutcomeLog.Write(Area, "commit", "worked", OutcomeFact.Count("files", writtenFiles));

        /// <summary>
        /// A write of the commit failed, so a change of the player's data is not in the saves.
        /// The count says how many saves the commit wrote.
        /// </summary>
        public static void CommitFailed(int writtenFiles)
            => OutcomeLog.Write(Area, "commit", "failed", OutcomeFact.Count("files", writtenFiles));

        /// <summary>
        /// The end of the saves at the end of the game, with the folder calls that have not called back.
        /// </summary>
        public static void ShutDown(int runningFolderCalls)
            => OutcomeLog.Write(Area, "shutdown", "done", OutcomeFact.Count("folder-calls", runningFolderCalls));

        // A save that is there, or not there yet, worked; the saves no longer bound to the player canceled the call.
        private static string OutcomeOf(SaveStatus status) => status switch
        {
            SaveStatus.Ok or SaveStatus.Missing => "worked",
            SaveStatus.Stale => "canceled",
            _ => "failed",
        };

        /// <summary>
        /// The fact that names a save, such as <c>file=profile</c>.
        /// The lines of the cloud copy of the saves name a save with it too.
        /// </summary>
        public static OutcomeFact FileFact(SaveFile file)
            => OutcomeFact.Word("file", OutcomeLog.WordOf(file.ToString()));

        private static OutcomeFact StatusFact(SaveStatus status) => OutcomeFact.Name("status", status.ToString());

        private static void WriteFailedFolder(SaveFolderEnd end)
        {
            var reason = OutcomeFact.Word("reason", OutcomeLog.WordOf(end.Problem.ToString()));

            if (end.Code == 0)
            {
                OutcomeLog.Write(Area, "folder", "failed", reason);
                return;
            }

            OutcomeLog.Write(Area, "folder", "failed", reason, OutcomeFact.Code(end.Code));
        }
    }
}
