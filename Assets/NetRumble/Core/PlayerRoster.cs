#nullable enable

using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace NetRumble.Core
{
    /// <summary>
    /// The players of one session, keyed by peer id.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The match network owns the roster and is the only code that adds or removes rows.
    /// Other code reads it. MonoGame NetRumble exposed a dictionary through an interface;
    /// this type keeps the same reads and lets a <c>foreach</c> run without allocating,
    /// which matters because the match director walks the roster during play.
    /// </para>
    /// </remarks>
    public sealed class PlayerRoster : IReadOnlyCollection<PlayerState>
    {
        private readonly Dictionary<int, PlayerState> _byPeerId = new Dictionary<int, PlayerState>();

        public int Count => _byPeerId.Count;

        public bool Contains(int peerId) => _byPeerId.ContainsKey(peerId);

        public bool TryGetValue(int peerId, [MaybeNullWhen(false)] out PlayerState player)
            => _byPeerId.TryGetValue(peerId, out player);

        /// <summary>Enumerates the rows without allocating.</summary>
        public Dictionary<int, PlayerState>.ValueCollection.Enumerator GetEnumerator()
            => _byPeerId.Values.GetEnumerator();

        IEnumerator<PlayerState> IEnumerable<PlayerState>.GetEnumerator() => GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Adds a row, or replaces the row with the same peer id.</summary>
        internal void Set(PlayerState player) => _byPeerId[player.PeerId] = player;

        internal bool Remove(int peerId) => _byPeerId.Remove(peerId);
    }
}
