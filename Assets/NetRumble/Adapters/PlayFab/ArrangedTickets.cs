// The matched tickets whose lobby the caller may still join: the ticket adapter fills it, the lobby adapter reads it.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Matchmaking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform.Networking;
using KitLobbyHandle = NetRumble.Adapters.PlayFab.Lobby.LobbyHandle;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The matched tickets whose lobby the caller may still join, each behind its <see cref="ArrangedLobbyReference"/>.
    /// The ticket adapter adds a ticket when its view shows the match, and removes it at the ticket's release.
    /// The lobby adapter's arranged join starts the PlayFab adapter's join through it.
    /// </summary>
    /// <remarks>
    /// The multiplayer side gives the same one to both adapters, so neither adapter holds the other.
    /// A reference is a number only: the arrangement of the match stays inside the PlayFab adapter,
    /// and no reference is used twice while the game runs. Use it on the main thread only.
    /// </remarks>
    internal sealed class ArrangedTickets
    {
        private readonly PlayerMatchmaking _kit;
        private readonly Dictionary<long, MatchTicketHandle> _tickets = new Dictionary<long, MatchTicketHandle>();
        private long _lastReference;

        /// <param name="kit">The PlayFab adapter's matchmaking,
        /// which holds the matched tickets and joins their lobbies.</param>
        /// <exception cref="ArgumentNullException"><paramref name="kit"/> is null.</exception>
        public ArrangedTickets(PlayerMatchmaking kit) => _kit = kit ?? throw new ArgumentNullException(nameof(kit));

        /// <summary>
        /// Adds a matched ticket that the caller holds, behind a new reference, and returns that reference.
        /// </summary>
        public ArrangedLobbyReference Add(MatchTicketHandle ticket)
        {
            _lastReference++;
            _tickets.Add(_lastReference, ticket);
            return new ArrangedLobbyReference(_lastReference);
        }

        /// <summary>
        /// Removes a reference, so that it joins nothing from here. An unknown reference changes nothing.
        /// </summary>
        public void Remove(ArrangedLobbyReference reference) => _tickets.Remove(reference.Value);

        /// <summary>
        /// Starts the PlayFab adapter's join of the lobby of the match that the reference
        /// names (<see cref="PlayerMatchmaking.JoinMatchLobby"/>). Returns false,
        /// and starts nothing, when the reference names no matched ticket that the caller holds.
        /// </summary>
        /// <param name="reference">The reference from the view of the matched ticket.</param>
        /// <param name="maxMembers">The size of the lobby, if this join makes it.</param>
        /// <param name="started">The PlayFab adapter's answer to the start of the join.</param>
        /// <param name="lobby">The lobby of the PlayFab adapter, when the join started.</param>
        /// <param name="operation">The join's operation in the PlayFab adapter, when the join started.</param>
        public bool TryJoinLobby(
            ArrangedLobbyReference reference,
            int maxMembers,
            out KitResult started,
            out KitLobbyHandle lobby,
            out OperationHandle operation)
        {
            if (reference.IsNone || !_tickets.TryGetValue(reference.Value, out var ticket))
            {
                started = default;
                lobby = default;
                operation = default;
                return false;
            }

            started = _kit.JoinMatchLobby(ticket, maxMembers, out lobby, out operation);
            return true;
        }
    }
}
