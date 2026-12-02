// The one result of one Quick Match attempt: a search, or the private start of a full group.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Core.Net;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>How one attempt ended.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum AttemptOutcome : byte
    {
        /// <summary>The search found a match, and the group moves to it.</summary>
        Matched = 1,

        /// <summary>The full group committed its private start.</summary>
        PrivateCommitted = 2,

        /// <summary>The attempt stopped, and the group gathers again in the same lobby. The result says why.</summary>
        Restored = 3,

        /// <summary>
        /// The Quick Match ended during the attempt, and its <see cref="QuickMatchResult"/> says why. A
        /// guest also gets it for an attempt whose restore it never saw, because the owner had already
        /// moved on to a newer attempt.
        /// </summary>
        Ended = 4,
    }

    /// <summary>The one result of one Quick Match attempt: a search, or the private start of a full group.</summary>
    /// <remarks>
    /// The group's owner starts an attempt when the whole group is ready, and gives it the next
    /// attempt number. The flow gives exactly one result for each attempt number, so a late answer of
    /// an earlier attempt can never end the current one.
    /// </remarks>
    public readonly struct AttemptResult
    {
        private AttemptResult(int attempt, AttemptOutcome outcome, GroupFlowReason reason)
        {
            if (attempt < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(attempt), attempt, "An attempt number is 1 or more.");
            }

            Attempt = attempt;
            Outcome = outcome;
            Reason = reason;
        }

        /// <summary>The attempt number, 1 or more.</summary>
        public int Attempt { get; }

        /// <summary>How the attempt ended.</summary>
        public AttemptOutcome Outcome { get; }

        /// <summary>
        /// Why the attempt stopped: for a restored attempt, and for an attempt whose stop ended the
        /// Quick Match. <see cref="GroupFlowReason.None"/> for every other outcome.
        /// </summary>
        public GroupFlowReason Reason { get; }

        /// <summary>The search found a match.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt number is below 1.</exception>
        public static AttemptResult Matched(int attempt)
            => new AttemptResult(attempt, AttemptOutcome.Matched, GroupFlowReason.None);

        /// <summary>The full group committed its private start.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt number is below 1.</exception>
        public static AttemptResult PrivateCommitted(int attempt)
            => new AttemptResult(attempt, AttemptOutcome.PrivateCommitted, GroupFlowReason.None);

        /// <summary>The attempt stopped for <paramref name="reason"/>, and the group gathers again.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt
        /// number is below 1, or the reason is not a reason.</exception>
        public static AttemptResult Restored(int attempt, GroupFlowReason reason)
        {
            if (!StopReasons.IsStopReason(reason))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reason),
                    reason,
                    "A restored attempt names why it stopped.");
            }

            return new AttemptResult(attempt, AttemptOutcome.Restored, reason);
        }

        /// <summary>The Quick Match ended during the attempt, or a guest never saw the attempt's restore.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt number is below 1.</exception>
        public static AttemptResult Ended(int attempt)
            => new AttemptResult(attempt, AttemptOutcome.Ended, GroupFlowReason.None);

        /// <summary>
        /// The attempt stopped for <paramref name="stopReason"/>, and the Quick Match ended during the
        /// stop, or a guest that knew the reason never saw the attempt's restore.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt
        /// number is below 1, or the reason is not a reason.</exception>
        public static AttemptResult Ended(int attempt, GroupFlowReason stopReason)
        {
            if (!StopReasons.IsStopReason(stopReason))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(stopReason),
                    stopReason,
                    "A stopped attempt names why it stopped.");
            }

            return new AttemptResult(attempt, AttemptOutcome.Ended, stopReason);
        }

        /// <summary>The result for a log line.</summary>
        public override string ToString()
        {
            var text = "attempt " + Attempt.ToString(CultureInfo.InvariantCulture) + ": " + Outcome;
            return Reason == GroupFlowReason.None ? text : text + " (" + Reason + ")";
        }
    }

    /// <summary>The reasons that say why an attempt stopped.</summary>
    internal static class StopReasons
    {
        /// <summary>True for every <see cref="GroupFlowReason"/> except <see cref="GroupFlowReason.None"/>.</summary>
        public static bool IsStopReason(GroupFlowReason reason)
            => reason >= GroupFlowReason.SearchCancelled && reason <= GroupFlowReason.PrivateStartCancelled;
    }
}
