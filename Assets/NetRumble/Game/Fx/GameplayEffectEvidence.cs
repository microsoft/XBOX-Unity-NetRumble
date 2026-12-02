#nullable enable

using System;
using NetRumble.Core;

namespace NetRumble.Game.Fx
{
    public enum GameplayEffectRole : byte
    {
        Solo,
        Host,
        Guest,
    }

    public readonly struct GameplayEffectViewportPosition
    {
        public GameplayEffectViewportPosition(int xPercent, int yPercent)
        {
            if (xPercent < 0 || xPercent > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(xPercent));
            }

            if (yPercent < 0 || yPercent > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(yPercent));
            }

            IsInView = true;
            XPercent = xPercent;
            YPercent = yPercent;
        }

        public bool IsInView { get; }

        public int XPercent { get; }

        public int YPercent { get; }
    }

    public interface IGameplayEffectEvidence
    {
        void ShipDestructionPlayed(
            GameplayEffectRole role,
            GameplayEventSource source,
            GameplayEffectViewportPosition position);

        void MatchEnded(GameplayEffectSummary summary);
    }

    public sealed class GameplayEffectSummary
    {
        internal static readonly int SourceCount = Enum.GetValues(typeof(GameplayEventSource)).Length;

        private readonly int[] _counts;

        internal GameplayEffectSummary(
            GameplayEffectRole role,
            int[] counts,
            int shipDestroyedFactsSent,
            int shipDestroyedFactsReceived,
            int receivedGameplayEventMessages,
            int droppedGameplayEventMessages)
        {
            Role = role;
            _counts = (int[])counts.Clone();
            ShipDestroyedFactsSent = shipDestroyedFactsSent;
            ShipDestroyedFactsReceived = shipDestroyedFactsReceived;
            ReceivedGameplayEventMessages = receivedGameplayEventMessages;
            DroppedGameplayEventMessages = droppedGameplayEventMessages;
        }

        public GameplayEffectRole Role { get; }

        public int ShipDestroyedFactsSent { get; }

        public int ShipDestroyedFactsReceived { get; }

        public int ReceivedGameplayEventMessages { get; }

        public int DroppedGameplayEventMessages { get; }

        public int Count(GameplayEventType eventType, GameplayEventSource source)
        {
            var eventIndex = (int)eventType;
            var sourceIndex = (int)source;
            var index = (eventIndex * SourceCount) + sourceIndex;
            return eventIndex >= 0 && eventIndex < _counts.Length / SourceCount
                && sourceIndex >= 0 && sourceIndex < SourceCount ? _counts[index] : 0;
        }
    }

    internal sealed class NullGameplayEffectEvidence : IGameplayEffectEvidence
    {
        public static readonly NullGameplayEffectEvidence Instance = new NullGameplayEffectEvidence();

        private NullGameplayEffectEvidence()
        {
        }

        public void ShipDestructionPlayed(
            GameplayEffectRole role,
            GameplayEventSource source,
            GameplayEffectViewportPosition position)
        {
        }

        public void MatchEnded(GameplayEffectSummary summary)
        {
        }
    }
}
