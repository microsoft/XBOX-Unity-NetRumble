// Why a Quick Match ended: one value for each way that a group, or the match that it found, can end.
// Ported from Godot NetRumble matchmaking_flow.gd,
// net_manager.gd and party_service.gd.
#nullable enable

namespace NetRumble.Core.Matchmaking
{
    /// <summary>Why a Quick Match ended.</summary>
    /// <remarks>
    /// <para>
    /// Each Quick Match ends exactly once, with one of these values. Three ends are silent:
    /// <see cref="Left"/>, <see cref="Replaced"/> and <see cref="Retired"/>. Each other end shows its
    /// own words from the string table, except <see cref="ServiceFailed"/>, whose words come from the
    /// status of the failed call (<see cref="QuickMatchResult.Status"/>).
    /// </para>
    /// <para>
    /// Zero is not an end, so an unset value never reads as one.
    /// </para>
    /// </remarks>
    public enum QuickMatchEnd : byte
    {
        // --- Silent ends --------------------------------------------------------

        /// <summary>The player chose to leave.</summary>
        Left = 1,

        /// <summary>A newer Quick Match of the same player took this one's place.</summary>
        Replaced,

        /// <summary>
        /// A sign-out, a change of account or a suspend ended the Quick Match. That event shows its own message.
        /// </summary>
        Retired,

        // --- The group could not open -------------------------------------------

        /// <summary>This build cannot start Quick Match. No step of the group ends with it.</summary>
        Unavailable,

        /// <summary>The group did not open within its budget.</summary>
        EntryTimedOut,

        /// <summary>The game mode no longer has the size of a Quick Match group.</summary>
        ProfileChanged,

        // --- The group ended ----------------------------------------------------

        /// <summary>The service dropped the lobby, or dropped this player from it.</summary>
        LobbyLost,

        /// <summary>The group's owner left, or nobody can reach the owner.</summary>
        GroupHostLeft,

        /// <summary>Another member became the group's owner.</summary>
        GroupHostChanged,

        /// <summary>The group's owner did not answer this guest's request for the group's state.</summary>
        GroupHostSilent,

        /// <summary>
        /// A match came just as the search stopped. The stop is binding, so the group closed and joined nothing.
        /// </summary>
        MatchAbandoned,

        // --- The move to the match failed ---------------------------------------

        /// <summary>The join of the match's lobby did not work, and the match can have started.</summary>
        MatchJoinUnproven,

        /// <summary>The match was full.</summary>
        MatchFull,

        /// <summary>The match was already starting or running.</summary>
        MatchAlreadyStarted,

        /// <summary>The match's host changed before the match began.</summary>
        MatchHostChanged,

        /// <summary>The match's host left before the match began.</summary>
        MatchHostLeftBeforeStart,

        /// <summary>A player of the match has another protocol version.</summary>
        MatchIncompatible,

        /// <summary>A player of the match left before the match began.</summary>
        MatchMemberLost,

        /// <summary>The other players of this player's group did not arrive in time.</summary>
        MatchLate,

        /// <summary>The match's lobby could not be locked for the first start.</summary>
        MatchUnsealed,

        /// <summary>The match's choice of players did not include this player's group.</summary>
        MatchMismatch,

        /// <summary>The match's lobby changed in a way that the move does not allow.</summary>
        ArrangedChanged,

        /// <summary>This player could not mark in the match's lobby that it is done with its old group.</summary>
        GroupNotRetired,

        /// <summary>This player could not leave the old group's network.</summary>
        OldNetworkNotLeft,

        /// <summary>The first match did not start within its budget.</summary>
        CommitTimedOut,

        // --- The private start failed -------------------------------------------

        /// <summary>The private match of a full group could not start.</summary>
        PrivateNotStarted,

        // --- The play session ended ---------------------------------------------

        /// <summary>The host of the match left, or nobody can reach the host, after this player was admitted.</summary>
        MatchHostLeft,

        /// <summary>The host of the match changed after this player was admitted.</summary>
        MatchOwnerChanged,

