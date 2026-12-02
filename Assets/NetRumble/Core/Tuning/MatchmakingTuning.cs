// The sizes and the time budgets of Quick Match, in one record that the logic reads.
// Ported from Godot NetRumble matchmaking_flow.gd and matchmaking_service.gd.
#nullable enable

using System;

namespace NetRumble.Core.Tuning
{
    /// <summary>The sizes and the time budgets of Quick Match.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="TuningLibrary.Matchmaking"/> holds the values that the game ships. A step takes its
    /// budget once, when it begins, as a deadline on the monotonic clock. An answer or a message never
    /// renews it, and the calls inside the step spend what is left of it.
    /// </para>
    /// <para>
    /// The budgets that other online flows share stay in <see cref="OnlineTimeBudgets"/>: the cleanup
    /// after a match, and the join of a match.
    /// </para>
    /// <para>
    /// The record is immutable. A development build that needs other values makes a copy with
    /// <c>with</c>.
    /// </para>
    /// </remarks>
    public sealed record MatchmakingTuning
    {
        /// <summary>How many players a group, its lobby, its network and its matches hold.</summary>
        public int Capacity { get; init; }

        /// <summary>The fewest players that a match starts with.</summary>
        public int MinMatchSize { get; init; }

        /// <summary>
        /// To open the group: make the group lobby and its network,
        /// and publish the network. It starts when the player chooses Quick Match.
        /// </summary>
        public TimeSpan Entry { get; init; }

        /// <summary>
        /// To freeze the group for a search: post the envelope, lock the lobby and get each member's acknowledgement.
        /// </summary>
        public TimeSpan Freeze { get; init; }

        /// <summary>
        /// To restore the group after a stop. A rematch round opens and closes its lobby on the same
        /// budget. The owner's wait for Retry or Leave after a restore that failed has no deadline.
        /// </summary>
        public TimeSpan Restore { get; init; }

        /// <summary>For a guest's request of the owner's state.</summary>
        public TimeSpan StateRequest { get; init; }

        /// <summary>
        /// After this, a cancel of the ticket without the service's answer counts as unanswered. The
        /// wait for the answer itself has the budget of a clean-up. The shared cleanup also waits this
        /// long, after a session's lobbies settle, before it restarts the services for such a cancel.
        /// </summary>
        public TimeSpan CancelGrace { get; init; }

        /// <summary>To join the lobby of a match that the search found.</summary>
        public TimeSpan ArrangedJoin { get; init; }

        /// <summary>
        /// From a member's own confirmed join of the match's lobby until it is in the match: its own
        /// group arrives, the networks are swapped, the host admits the players, and the member marks
        /// that it is done with its old group.
        /// </summary>
        public TimeSpan Handoff { get; init; }

        /// <summary>
        /// For the match host's part of the network swap: make the new network.
        /// It is part of <see cref="Handoff"/>, and it never runs past it.
        /// </summary>
        public TimeSpan OwnerNetwork { get; init; }

        /// <summary>From the choice of the first match's players until that match runs.</summary>
        public TimeSpan Commit { get; init; }

        /// <summary>How long a guest waits for the host to come back to the lobby for a rematch.</summary>
        public TimeSpan HostReturn { get; init; }

        /// <summary>
        /// For a full group's private start: the freeze, the lock, every acknowledgement and the switch of the lobby.
        /// </summary>
        public TimeSpan PrivateStart { get; init; }

        /// <summary>For one search, from the ticket's creation, for every member of the group.</summary>
        public TimeSpan Search { get; init; }

        /// <summary>
        /// The limit of each pass of a restart of the multiplayer services, for cleanup that cannot end
        /// in the ordinary way. The game ships 15 s. Without a value, the shared cleanup starts no
        /// restart (<c>MultiplayerCleanup</c>).
        /// </summary>
        public TimeSpan? MultiplayerRecoveryPass { get; init; }

        /// <summary>
        /// What the shared cleanup does with a pass that has not answered by
        /// <see cref="MultiplayerRecoveryPass"/>. The game ships <see cref="LateRecoveryRule.CountAsFailed"/>.
        /// Without a value, the shared cleanup starts no restart.
        /// </summary>
        public LateRecoveryRule? MultiplayerRecoveryLateRule { get; init; }
    }

    /// <summary>
    /// What the shared cleanup does with a pass of a restart of the multiplayer services that has not
    /// answered by its limit.
    /// </summary>
    /// <remarks>
    /// Either way, online play needs a restart of the game from the limit on, and the cleanup asks
    /// for no other restart. The two rules differ only in a confirmation that the cleanup sees after
    /// the limit. Both are options, and the game ships <see cref="CountAsFailed"/>. Zero is not
    /// a rule, so an unset value never reads as one.
    /// </remarks>
    public enum LateRecoveryRule : byte
    {
        /// <summary>
        /// The pass counts as failed for good. A confirmation that the cleanup sees after the limit
        /// changes nothing.
        /// </summary>
        CountAsFailed = 1,

        /// <summary>
        /// The pass counts as failed while it runs late. A confirmation that comes later still proves
        /// that the debt is gone, and online play opens again.
        /// </summary>
        AcceptLateConfirmation = 2,
    }
}
