// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/PartyMatchNetwork.cs at ff49202 (MIT).
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System.Globalization;
using NetRumble.Core.Net.Wire;

namespace NetRumble.Core.Net
{
    public sealed partial class PartyMatchNetwork
    {
        /// <summary>Client: answers the host's identity request with this player and build.</summary>
        private bool SendIdentity()
        {
            var writer = _messenger.Begin(MessageType.SubmitIdentity);
            SessionCodec.WriteIdentity(ref writer, _buildId, _localPlayer);
            _messenger.SendToHost(ref writer);
            return true;
        }

        /// <summary>
        /// Client: takes one roster row. The local player's own row keeps its object, because
        /// the world and the screens hold that object.
        /// </summary>
        private bool ReceiveRosterEntry(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadRosterEntry(ref reader, out var row) || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (row.PeerId == LocalPeerId)
            {
                row.CopyTo(_localPlayer);
            }
            else
            {
                if (!_players.TryGetValue(row.PeerId, out var player))
                {
                    player = new PlayerState();
                }

                row.CopyTo(player);
                _players.Set(player);
            }

            RosterChanged?.Invoke();
            return true;
        }

        private bool ReceivePlayerLeft(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadPeerId(ref reader, out var peerId) || !reader.IsFullyConsumed)
            {
                return false;
            }

            RemovePlayer(peerId);
            return true;
        }

        private bool ReceiveGameMode(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadGameMode(ref reader, out var mode) || !reader.IsFullyConsumed)
            {
                return false;
            }

            GameMode = mode;
            GameModeChanged?.Invoke(mode);
            return true;
        }

        private bool ReceiveJoinRefused(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadJoinRefused(ref reader, out var reason, out var hostBuild)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            RaiseJoinRefused(reason, NetProtocol.WireVersion, hostBuild);
            return true;
        }

        /// <summary>
        /// Client: takes a refusal from a host on another protocol version. The versions
        /// differ, so it reads as a version mismatch whatever its reason.
        /// </summary>
        private bool ReceiveOtherVersionRefusal(InboundMessage inbound)
        {
            var reader = new MessageReader(inbound.Payload);

            if (!SessionCodec.TryReadOtherVersionRefusal(ref reader, out var hostBuild) || !reader.IsFullyConsumed)
            {
                return false;
            }

            RaiseJoinRefused(JoinRefusalReason.ProtocolMismatch, inbound.Version, hostBuild);
            return true;
        }

        private void RaiseJoinRefused(JoinRefusalReason reason, ushort hostVersion, BuildId hostBuild)
            => JoinRefused?.Invoke(
                new JoinRefusal(reason, hostVersion.ToString(CultureInfo.InvariantCulture), hostBuild));

        private bool ReceiveJoinAccepted()
        {
            // The host accepts only while it takes players, so this is also the first word of
            // its admission state.
            IsAdmitted = true;
            SetAdmission(true);
            JoinAccepted?.Invoke();
            return true;
        }

        private bool ReceiveJoinAdmission(ref MessageReader reader)
        {
            if (!reader.TryReadBool(out var open) || !reader.IsFullyConsumed)
            {
                return false;
            }

            SetAdmission(open);
            return true;
        }

        private bool ReceiveReadyState(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadPeerId(ref reader, out var peerId)
                || !reader.TryReadBool(out var ready)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            ApplyReady(peerId, ready);
            return true;
        }

        private bool ReceiveAppearance(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadPeerId(ref reader, out var peerId)
                || !SessionCodec.TryReadAppearance(ref reader, out var colorId, out var styleId)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            ApplyAppearance(peerId, colorId, styleId);
            return true;
        }

        private bool ReceivePlayerLoaded(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadPeerId(ref reader, out var peerId) || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (_players.TryGetValue(peerId, out var player))
            {
                player.InGame = true;
                PlayerLoaded?.Invoke(peerId);
                RosterChanged?.Invoke();
            }

            return true;
        }

        private bool ReceiveMatchState(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadMatchState(ref reader, out var state) || !reader.IsFullyConsumed)
            {
                return false;
            }

            MatchStateChanged?.Invoke(state);
            return true;
        }

        private bool ReceiveCountdown(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadCountdown(ref reader, out var seconds) || !reader.IsFullyConsumed)
            {
                return false;
            }

            CountdownChanged?.Invoke(seconds);
            return true;
        }

        private bool ReceiveMatchClock(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadMatchClock(ref reader, out var elapsed) || !reader.IsFullyConsumed)
            {
                return false;
            }

            MatchClockReceived?.Invoke(elapsed);
            return true;
        }

        private bool ReceiveScoreUpdated(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadScore(ref reader, out var peerId, out var score, out var delta)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            var known = _players.TryGetValue(peerId, out var player);

            if (player is not null)
            {
                player.Score = score;
            }

            // As Godot's _apply_score: the score update with its delta, then the roster.
            ScoreUpdatedReceived?.Invoke(peerId, score, delta);

            if (known)
            {
                RosterChanged?.Invoke();
            }

            return true;
        }

        private bool ReceiveMatchCompleted(ref MessageReader reader)
        {
            if (!SessionCodec.TryReadMatchCompleted(ref reader, out var result) || !reader.IsFullyConsumed)
            {
                return false;
            }

            MatchCompletedReceived?.Invoke(result!);
            return true;
        }

        private bool ReceiveMatchCanceled()
        {
            MatchCanceledReceived?.Invoke();
            return true;
        }

        private bool ReceiveMatchReset()
        {
            ApplyMatchReset();
            return true;
        }
    }
}
