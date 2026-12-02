#nullable enable

using System.Collections.Generic;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// Roster order: people first by ascending peer id, then bots by descending peer id, as
    /// Godot sorts them. Every peer sorts the same way, so every peer gives the ships the
    /// same ids.
    /// </summary>
    internal sealed class RosterOrder : IComparer<PlayerState>
    {
        public static readonly RosterOrder Instance = new RosterOrder();

        private RosterOrder()
        {
        }

        public int Compare(PlayerState? x, PlayerState? y)
        {
            if (x is null || y is null)
            {
                return x is null ? (y is null ? 0 : -1) : 1;
            }

            if (x.IsBot != y.IsBot)
            {
                return x.IsBot ? 1 : -1;
            }

            return x.IsBot ? y.PeerId.CompareTo(x.PeerId) : x.PeerId.CompareTo(y.PeerId);
        }
    }

    /// <summary>
    /// Best score first. Equal scores keep the roster order, so a person places above a bot
    /// on the same score, as in Godot.
    /// </summary>
    internal sealed class ScoreOrder : IComparer<PlayerState>
    {
        public static readonly ScoreOrder Instance = new ScoreOrder();

        private ScoreOrder()
        {
        }

        public int Compare(PlayerState? x, PlayerState? y)
        {
            if (x is null || y is null)
            {
                return RosterOrder.Instance.Compare(x, y);
            }

            var byScore = y.Score.CompareTo(x.Score);
            return byScore != 0 ? byScore : RosterOrder.Instance.Compare(x, y);
        }
    }
}
