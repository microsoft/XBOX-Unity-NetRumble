#nullable enable

using NetRumble.Core.Net;
using NetRumble.Core.Net.Wire;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Diagnostics
{
    /// <summary>
    /// Breadcrumbs that the match leaves for crash and hang diagnosis.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame NetRumble wrote these lines with its static <c>CrashLog</c>, a file writer.
    /// The game core does no I/O, so the Unity layer implements this interface and decides
    /// where the lines go. <see cref="NullMatchDiagnostics"/> drops them.
    /// </para>
    /// <para>
    /// Every member takes values only, so a call allocates nothing. An implementation may
    /// format text, but it should do so outside the simulation's hot path.
    /// </para>
    /// </remarks>
    public interface IMatchDiagnostics
    {
        /// <summary>The world was initialized for a match.</summary>
        void WorldInitialized(bool isAuthority, int playerCount);

        /// <summary>The authority built the world's bodies.</summary>
        void WorldBuilt(int objectCount, int shipCount, int asteroidCount);

        /// <summary>The authority laid the world out and started every body.</summary>
        void WorldStarted(int objectCount);

        /// <summary>The match director bound a world and started its state machine.</summary>
        void MatchSetUp(int localPeerId, bool isHost, int rosterCount);

        /// <summary>
        /// A player has not finished loading. The director reports each missing player at a
        /// fixed interval, not every step.
        /// </summary>
        void PlayerStillLoading(int peerId, int rosterCount);

        /// <summary>Every player finished loading, so the round can start.</summary>
        void AllPlayersLoaded(int playerCount);

        /// <summary>The match state changed.</summary>
        /// <param name="mirroredFromHost">True on a client that applies the host's state.</param>
        void MatchStateChanged(int localPeerId, MatchState previous, MatchState next, bool mirroredFromHost);

        /// <summary>
        /// A received message was dropped before the game rules saw it. Called
        /// once for each dropped message, so an implementation should count and report at
        /// intervals rather than write one line each.
        /// </summary>
        /// <param name="type"><see cref="MessageType.None"/> when no type could be read.</param>
        void MessageDropped(MessageType type, int senderPeerId, MessageDropReason reason);

        /// <summary>
        /// A message was not sent, because it did not fit in the largest message.
        /// </summary>
        void MessageTooLarge(MessageType type);

        /// <summary>
        /// A message was sent, once for each send, also when it goes to more than one player. Called for each message,
        /// so an implementation should count, and report at the end of a session rather than write one line each.
        /// </summary>
        void MessageSent(MessageType type, MessageDelivery delivery);

        /// <summary>
        /// A received message passed the gate of the match network: its header, its type, its version and its sender.
        /// Called for each such message, so an implementation should count, as for <see cref="MessageSent"/>.
        /// </summary>
        void MessageReceived(MessageType type);

        /// <summary>A message left out items that did not fit, and was sent without them.</summary>
        void MessageTrimmed(MessageType type, int itemsLeftOut);

        /// <summary>The transport reported a peer that joined or left.</summary>
        void PeerConnectionChanged(int peerId, bool connected);

        /// <summary>The host admitted a player to the session.</summary>
        void PlayerAdmitted(int peerId, int rosterCount);

        /// <summary>The host turned a peer away.</summary>
        void PeerRefused(int peerId, JoinRefusalReason reason);
    }
}
