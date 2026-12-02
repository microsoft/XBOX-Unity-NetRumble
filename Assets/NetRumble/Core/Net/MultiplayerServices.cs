// The three multiplayer services that online play uses: lobbies, Party networks and match tickets.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The three multiplayer services that online play uses: lobbies, Party networks and match
    /// tickets, each behind NetRumble's own seam.
    /// </summary>
    /// <remarks>
    /// The start-up makes one, with the adapters of the services, and gives the same one to the
    /// shared cleanup and to the online flows. It holds no state of its own.
    /// </remarks>
    public sealed class MultiplayerServices
    {
        /// <exception cref="ArgumentNullException">A service is null.</exception>
        public MultiplayerServices(ILobbies lobbies, IPartyNetworks networks, IMatchTickets tickets)
        {
            Lobbies = lobbies ?? throw new ArgumentNullException(nameof(lobbies));
            Networks = networks ?? throw new ArgumentNullException(nameof(networks));
            Tickets = tickets ?? throw new ArgumentNullException(nameof(tickets));
        }

        /// <summary>The lobby service.</summary>
        public ILobbies Lobbies { get; }

        /// <summary>The Party network service.</summary>
        public IPartyNetworks Networks { get; }

        /// <summary>The match ticket service.</summary>
        public IMatchTickets Tickets { get; }

        /// <summary>
        /// True while any of the three services owes cleanup (<see cref="NetRumble.Platform.IServiceCleanup"/>).
        /// The debt is a state, so read it whenever a decision needs it.
        /// </summary>
        public bool OweCleanup => Lobbies.OwesCleanup || Networks.OwesCleanup || Tickets.OwesCleanup;
    }
}
