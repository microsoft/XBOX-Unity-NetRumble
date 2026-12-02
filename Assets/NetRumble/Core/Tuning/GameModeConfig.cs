// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/GameModeConfig.cs at ff49202 (MIT).
#nullable enable

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// The match rules, ported from <c>scripts/gameplay/tuning/game_mode_config.gd</c>.
    /// </summary>
    /// <remarks>
    /// The rules travel together - score, clock and roster size are one coherent set - so
    /// the match director takes one instance. Instances are immutable; a development build
    /// that shortens the match makes a copy with <see cref="WithTimeLimit"/>.
    /// </remarks>
    public sealed record GameModeConfig
    {
        /// <summary>Which mode these rules belong to. Achievement rules key on it.</summary>
        public GameModeType ModeType { get; init; }

        public string DisplayName { get; init; } = string.Empty;

        public int PlayerCount { get; init; }

        public int TargetScore { get; init; }

        /// <summary>Match length in seconds.</summary>
        public float TimeLimit { get; init; }

        /// <summary>
        /// A copy with a shorter match length, for the development switch that lets an
        /// unattended run reach the end of a match.
        /// </summary>
        /// <param name="seconds">New limit. Values of zero or less return this instance.</param>
        public GameModeConfig WithTimeLimit(float seconds)
            => seconds <= 0.0f ? this : this with { TimeLimit = seconds };
    }
}
