// What every Quick Match of one player uses: the multiplayer services, the clock and the setup.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>What every Quick Match of one player uses: the multiplayer services, the clock and the setup.</summary>
    internal sealed class FlowContext
    {
        public FlowContext(MultiplayerServices services, IMonotonicClock clock, QuickMatchSetup setup)
        {
            Services = services ?? throw new ArgumentNullException(nameof(services));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Setup = setup ?? throw new ArgumentNullException(nameof(setup));
        }

        public MultiplayerServices Services { get; }

        public IMonotonicClock Clock { get; }

        public QuickMatchSetup Setup { get; }

        public MatchmakingTuning Tuning => Setup.Tuning;
    }
}
