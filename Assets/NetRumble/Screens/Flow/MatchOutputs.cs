// Where the matches send their output: sound, breadcrumbs, light counts, match history, achievements and score posts.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Diagnostics;
using NetRumble.Game.Audio;
using NetRumble.Game.Fx;
using NetRumble.Game.Profile;
using NetRumble.Game.Rendering;
using NetRumble.Platform.Leaderboards;

namespace NetRumble.Screens.Flow
{
    /// <summary>
    /// Where the matches of the play flow send their output: the sound, at the levels of the mix
    /// and with the evidence that gets the counts of the sounds, the breadcrumbs of each match,
    /// the evidence that gets the counts of its passing lights, the gameplay effects and their evidence,
    /// the match history of the signed-in player, which keeps each match that ends, the achievement
    /// counters of that player, which count what the player does in each match, and the posts of the scores
    /// to the game's leaderboard, which take the player's final score of each finished online match.
    /// </summary>
    /// <remarks>
    /// The start-up owns every part, so they outlive each match and each flow. A release build gives
    /// <see cref="NullAudioEvidence"/>, <see cref="NullMatchDiagnostics"/> and <see cref="NullRenderEvidence"/>.
    /// Every build writes gameplay-effect outcomes, keeps the match history and the achievement counters,
    /// and posts the scores of online matches when the leaderboard's service runs.
    /// </remarks>
    public sealed class MatchOutputs
    {
        /// <param name="audio">The levels of the sound, and the evidence that gets the counts of the sounds.</param>
        /// <param name="diagnostics">Where a match leaves its breadcrumbs.</param>
        /// <param name="lights">Where a match reports how many passing lights it used.</param>
        /// <param name="history">The store of the signed-in player's match history,
        /// which keeps each match that ends.</param>
        /// <param name="achievements">The store of the signed-in player's achievement counters.</param>
        /// <param name="scores">The posts of the scores to the game's leaderboard.</param>
        public MatchOutputs(
            MatchAudio audio,
            IMatchDiagnostics diagnostics,
            IRenderEvidence lights,
            IGameplayEffectEvidence effects,
            MatchHistoryStore history,
            AchievementStore achievements,
            IScorePoster scores,
            GameplayEventDropRule eventDropRule = default)
        {
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
            Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            Lights = lights ?? throw new ArgumentNullException(nameof(lights));
            Effects = effects ?? throw new ArgumentNullException(nameof(effects));
            History = history ?? throw new ArgumentNullException(nameof(history));
            Achievements = achievements ?? throw new ArgumentNullException(nameof(achievements));
            Scores = scores ?? throw new ArgumentNullException(nameof(scores));
            EventDropRule = eventDropRule;
        }

        /// <summary>The levels of the sound, and the evidence that gets the counts of the sounds.</summary>
        public MatchAudio Audio { get; }

        /// <summary>Where a match leaves its breadcrumbs.</summary>
        public IMatchDiagnostics Diagnostics { get; }

        /// <summary>Where a match reports how many passing lights it used.</summary>
        public IRenderEvidence Lights { get; }

        public IGameplayEffectEvidence Effects { get; }

        /// <summary>The store of the signed-in player's match history, which keeps each match that ends.</summary>
        public MatchHistoryStore History { get; }

        /// <summary>
        /// The store of the signed-in player's achievement counters, which count what the player does in each match.
        /// </summary>
        public AchievementStore Achievements { get; }

        /// <summary>
        /// The posts of the scores to the game's leaderboard,
        /// which take the player's final score of each finished online match.
        /// </summary>
        public IScorePoster Scores { get; }

        public GameplayEventDropRule EventDropRule { get; }
    }
}
