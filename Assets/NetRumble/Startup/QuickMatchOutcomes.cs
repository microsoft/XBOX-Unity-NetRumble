// The outcome lines of Quick Match and match tickets: the matchmaking start, Quick Matches, group steps, ticket ends.
#nullable enable

using System.Collections.Generic;
using NetRumble.Adapters.PlayFab;
using NetRumble.Core;
using NetRumble.Core.Matchmaking;
using NetRumble.Platform.Matchmaking;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the results and events of Quick Match and of the match tickets into outcome lines, through
    /// <see cref="OutcomeLog"/>. Each method writes the line of one result or event.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each line names its end with the name of the value in the code, as a word in the outcome and as the name in
    /// <c>end=</c>, so a log reader can tell every end from the others, for example <c>SessionActive</c> or
    /// <c>MatchAbandoned</c>. The entry of a Quick Match start writes the shared line of an online entry
    /// (<see cref="OnlineOutcomes.EntryEnded(string, NetRumble.Core.Online.OnlineEntryResult)"/>) with the flow
    /// <c>quick-match</c>.
    /// </para>
    /// <para>
    /// A line never holds a ticket ID, a match ID, a lobby, an entity, the queue or a name.
    /// The results and the events keep such values only for the flow and the screens, and these methods read only
    /// the names of their values, codes and counts.
    /// </para>
    /// </remarks>
    internal static class QuickMatchOutcomes
    {
        /// <summary>
        /// The word of Quick Match in the shared lines of an online entry and of an attempt that did not start.
        /// </summary>
        public const string Flow = "quick-match";

        private const string StartupArea = "startup";
        internal const string QuickMatchArea = "quickmatch";
        private const string MatchmakingArea = "matchmaking";

        /// <summary>The start of the PlayFab adapter's matchmaking, with the codes of a refusal.</summary>
        public static void MatchmakingStarted(PlayFabMultiplayerStart start)
        {
            if (start.Result.Succeeded)
            {
                OutcomeLog.Write(StartupArea, "matchmaking", "worked");
                return;
            }

            OutcomeLog.Write(
                StartupArea,
                "matchmaking",
                "failed",
                OutcomeFact.Status(start.Result.Status),
                OutcomeFact.Name("kit", start.KitError ?? "None"),
                OutcomeFact.Code(start.Code));
        }

        /// <summary>
        /// The player's choice of Quick Match started nothing, because this session of the game has no online play:
        /// the shared line of an attempt that did not start, with the flow <c>quick-match</c>. No entry line follows.
        /// </summary>
        public static void NotStartedWithoutOnlinePlay() => OnlineOutcomes.AttemptNotStarted(Flow, "no-online-play");

        /// <summary>
        /// The player's choice of Quick Match started nothing, for <paramref name="refusal"/>,
        /// such as <c>SessionActive</c> while another online session holds the seat. No entry line follows.
        /// </summary>
        public static void StartRefused(QuickMatchRefusal refusal)
            => OutcomeLog.Write(QuickMatchArea, "start", "refused", OutcomeFact.Name("refusal", refusal.ToString()));

        /// <summary>
        /// The one end of a start whose online entry ran: first the line of that entry,
        /// then the start's own end, such as <c>began</c> or <c>entry-refused</c>.
        /// </summary>
        public static void StartEnded(QuickMatchStartResult result)
        {
            OnlineOutcomes.EntryEnded(Flow, result.Entry);
            OutcomeLog.Write(
                QuickMatchArea,
                "start",
                OutcomeLog.WordOf(result.End.ToString()),
                OutcomeFact.Name("end", result.End.ToString()));
        }

        /// <summary>
        /// A group's state machine began: by this player's own start, or by the entry of an invitation.
        /// </summary>
        public static void GroupBegan(QuickMatchBeginRecord record)
            => OutcomeLog.Write(
                QuickMatchArea,
                "group",
                "began",
                RoleFact(record.Role),
                OutcomeFact.Name("entry", record.Entry.ToString()));

        /// <summary>The one result of an attempt: a search, or a full group's private start.</summary>
        public static void AttemptEnded(AttemptResult result)
            => OutcomeLog.Write(
                QuickMatchArea,
                "attempt",
                OutcomeLog.WordOf(result.Outcome.ToString()),
                OutcomeFact.Count("attempt", result.Attempt),
                OutcomeFact.Name("reason", result.Reason.ToString()));

        /// <summary>
        /// The Quick Match committed to a match: its first match, or a later round. The role is the network's.
        /// </summary>
        public static void MatchCommitted(MatchStart start)
            => OutcomeLog.Write(
                QuickMatchArea,
                "match",
                "committed",
                OutcomeFact.Word("role", start.Network.IsHost ? "host" : "guest"),
                OutcomeFact.Count("round", start.Round),
                OutcomeFact.Count("players", OnlineOutcomes.PlayersOf(start)));

        /// <summary>
        /// The one end of a Quick Match, with the number of its flow on this device first,
        /// as Godot's record of a flow's end, and with the status of a failed call for <c>ServiceFailed</c>.
        /// </summary>
        public static void GroupEnded(QuickMatchEndRecord record)
        {
            var end = record.Result.End;
            var facts = new List<OutcomeFact>(8)
            {
                OutcomeFact.Count("flow", record.FlowId),
                RoleFact(record.Role),
                OutcomeFact.Name("entry", record.Entry.ToString()),
                OutcomeFact.Name("phase", record.Phase.ToString()),
                OutcomeFact.Count("attempt", record.Attempt),
                OutcomeFact.Count("round", record.Round),
                OutcomeFact.Name("end", end.ToString()),
            };

            if (end == QuickMatchEnd.ServiceFailed)
            {
                facts.Add(OutcomeFact.Status(record.Result.Status));
            }

            OutcomeLog.Write(QuickMatchArea, "group", OutcomeLog.WordOf(end.ToString()), facts.ToArray());
        }

        /// <summary>
        /// The end of a match ticket: its final view, or the moment its clean-up became overdue.
        /// A ticket's state, the reason of its stop, its clean-up, a late match,
        /// the PlayFab adapter's code and the HRESULT, and its time. Never an ID.
        /// </summary>
        public static void TicketEnded(MatchTicketEnd end)
            => OutcomeLog.Write(
                MatchmakingArea,
                "ticket",
                "ended",
                OutcomeFact.Name("state", end.State.ToString()),
                OutcomeFact.Name("stop", end.StopReason.ToString()),
                OutcomeFact.Name("cleanup", end.Cleanup.ToString()),
                OutcomeFact.Word("late-match", end.LateMatch ? "yes" : "no"),
                OutcomeFact.Name("kit", end.KitError ?? "None"),
                OutcomeFact.Code(end.Code),
                OutcomeFact.Milliseconds(end.Duration));

        private static OutcomeFact RoleFact(QuickMatchRole role)
            => OutcomeFact.Word("role", role == QuickMatchRole.Owner ? "owner" : "guest");
    }
}
