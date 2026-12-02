#nullable enable

using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net.Wire
{
    /// <summary>Who may send a message type.</summary>
    internal enum MessageSender : byte
    {
        /// <summary>Only the host, to the players.</summary>
        Host = 0,

        /// <summary>
        /// Only a player other than the host, to the host, about itself. The host attributes
        /// the message to the transport's sender, never to an id in the payload.
        /// </summary>
        Player = 1,
    }

    /// <summary>Which part of the game rules handles a message type.</summary>
    internal enum MessageRoute : byte
    {
        /// <summary>The match network: session, roster, match lifecycle and input.</summary>
        Session = 0,

        /// <summary>The matchmaking group channel.</summary>
        GroupFlow = 1,

        /// <summary>The world, through its channel.</summary>
        World = 2,
    }

    /// <summary>The rule for one message type.</summary>
    internal readonly struct MessageRule
    {
        public MessageRule(
            MessageSender sender,
            MessageDelivery delivery,
            int minPayload,
            int maxPayload,
            MessageRoute route)
        {
            Sender = sender;
            Delivery = delivery;
            MinPayload = minPayload;
            MaxPayload = maxPayload;
            Route = route;
        }

        public MessageSender Sender { get; }

        public MessageDelivery Delivery { get; }

        public int MinPayload { get; }

        public int MaxPayload { get; }

        public MessageRoute Route { get; }

        public bool AllowsPayloadLength(int length) => length >= MinPayload && length <= MaxPayload;
    }

    /// <summary>
    /// The single table of message rules: for each type, the one allowed sender,
    /// the delivery, the payload length limits, and the
    /// part of the game rules that handles it.
    /// </summary>
    /// <remarks>
    /// The sizes come from the codec next to each message's layout, so a layout change
    /// moves its limits with it.
    /// </remarks>
    internal static class MessageRules
    {
        /// <summary>Looks up the rule for a type byte. Fails for a byte that names no message.</summary>
        public static bool TryGet(byte rawType, out MessageType type, out MessageRule rule)
        {
            type = (MessageType)rawType;
            rule = For(type);
            return rule.MaxPayload >= 0;
        }

        /// <summary>The rule for <paramref name="type"/>. Every named type has one.</summary>
        public static MessageRule For(MessageType type) => type switch
        {
            MessageType.RequestIdentity => Host(MessageDelivery.Reliable, 0, 0),
            MessageType.SubmitIdentity => Player(
                MessageDelivery.Reliable,
                SessionCodec.IdentityMin,
                SessionCodec.IdentityMax),
            MessageType.RosterEntry => Host(
                MessageDelivery.Reliable,
                SessionCodec.RosterEntryMin,
                SessionCodec.RosterEntryMax),
            MessageType.PlayerLeft => Host(
                MessageDelivery.Reliable,
                SessionCodec.PeerIdBytes,
                SessionCodec.PeerIdBytes),
            MessageType.SubmitReady => Player(MessageDelivery.Reliable, WireSize.Bool, WireSize.Bool),
            MessageType.SubmitAppearance => Player(
                MessageDelivery.Reliable,
                SessionCodec.AppearanceBytes,
                SessionCodec.AppearanceBytes),
            MessageType.SubmitLoaded => Player(MessageDelivery.Reliable, 0, 0),
            MessageType.GameMode => Host(MessageDelivery.Reliable, WireSize.Byte, WireSize.Byte),
            MessageType.JoinRefused => Host(MessageDelivery.Reliable, SessionCodec.RefusalMin, SessionCodec.RefusalMax),
            MessageType.JoinAccepted => Host(MessageDelivery.Reliable, 0, 0),
            MessageType.JoinAdmission => Host(MessageDelivery.Reliable, WireSize.Bool, WireSize.Bool),
            MessageType.ReadyState => Host(
                MessageDelivery.Reliable,
                SessionCodec.ReadyStateBytes,
                SessionCodec.ReadyStateBytes),
            MessageType.Appearance => Host(
                MessageDelivery.Reliable,
                SessionCodec.PeerAppearanceBytes,
                SessionCodec.PeerAppearanceBytes),
            MessageType.PlayerLoaded => Host(
                MessageDelivery.Reliable,
                SessionCodec.PeerIdBytes,
                SessionCodec.PeerIdBytes),

            MessageType.MatchState => Host(MessageDelivery.Reliable, WireSize.Byte, WireSize.Byte),
            MessageType.Countdown => Host(MessageDelivery.Reliable, WireSize.Int, WireSize.Int),
            MessageType.MatchClock => Host(MessageDelivery.UnreliableSequenced, WireSize.Float, WireSize.Float),
            MessageType.ScoreUpdated => Host(
                MessageDelivery.Reliable,
                SessionCodec.ScoreBytes,
                SessionCodec.ScoreBytes),
            MessageType.MatchCompleted => Host(
                MessageDelivery.Reliable,
                SessionCodec.MatchCompletedMin,
                SessionCodec.MatchCompletedMax),
            MessageType.MatchReset => Host(MessageDelivery.Reliable, 0, 0),
            MessageType.MatchCanceled => Host(MessageDelivery.Reliable, 0, 0),

            MessageType.FlowPhase => Host(
                MessageDelivery.Reliable,
                GroupFlowCodec.PhaseMin,
                GroupFlowCodec.PhaseMax,
                MessageRoute.GroupFlow),
            MessageType.FlowAck => Player(
                MessageDelivery.Reliable,
                GroupFlowCodec.AckBytes,
                GroupFlowCodec.AckBytes,
                MessageRoute.GroupFlow),
            MessageType.FlowLeave => Player(
                MessageDelivery.Reliable,
                GroupFlowCodec.LeaveBytes,
                GroupFlowCodec.LeaveBytes,
                MessageRoute.GroupFlow),
            MessageType.FlowStateRequest => Player(
                MessageDelivery.Reliable,
                GroupFlowCodec.StateRequestBytes,
                GroupFlowCodec.StateRequestBytes,
                MessageRoute.GroupFlow),

            MessageType.MatchCreated => Host(
                MessageDelivery.Reliable,
                WorldCodec.MatchCreatedMin,
                WorldCodec.MatchCreatedMax,
                MessageRoute.World),
            MessageType.MatchStarting => Host(
                MessageDelivery.Reliable,
                WorldCodec.MatchStartingMin,
                WorldCodec.MatchStartingMax,
                MessageRoute.World),
            MessageType.WorldSnapshot => Host(
                MessageDelivery.UnreliableSequenced,
                WorldCodec.SnapshotMin,
                WorldCodec.SnapshotMax,
                MessageRoute.World),
            MessageType.ProjectileSpawned => Host(
                MessageDelivery.Reliable,
                WorldCodec.ProjectileSpawnedBytes,
                WorldCodec.ProjectileSpawnedBytes,
                MessageRoute.World),
            MessageType.ProjectileDetonated => Host(
                MessageDelivery.Reliable,
                WorldCodec.DetonatedMin,
                WorldCodec.DetonatedMax,
                MessageRoute.World),
            MessageType.PowerUpSpawned => Host(
                MessageDelivery.Reliable,
                WorldCodec.PowerUpSpawnedBytes,
                WorldCodec.PowerUpSpawnedBytes,
                MessageRoute.World),
            MessageType.PowerUpCollected => Host(
                MessageDelivery.Reliable,
                WorldCodec.PowerUpCollectedBytes,
                WorldCodec.PowerUpCollectedBytes,
                MessageRoute.World),
            MessageType.ShipSpawned => Host(
                MessageDelivery.Reliable,
                WorldCodec.ShipSpawnedBytes,
                WorldCodec.ShipSpawnedBytes,
                MessageRoute.World),
            MessageType.ShipDestroyed => Host(
                MessageDelivery.Reliable,
                WorldCodec.ShipDestroyedBytes,
                WorldCodec.ShipDestroyedBytes,
                MessageRoute.World),
            MessageType.GameplayEvent => Host(
                MessageDelivery.Unreliable,
                WorldCodec.GameplayEventBytes,
                WorldCodec.GameplayEventBytes,
                MessageRoute.World),
            MessageType.AsteroidSplit => Host(
                MessageDelivery.Reliable,
                WorldCodec.AsteroidSplitMin,
                WorldCodec.AsteroidSplitMax,
                MessageRoute.World),

            MessageType.ShipInput => Player(
                MessageDelivery.UnreliableSequenced,
                WorldCodec.ShipInputBytes,
                WorldCodec.ShipInputBytes),

            _ => new MessageRule(MessageSender.Host, MessageDelivery.Reliable, 0, -1, MessageRoute.Session),
        };

        private static MessageRule Host(
            MessageDelivery delivery,
            int minPayload,
            int maxPayload,
            MessageRoute route = MessageRoute.Session)
            => new MessageRule(MessageSender.Host, delivery, minPayload, maxPayload, route);

        private static MessageRule Player(
            MessageDelivery delivery,
            int minPayload,
            int maxPayload,
            MessageRoute route = MessageRoute.Session)
            => new MessageRule(MessageSender.Player, delivery, minPayload, maxPayload, route);
    }
}
