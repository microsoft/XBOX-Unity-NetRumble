// The online flows of the signed-in player, Host Match with Join Match and Quick Match, as one value for the start-up.
#nullable enable

using System;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Online;

namespace NetRumble.Startup
{
    /// <summary>
    /// The online flows of the signed-in player: Host Match with Join Match, and Quick Match.
    /// The parts of the start-up that follow both flows take this one value: the player's activity,
    /// which offers their lobbies, and the current play, which ends them for an invitation.
    /// </summary>
    /// <remarks>The start-up makes it once, with the flows of online play. Use it on the main thread only.</remarks>
    internal sealed class OnlineFlows
    {
        /// <param name="hostAndJoin">Host Match and Join Match of the signed-in player.</param>
        /// <param name="quickMatch">Quick Match of the signed-in player.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public OnlineFlows(HostAndJoin hostAndJoin, QuickMatch quickMatch)
        {
            HostAndJoin = hostAndJoin ?? throw new ArgumentNullException(nameof(hostAndJoin));
            QuickMatch = quickMatch ?? throw new ArgumentNullException(nameof(quickMatch));
        }

        /// <summary>Host Match and Join Match of the signed-in player.</summary>
        public HostAndJoin HostAndJoin { get; }

        /// <summary>Quick Match of the signed-in player.</summary>
        public QuickMatch QuickMatch { get; }
    }
}
