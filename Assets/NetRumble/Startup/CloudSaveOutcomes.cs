// The outcome lines of the cloud copy of the player's saves: its start, each PlayFab user data request, each copy step.
#nullable enable

using NetRumble.Adapters.PlayFab;
using NetRumble.Game.Profile;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome lines of the cloud copy of the player's saves through <see cref="OutcomeLog"/>:
    /// the start, the end of each read and write of the PlayFab user data, and each step of the copy of a save.
    /// </summary>
    /// <remarks>
    /// A line names a save by its fixed name, such as <c>profile</c>, and gives counts of bytes,
    /// fixed words, a platform status, and the PlayFab adapter's error code with its HRESULT. It never holds a key,
    /// a payload, a name or an ID.
    /// </remarks>
    internal static class CloudSaveOutcomes
    {
        private const string Area = "cloud-saves";

        /// <summary>
        /// The start of the cloud copy, after the PlayFab adapter's own start.
        /// <c>off</c>, the default, when NetRumble's settings asset turns the feature off;
        /// <c>unavailable</c> when the PlayFab adapter or its sign-in does not run. Neither is a failure.
        /// </summary>
        public static void Started(CloudSaveStart start)
        {
            switch (start.Outcome)
            {
                case CloudSaveStartOutcome.Worked:
                    OutcomeLog.Write("startup", "cloud-saves", "worked");
                    return;

                case CloudSaveStartOutcome.Off:
                    OutcomeLog.Write("startup", "cloud-saves", "off");
                    return;

                case CloudSaveStartOutcome.Unavailable:
                    OutcomeLog.Write("startup", "cloud-saves", "unavailable");
                    return;
            }

            if (start.KitError is { } kitError)
            {
                OutcomeLog.Write(
                    "startup",
                    "cloud-saves",
                    "failed",
                    OutcomeFact.Status(start.Status),
                    OutcomeFact.Name("kit", kitError),
                    OutcomeFact.Code(start.Code));
                return;
            }

            OutcomeLog.Write("startup", "cloud-saves", "failed", OutcomeFact.Status(start.Status));
        }

        /// <summary>
        /// A read or a write of the PlayFab user data ended: worked with its size,
        /// refused when too large, canceled by a sign-out or a new sign-in, or failed with its reason.
        /// </summary>
        public static void RequestEnded(CloudSaveEnd end)
        {
            var step = end.Access == CloudSaveAccess.Read ? "read" : "write";
            var file = SaveOutcomes.FileFact(end.File);

            if (end.Status == PlatformStatus.Ok)
            {
                if (end.Access == CloudSaveAccess.Read)
                {
                    OutcomeLog.Write(
                        Area,
                        step,
                        "worked",
                        file,
                        OutcomeFact.Word("found", end.Found ? "yes" : "no"),
                        OutcomeFact.Count("bytes", end.Bytes));
                    return;
                }

                OutcomeLog.Write(Area, step, "worked", file, OutcomeFact.Count("bytes", end.Bytes));
                return;
            }

            switch (end.Problem)
            {
                case CloudSaveProblem.TooLarge:
                    OutcomeLog.Write(
                        Area,
                        step,
                        "refused",
                        file,
                        OutcomeFact.Word("reason", "too-large"),
                        OutcomeFact.Count("bytes", end.Bytes));
                    return;

                case CloudSaveProblem.NotBase64:
                    OutcomeLog.Write(
                        Area,
                        step,
                        "failed",
                        file,
                        OutcomeFact.Status(end.Status),
                        OutcomeFact.Word("reason", "not-base64"));
                    return;
            }

            var outcome = end.Status == PlatformStatus.Canceled ? "canceled" : "failed";

            if (end.KitError is { } kitError)
            {
                OutcomeLog.Write(
                    Area,
                    step,
                    outcome,
                    file,
                    OutcomeFact.Status(end.Status),
                    OutcomeFact.Name("kit", kitError),
                    OutcomeFact.Code(end.Code));
                return;
            }

            OutcomeLog.Write(Area, step, outcome, file, OutcomeFact.Status(end.Status));
        }

        /// <summary>
        /// A step of the copy of one save ended: what the save did with its copy, or why the copy of the save stopped.
        /// </summary>
        public static void CopyEnded(CloudCopyEnd end)
            => OutcomeLog.Write(
                Area,
                "sync",
                OutcomeLog.WordOf(end.Outcome.ToString()),
                SaveOutcomes.FileFact(end.File));
    }
}
