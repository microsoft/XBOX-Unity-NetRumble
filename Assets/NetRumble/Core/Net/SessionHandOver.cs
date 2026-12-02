// What an online session still holds when it ends: its lobbies, its tickets and the requests it stopped waiting for.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// What an online session still holds when it ends: its lobbies, each with its Party network,
    /// its match tickets, and the requests that it stopped waiting for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The session fills one at its end, for every end: the player's leave, a failure, a sign-out
    /// or a suspend. Then it gives it to <see cref="OnlineSeat.Close"/>, and the shared cleanup
    /// takes over everything in it. The session keeps nothing back, so nothing is lost when the
    /// session object goes away.
    /// </para>
    /// <para>
    /// Put in every lobby and ticket that is not settled, also a ticket that the session released
    /// before its end, and every request that it made. Each add ignores the empty value of its type,
    /// so the session can add its fields as they are.
    /// </para>
    /// </remarks>
    public sealed class SessionHandOver
    {
        private readonly List<LobbyHandle> _lobbies = new List<LobbyHandle>();
        private readonly List<TicketHandle> _tickets = new List<TicketHandle>();
        private readonly List<RequestId> _lobbyRequests = new List<RequestId>();
        private readonly List<RequestId> _networkRequests = new List<RequestId>();

        /// <summary>The lobbies to leave, each with its Party network.</summary>
        internal IReadOnlyList<LobbyHandle> Lobbies => _lobbies;

        /// <summary>The tickets to release.</summary>
        internal IReadOnlyList<TicketHandle> Tickets => _tickets;

        /// <summary>The requests of the lobby service that may not be settled yet.</summary>
        internal IReadOnlyList<RequestId> LobbyRequests => _lobbyRequests;

        /// <summary>The requests of the Party network service that may not be settled yet.</summary>
        internal IReadOnlyList<RequestId> NetworkRequests => _networkRequests;

        /// <summary>A lobby that the session holds. The cleanup leaves its network, then the lobby.</summary>
        public void AddLobby(LobbyHandle lobby) => AddOnce(_lobbies, lobby, lobby.IsNone);

        /// <summary>
        /// A ticket that the session holds or released. The cleanup releases it, and waits until it is settled.
        /// </summary>
        public void AddTicket(TicketHandle ticket) => AddOnce(_tickets, ticket, ticket.IsNone);

        /// <summary>
        /// A request of the lobby service, open or answered. The cleanup gives an open one back
        /// with <see cref="IServiceRequests.Abandon"/>, and keeps each one until it is settled.
        /// </summary>
        public void AddLobbyRequest(RequestId request) => AddOnce(_lobbyRequests, request, request.IsNone);

        /// <summary>
        /// A request of the Party network service, open or answered. The cleanup gives an open one
        /// back with <see cref="IServiceRequests.Abandon"/>, and keeps each one until it is settled.
        /// </summary>
        public void AddNetworkRequest(RequestId request) => AddOnce(_networkRequests, request, request.IsNone);

        private static void AddOnce<T>(List<T> list, T value, bool isEmpty)
            where T : IEquatable<T>
        {
            if (!isEmpty && !list.Contains(value))
            {
                list.Add(value);
            }
        }
    }
}
