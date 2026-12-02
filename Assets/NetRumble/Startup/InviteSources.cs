// What the router of invitations reads and drives from online play: requests to join, look-ups, joins and cleanup.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Social;

namespace NetRumble.Startup
{
    /// <summary>
    /// What the router of invitations reads and drives from online play, as one value: the requests to join, the
    /// look-up of a player's activity, the join of an invitation, the shared cleanup, the current play and the clock.
    /// </summary>
    /// <remarks>Online play makes it once, when it makes the router. Use it on the main thread only.</remarks>
    internal sealed class InviteSources
    {
        /// <param name="requests">The requests to join from outside the game's menus.</param>
        /// <param name="lookUp">The look-up of the activity of the player that a request names.</param>
        /// <param name="join">The join of an invitation.</param>
        /// <param name="cleanup">The shared cleanup, whose readiness every join waits for.</param>
        /// <param name="play">What the player plays now.</param>
        /// <param name="clock">The clock of the online flows.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InviteSources(
            IJoinRequests requests,
            IActivityLookup lookUp,
            InviteJoin join,
            MultiplayerCleanup cleanup,
            CurrentPlay play,
            IMonotonicClock clock,
            IConnectivity connectivity)
        {
            Requests = requests ?? throw new ArgumentNullException(nameof(requests));
            LookUp = lookUp ?? throw new ArgumentNullException(nameof(lookUp));
            Join = join ?? throw new ArgumentNullException(nameof(join));
            Cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
            Play = play ?? throw new ArgumentNullException(nameof(play));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
        }

        /// <summary>The requests to join from outside the game's menus.</summary>
        public IJoinRequests Requests { get; }

        /// <summary>The look-up of the activity of the player that a request names.</summary>
        public IActivityLookup LookUp { get; }

        /// <summary>The join of an invitation.</summary>
        public InviteJoin Join { get; }

        /// <summary>The shared cleanup, whose readiness every join waits for.</summary>
        public MultiplayerCleanup Cleanup { get; }

        /// <summary>What the player plays now.</summary>
        public CurrentPlay Play { get; }

        /// <summary>The clock of the online flows.</summary>
        public IMonotonicClock Clock { get; }

        public IConnectivity Connectivity { get; }
    }
}