        /// <summary>The host of the match did not come back to the lobby for a rematch.</summary>
        HostDidNotReturn,

        // --- A rematch could not be joined --------------------------------------

        /// <summary>The host of the rematch left, or nobody can reach the host.</summary>
        RematchHostLeft,

        /// <summary>The host of the rematch changed before this player could join.</summary>
        RematchHostChanged,

        /// <summary>The rematch had already started.</summary>
        RematchMoved,

        // --- The services ---------------------------------------------------------

        /// <summary>The multiplayer services restarted to recover their cleanup, and the Quick Match stopped.</summary>
        MultiplayerRecovered,

        /// <summary>A call to an online service failed at a step that has no words of its own.</summary>
        ServiceFailed,
    }

    /// <summary>Facts about each <see cref="QuickMatchEnd"/>.</summary>
    public static class QuickMatchEnds
    {
        /// <summary>True for an end that shows no message.</summary>
        public static bool IsSilent(QuickMatchEnd end)
            => end == QuickMatchEnd.Left || end == QuickMatchEnd.Replaced || end == QuickMatchEnd.Retired;

#pragma warning disable CS8524 // A value outside the enumeration has no key. A missing key still shows as CS8509.
        /// <summary>
        /// The stable key of an end for a log record. It is never the words, and it never holds an ID
        /// or a name. Where Godot NetRumble logs a key for the same end, the key is the same.
        /// </summary>
        public static string LogKey(QuickMatchEnd end) => end switch
        {
            QuickMatchEnd.Left => "left",
            QuickMatchEnd.Replaced => "replaced",
            QuickMatchEnd.Retired => "retired",
            QuickMatchEnd.Unavailable => "unavailable",
            QuickMatchEnd.EntryTimedOut => "entry_timeout",
            QuickMatchEnd.ProfileChanged => "profile_changed",
            QuickMatchEnd.LobbyLost => "lobby_lost",
            QuickMatchEnd.GroupHostLeft => "group_host_left",
            QuickMatchEnd.GroupHostChanged => "group_host_changed",
            QuickMatchEnd.GroupHostSilent => "group_host_silent",
            QuickMatchEnd.MatchAbandoned => "match_abandoned",
            QuickMatchEnd.MatchJoinUnproven => "match_join_unproven",
            QuickMatchEnd.MatchFull => "match_full",
            QuickMatchEnd.MatchAlreadyStarted => "match_already_started",
            QuickMatchEnd.MatchHostChanged => "match_host_changed",
            QuickMatchEnd.MatchHostLeftBeforeStart => "match_host_left_before_start",
            QuickMatchEnd.MatchIncompatible => "match_incompatible",
            QuickMatchEnd.MatchMemberLost => "match_member_lost",
            QuickMatchEnd.MatchLate => "match_late",
            QuickMatchEnd.MatchUnsealed => "match_unsealed",
            QuickMatchEnd.MatchMismatch => "match_mismatch",
            QuickMatchEnd.ArrangedChanged => "arranged_changed",
            QuickMatchEnd.GroupNotRetired => "group_not_retired",
            QuickMatchEnd.OldNetworkNotLeft => "old_network_not_left",
            QuickMatchEnd.CommitTimedOut => "commit_timeout",
            QuickMatchEnd.PrivateNotStarted => "private_not_started",
            QuickMatchEnd.MatchHostLeft => "match_host_left",
            QuickMatchEnd.MatchOwnerChanged => "match_owner_changed",
            QuickMatchEnd.HostDidNotReturn => "host_did_not_return",
            QuickMatchEnd.RematchHostLeft => "rematch_host_left",
            QuickMatchEnd.RematchHostChanged => "rematch_host_changed",
            QuickMatchEnd.RematchMoved => "rematch_moved",
            QuickMatchEnd.MultiplayerRecovered => "multiplayer_recovered",
            QuickMatchEnd.ServiceFailed => "other",
        };
#pragma warning restore CS8524
    }
}
