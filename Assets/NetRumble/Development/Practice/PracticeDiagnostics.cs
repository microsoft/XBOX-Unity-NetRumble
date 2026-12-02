#nullable enable

using NetRumble.Core;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net;
using NetRumble.Core.Net.Wire;
using NetRumble.Platform.Networking;
using UnityEngine;

namespace NetRumble.Development.Practice
{
    /// <summary>
    /// DEVELOPMENT ONLY. Writes the match breadcrumbs of a Practice match to Unity's console. The
    /// start-up of a development build gives it to the play flow.
    /// </summary>
    /// <remarks>
    /// Each line comes from an event that happens a few times in a match, so the text that
    /// it builds stays out of the simulation's hot path. A Practice match has no transport,
    /// so the message and peer breadcrumbs never come.
    /// </remarks>
    public sealed class PracticeDiagnostics : IMatchDiagnostics
    {
        private const string Prefix = "NetRumble Practice: ";

        public void WorldInitialized(bool isAuthority, int playerCount)
            => Debug.Log($"{Prefix}world initialized for {playerCount} players (authority: {isAuthority}).");

        public void WorldBuilt(int objectCount, int shipCount, int asteroidCount)
            => Debug.Log($"{Prefix}world built: {objectCount} bodies, {shipCount} ships, {asteroidCount} asteroids.");

        public void WorldStarted(int objectCount)
            => Debug.Log($"{Prefix}round laid out with {objectCount} bodies.");

        public void MatchSetUp(int localPeerId, bool isHost, int rosterCount)
            => Debug.Log($"{Prefix}match set up for peer {localPeerId} (host: {isHost}), {rosterCount} players.");

        public void PlayerStillLoading(int peerId, int rosterCount)
            => Debug.LogWarning($"{Prefix}peer {peerId} has not finished loading ({rosterCount} players).");

        public void AllPlayersLoaded(int playerCount)
            => Debug.Log($"{Prefix}all {playerCount} players loaded.");

        public void MatchStateChanged(int localPeerId, MatchState previous, MatchState next, bool mirroredFromHost)
            => Debug.Log($"{Prefix}match state {previous} -> {next}.");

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
