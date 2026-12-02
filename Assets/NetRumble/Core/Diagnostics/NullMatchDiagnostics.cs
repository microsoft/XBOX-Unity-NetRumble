#nullable enable

using NetRumble.Core.Net;
using NetRumble.Core.Net.Wire;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Diagnostics
{
    /// <summary>
    /// An <see cref="IMatchDiagnostics"/> that drops every breadcrumb.
    /// </summary>
    public sealed class NullMatchDiagnostics : IMatchDiagnostics
    {
        /// <summary>The shared instance. It holds no state.</summary>
        public static NullMatchDiagnostics Instance { get; } = new NullMatchDiagnostics();

        private NullMatchDiagnostics()
        {
        }

        public void WorldInitialized(bool isAuthority, int playerCount)
        {
        }

        public void WorldBuilt(int objectCount, int shipCount, int asteroidCount)
        {
        }

        public void WorldStarted(int objectCount)
        {
        }

        public void MatchSetUp(int localPeerId, bool isHost, int rosterCount)
        {
        }

        public void PlayerStillLoading(int peerId, int rosterCount)
        {
        }

        public void AllPlayersLoaded(int playerCount)
        {
        }

        public void MatchStateChanged(int localPeerId, MatchState previous, MatchState next, bool mirroredFromHost)
        {
        }

        public void MessageDropped(MessageType type, int senderPeerId, MessageDropReason reason)
        {
        }

        public void MessageTooLarge(MessageType type)
        {
        }

        public void MessageSent(MessageType type, MessageDelivery delivery)
        {
        }

        public void MessageReceived(MessageType type)
        {
        }

        public void MessageTrimmed(MessageType type, int itemsLeftOut)
        {
        }

        public void PeerConnectionChanged(int peerId, bool connected)
        {
        }

        public void PlayerAdmitted(int peerId, int rosterCount)
        {
        }

        public void PeerRefused(int peerId, JoinRefusalReason reason)
        {
        }
    }
}
