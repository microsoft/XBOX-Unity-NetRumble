// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/PartyMatchNetwork.cs at ff49202 (MIT).
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using NetRumble.Core.Net.Wire;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Net
{
    public sealed partial class PartyMatchNetwork
    {
        /// <summary>
        /// Host: admits a peer on its identity. A peer already on the roster states its
        /// identity again and stays admitted, as in MonoGame.
        /// </summary>
        private bool AdmitIdentity(int senderPeerId, ref MessageReader reader)
        {
            if (!SessionCodec.TryReadIdentity(ref reader, out var claim) || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (_players.TryGetValue(senderPeerId, out var player))
            {
                Welcome(senderPeerId, player, claim);
                return true;
            }

            _waitingPeers.Remove(senderPeerId);
            Consider(senderPeerId, claim);
            return true;
        }

        /// <summary>
        /// Host: judges a newcomer on its identity: the session must take players and have room,
        /// and then the admission rules decide. A newcomer that waits keeps its identity here.
        /// </summary>
        private void Consider(int senderPeerId, IdentityClaim claim)
        {
            // The lobby can commit to a start between the greeting and this answer, so the
            // gate is checked again here.
            if (!_acceptingJoins)
            {
                Refuse(senderPeerId, JoinRefusalReason.MatchInProgress);
                return;
            }

            if (_players.Count >= _capacity)
            {
                Refuse(senderPeerId, JoinRefusalReason.SessionFull);
                return;
            }

            var admission = _admissionRules?.Judge(senderPeerId) ?? Admission.Admit;
            if (admission.Verdict == AdmissionVerdict.Wait)
            {
                _waitingPeers[senderPeerId] = claim;
                return;
            }

            if (admission.Verdict == AdmissionVerdict.Refuse)
            {
                Refuse(senderPeerId, admission.Reason);
                return;
            }

            var player = new PlayerState { PeerId = senderPeerId };
            _players.Set(player);
            Welcome(senderPeerId, player, claim);
        }

        /// <summary>
        /// Host: takes an admitted player's identity, replays the roster and the mode to it, tells
        /// everyone its row, and then accepts it.
        /// </summary>
        private void Welcome(int senderPeerId, PlayerState player, IdentityClaim claim)
        {
            player.DisplayName = claim.DisplayName;
            player.XboxUserId = claim.XboxUserId;
            player.ShipColorId = FirstFreeColor(senderPeerId, claim.ShipColorId);
            player.ShipStyleId = claim.ShipStyleId;

            // The newcomer gets the whole roster and the mode first, so the acceptance that
            // ends its join never points at a lobby with nothing to draw.
            foreach (var existing in _players)
            {
                if (existing.PeerId != senderPeerId)
                {
                    SendRosterEntry(senderPeerId, existing);
                }
            }

            SendGameModeTo(senderPeerId);

            // Everyone gets the newcomer's row, the newcomer too, so a changed colour sticks.
            var writer = _messenger.Begin(MessageType.RosterEntry);
            SessionCodec.WriteRosterEntry(ref writer, player);
            _messenger.SendToPlayers(ref writer);

            SendTo(senderPeerId, MessageType.JoinAccepted);

            _diagnostics.PlayerAdmitted(senderPeerId, _players.Count);
            RosterChanged?.Invoke();
        }

        /// <summary>
        /// Host: tells a peer why it is turned away, then removes it, as Godot does. It hears
        /// nothing else of the session.
        /// </summary>
        private void Refuse(int peerId, JoinRefusalReason reason)
        {
            var writer = _messenger.Begin(MessageType.JoinRefused);
            SessionCodec.WriteJoinRefused(ref writer, reason, _buildId);
            _messenger.SendTo(peerId, ref writer);

            _diagnostics.PeerRefused(peerId, reason);
            _transport.DisconnectPeer(peerId);
        }

        /// <summary>
        /// Colours are unique in a session. A colour that another player has falls back to the
        /// first free one, as in Godot.
        /// </summary>
        private int FirstFreeColor(int peerId, int preferred)
        {
            if (!IsColorTaken(peerId, preferred))
            {
                return preferred;
            }

            for (var colorId = 0; colorId < TuningLibrary.Palette.Size; colorId++)
            {
                if (!IsColorTaken(peerId, colorId))
                {
                    return colorId;
                }
            }

            return preferred;
        }

        private bool IsColorTaken(int peerId, int colorId)
        {
            foreach (var player in _players)
            {
                if (player.PeerId != peerId && player.ShipColorId == colorId)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
