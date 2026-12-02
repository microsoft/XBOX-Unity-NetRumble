// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/IMatchNetwork.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// Everything the match rules need from the networking layer: the player roster, the
    /// match-flow broadcasts the host makes, and the inbound match-flow messages a client
    /// mirrors.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In the Godot project this was the <c>NetManager</c> autoload, reachable as a global
    /// from anywhere. As an interface it keeps the game core free of any transport, so the
    /// match rules run with no sockets involved. <see cref="OfflineMatchNetwork"/> implements
    /// it for a match on one device, and <see cref="PartyMatchNetwork"/> implements it over a
    /// transport.
    /// </para>
    /// <para>
    /// World replication - the layout, snapshots, projectiles, pickups, splits, gameplay
    /// effects, ship spawns and deaths, and a client's input - travels through
    /// <see cref="WorldChannel"/>, which the director connects to the world. An offline
    /// match has none.
    /// </para>
    /// <para>
    /// The broadcast methods are no-ops on the offline implementation rather than being
    /// skipped by the caller, so the host code path is identical online and offline.
    /// </para>
    /// </remarks>
    public interface IMatchNetwork
    {
        /// <summary>True when this peer owns the authoritative simulation.</summary>
        bool IsHost { get; }

        /// <summary>
        /// True for a single-player session with no transport at all. An online host is
        /// authoritative but not offline, and the last-player-standing rule applies to it.
        /// </summary>
        bool IsOffline { get; }

        /// <summary>Peer id of the player on this machine.</summary>
        int LocalPeerId { get; }

        /// <summary>Every player currently in the session, keyed by peer id.</summary>
        PlayerRoster Players { get; }

        /// <summary>The player on this machine, or <c>null</c> if there is not one.</summary>
        PlayerState? LocalPlayer { get; }

        /// <summary>The world's link to the network, or <c>null</c> for an offline match.</summary>
        WorldChannel? WorldChannel { get; }

        /// <summary>
        /// Players in a stable order. Used when building the world so every peer assigns the
        /// same ship ids.
        /// </summary>
        IReadOnlyList<PlayerState> SortedPlayers();

        /// <summary>Players ordered best score first, for the final standings.</summary>
        IReadOnlyList<PlayerState> PlayersByScore();

        // --- Match flow ---------------------------------------------------------

        /// <summary>Host: publishes the authoritative match state to every client.</summary>
        void SetMatchState(MatchState state);

        /// <summary>
        /// Clears the state that belongs to one match so the same session can run another
        /// with no stale values: scores, ready flags, spawn ids and the in-game flag.
        /// </summary>
        void ResetForNextMatch();

        /// <summary>Host: publishes the pre-match countdown, in whole seconds.</summary>
        void BroadcastCountdown(int secondsRemaining);

        /// <summary>Host: publishes the authoritative match clock.</summary>
        void BroadcastMatchClock(float elapsed);

        /// <summary>Host: announces a score change, including the delta that caused it.</summary>
        void BroadcastScoreUpdated(int peerId, int score, int delta);

        /// <summary>Host: announces the final result.</summary>
        void BroadcastMatchCompleted(MatchResult result);

        /// <summary>
        /// Host: announces that the match was canceled before it ran, because a player never finished
        /// loading. Godot NetRumble has no such call: its clients stay in the match until the host leaves.
        /// </summary>
        void BroadcastMatchCanceled();

        /// <summary>
        /// Publishes this peer's own ready state: the host broadcasts its roster row, a client
        /// sends it to the host.
        /// </summary>
        void PublishLocalReady(bool ready);

        /// <summary>
        /// Publishes this peer's own ship colour and style: the host broadcasts its roster row,
        /// a client sends it to the host.
        /// </summary>
        void PublishLocalAppearance(int colorId, int styleId);

        /// <summary>
        /// Reports that this peer finished loading into the match. The director waits for
        /// every player's in-game flag before the round starts. Call it once the match is
        /// built, so its world already takes the host's layout.
        /// </summary>
        void PublishLocalLoaded();

        // --- Inbound ------------------------------------------------------------

        /// <summary>Client: the host changed the match state.</summary>
        event Action<MatchState>? MatchStateChanged;

        /// <summary>Client: the host published a new countdown value.</summary>
        event Action<int>? CountdownChanged;

        /// <summary>Client: the host published the match clock.</summary>
        event Action<float>? MatchClockReceived;

        /// <summary>Client: the host announced the final result.</summary>
        event Action<MatchResult>? MatchCompletedReceived;

        /// <summary>Client: the host canceled the match before it ran. No result follows.</summary>
        event Action? MatchCanceledReceived;

        /// <summary>
        /// Client: the host announced a score change - peer id, the new score and the delta that
        /// caused it. A kill gives the killer +1.
        /// </summary>
        event Action<int, int, int>? ScoreUpdatedReceived;

        /// <summary>
        /// Host: a client sent its input for this step - peer id, movement, fire direction,
        /// mine-deploy flag and the client's input sequence number.
        /// </summary>
        event Action<int, Vector2, Vector2, bool, int>? ShipInputReceived;

        /// <summary>A peer disconnected.</summary>
        event Action<int>? PlayerLeft;

        /// <summary>Raised whenever the roster gains, loses or updates a row.</summary>
        event Action? RosterChanged;

        /// <summary>
        /// Raised when the underlying connection is lost or fails outright - the transport
        /// going away underneath the match, not a graceful <see cref="MatchResult"/>. The value
        /// gives the reason, which the game words for the player, and raw detail for the log.
        /// </summary>
        event Action<ConnectionEnd>? ConnectionLost;
    }
}
