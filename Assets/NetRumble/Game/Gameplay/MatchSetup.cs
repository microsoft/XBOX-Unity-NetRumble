#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Game.Fx;
using NetRumble.Game.Rendering;

namespace NetRumble.Game.Gameplay
{
    /// <summary>What one match needs from the code that starts it.</summary>
    public sealed class MatchSetup
    {
        private readonly IRenderEvidence _renderEvidence = NullRenderEvidence.Instance;
        private IGameplayEffectEvidence _effectEvidence = NullGameplayEffectEvidence.Instance;

        /// <param name="network">
        /// The session: <see cref="OfflineMatchNetwork"/> for Practice. The match does not own
        /// it, so the next match can use it again.
        /// </param>
        /// <param name="gameMode">The rules, usually <see cref="TuningLibrary.Deathmatch"/>.</param>
        /// <param name="randomSeed">
        /// The seed of the simulation. The start-up code picks it, so the world reads no clock.
        /// </param>
        /// <param name="diagnostics">Where the match leaves its breadcrumbs.</param>
        public MatchSetup(IMatchNetwork network, GameModeConfig gameMode, int randomSeed, IMatchDiagnostics diagnostics)
        {
            Network = network ?? throw new ArgumentNullException(nameof(network));
            GameMode = gameMode ?? throw new ArgumentNullException(nameof(gameMode));
            RandomSeed = randomSeed;
            Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        }

        public IMatchNetwork Network { get; }

        public GameModeConfig GameMode { get; }

        public int RandomSeed { get; }

        public IMatchDiagnostics Diagnostics { get; }

        /// <summary>
        /// The power-up frequency from the start of the match, from 0 to 1, from the settings of
        /// the player who hosts it. Without a value, the match has the default of a new profile.
        /// </summary>
        public float PowerUpFrequency { get; init; } = ProfileDefaults.DefaultPowerUpFrequency;

        /// <summary>
        /// For the host of a Quick Match's first match only: the gate of its chosen players, which the director asks
        /// until the match runs, so the match starts with exactly them or not at all. Null for every other match.
        /// </summary>
        public IFirstMatchCohort? FirstMatchCohort { get; init; }

        /// <summary>
        /// Where the match reports how many passing lights it used. Without a value, the match reports nowhere.
        /// </summary>
        public IRenderEvidence RenderEvidence
        {
            get => _renderEvidence;
            init => _renderEvidence = value ?? throw new ArgumentNullException(nameof(value));
        }

        public IGameplayEffectEvidence EffectEvidence
        {
            get => _effectEvidence;
            init => _effectEvidence = value ?? throw new ArgumentNullException(nameof(value));
        }

        public GameplayEventDropRule EventDropRule { get; init; }
    }
}
