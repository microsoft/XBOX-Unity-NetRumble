// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/PartyMatchNetwork.cs at ff49202 (MIT).
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using NetRumble.Core.Net.Wire;

namespace NetRumble.Core.Net
{
    public sealed partial class PartyMatchNetwork
    {
        private bool ReceiveSubmitReady(int senderPeerId, ref MessageReader reader)
        {
            if (!reader.TryReadBool(out var ready) || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (ready && _choiceRules is not null && !_choiceRules.CountsReady(senderPeerId))
            {
                SendHeldReady(senderPeerId);
                return true;
            }

            ApplyReady(senderPeerId, ready);
            return true;
        }

        /// <summary>
        /// Host: a Ready that does not count changes nothing here. The player showed it on its own
        /// screen already, so only that player gets back the readiness that the host holds for it.
        /// </summary>
        private void SendHeldReady(int peerId)
        {
            if (!_players.TryGetValue(peerId, out var player))
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.ReadyState);
            writer.WriteInt(peerId);
            writer.WriteBool(player.IsReady);
            _messenger.SendTo(peerId, ref writer);
        }

        private bool ReceiveSubmitAppearance(int senderPeerId, ref MessageReader reader)
        {
            if (!SessionCodec.TryReadAppearance(ref reader, out var colorId, out var styleId)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (_choiceRules is not null && !_choiceRules.AllowsAppearance(senderPeerId))
            {
                SendHeldAppearance(senderPeerId);
                return true;
            }

            ApplyAppearance(senderPeerId, colorId, styleId);
            return true;
        }

        /// <summary>
        /// Host: a look that the rules refuse changes nothing here. The player showed it on its own
        /// screen already, so only that player gets back the look that the host holds for it.
        /// </summary>
        private void SendHeldAppearance(int peerId)
        {
            if (!_players.TryGetValue(peerId, out var player))
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.Appearance);
            writer.WriteInt(peerId);
            SessionCodec.WriteAppearance(ref writer, player.ShipColorId, player.ShipStyleId);
            _messenger.SendTo(peerId, ref writer);
        }

        private bool ReceiveSubmitLoaded(int senderPeerId)
        {
            ApplyLoaded(senderPeerId);
            return true;
        }

        /// <summary>
        /// Host: drops input whose named player is not the transport's sender. A client that
        /// names another player only silences itself, as in Godot.
        /// </summary>
        private bool ReceiveShipInput(int senderPeerId, ref MessageReader reader)
        {
            if (!WorldCodec.TryReadShipInput(ref reader, out var frame) || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (frame.ClaimedPeerId != senderPeerId)
            {
                _diagnostics.MessageDropped(MessageType.ShipInput, senderPeerId, MessageDropReason.WrongSender);
                return true;
            }

            ShipInputReceived?.Invoke(senderPeerId, frame.Movement, frame.Fire, frame.DeployMine, frame.Sequence);
            return true;
        }

        private void ApplyReady(int peerId, bool ready)
        {
            if (!_players.TryGetValue(peerId, out var player))
            {
                return;
            }

            player.IsReady = ready;

            if (IsHost)
            {
                var writer = _messenger.Begin(MessageType.ReadyState);
                writer.WriteInt(peerId);
                writer.WriteBool(ready);
                _messenger.SendToPlayers(ref writer);
            }

            RosterChanged?.Invoke();
        }

        private void ApplyAppearance(int peerId, int colorId, int styleId)
        {
            if (!_players.TryGetValue(peerId, out var player))
            {
                return;
            }

            player.ShipColorId = colorId;
            player.ShipStyleId = styleId;

            if (IsHost)
            {
                var writer = _messenger.Begin(MessageType.Appearance);
                writer.WriteInt(peerId);
                SessionCodec.WriteAppearance(ref writer, colorId, styleId);
                _messenger.SendToPlayers(ref writer);
            }

            RosterChanged?.Invoke();
        }

        /// <summary>Host: marks a player loaded once, and tells everyone.</summary>
        private void ApplyLoaded(int peerId)
        {
            if (!_players.TryGetValue(peerId, out var player) || player.InGame)
            {
                return;
            }

            player.InGame = true;

            var writer = _messenger.Begin(MessageType.PlayerLoaded);
            writer.WriteInt(peerId);
            _messenger.SendToPlayers(ref writer);

            PlayerLoaded?.Invoke(peerId);
            RosterChanged?.Invoke();
        }
    }
}
