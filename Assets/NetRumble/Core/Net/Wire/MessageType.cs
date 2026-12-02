// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/Wire/MessageType.cs at ff49202 (MIT).
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

namespace NetRumble.Core.Net.Wire
{
    /// <summary>
    /// The type byte in every message header: one message for each remote call that XBOX
    /// Godot NetRumble declares (<c>net_manager.gd</c>, 36 calls), and one message of its own,
    /// <see cref="MatchCanceled"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The values are wire values that NetRumble for Unity owns. Godot numbers its calls by
    /// position, so the comment next to each value names the Godot call it stands for, not
    /// a Godot value. A new message takes a free value, and a value never changes meaning.
    /// </para>
    /// <para>
    /// <see cref="RequestIdentity"/>, <see cref="SubmitIdentity"/> and <see cref="JoinRefused"/>
    /// are frozen: every protocol version reads them, so a peer on another version gets a
    /// refusal that a player can read. <see cref="MessageRules"/> holds the sender, the
    /// delivery and the length limits of each type.
    /// </para>
    /// </remarks>
    public enum MessageType : byte
    {
        /// <summary>No type could be read. Only diagnostics use it.</summary>
        None = 0,

        // --- Session and roster -------------------------------------------------

        RequestIdentity = 1, // _request_player_identity
        SubmitIdentity = 2, // _submit_player_identity
        RosterEntry = 3, // _receive_roster_entry
        PlayerLeft = 4, // _receive_player_left
        SubmitReady = 5, // _submit_ready_state
        SubmitAppearance = 6, // _submit_appearance
        SubmitLoaded = 7, // _submit_player_loaded
        GameMode = 8, // _receive_game_mode
        JoinRefused = 9, // _reject_join
        JoinAccepted = 10, // _accept_join
        JoinAdmission = 11, // _receive_join_admission
        ReadyState = 12, // _receive_ready_state
        Appearance = 13, // _receive_appearance
        PlayerLoaded = 14, // _receive_player_loaded

        // --- Match lifecycle ----------------------------------------------------

        MatchState = 20, // _receive_match_state
        Countdown = 21, // _receive_countdown
        MatchClock = 22, // _receive_match_clock
        ScoreUpdated = 23, // _receive_score_updated
        MatchCompleted = 24, // _receive_match_completed
        MatchReset = 25, // _receive_match_reset
        MatchCanceled = 26, // no Godot call: a Godot client stays in the match until the host leaves

        // --- Matchmaking group --------------------------------------------------

        FlowPhase = 30, // _receive_flow_phase
        FlowAck = 31, // _submit_flow_ack
        FlowLeave = 32, // _submit_flow_leave
        FlowStateRequest = 33, // _request_flow_state

        // --- World --------------------------------------------------------------

        MatchCreated = 40, // _receive_match_created
        MatchStarting = 41, // _receive_match_starting
        WorldSnapshot = 42, // _receive_world_snapshot
        ProjectileSpawned = 43, // _receive_projectile_spawned
        ProjectileDetonated = 44, // _receive_projectile_detonated
        PowerUpSpawned = 45, // _receive_power_up_spawned
        PowerUpCollected = 46, // _receive_power_up_collected
        ShipSpawned = 47, // _receive_ship_spawned
        ShipDestroyed = 48, // _receive_ship_destroyed
        GameplayEvent = 49, // _receive_gameplay_event
        AsteroidSplit = 50, // _receive_asteroid_split

        // --- Player input -------------------------------------------------------

        ShipInput = 60, // _receive_ship_input
    }
}
