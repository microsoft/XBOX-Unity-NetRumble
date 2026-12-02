// How a match of the play flow ended: with its results, or canceled because a player never finished loading.
#nullable enable

using System;
using NetRumble.Core.Net;

namespace NetRumble.Screens.Flow
{
    /// <summary>How a match ended: with its results, or canceled before it ran.</summary>
    public sealed class MatchOutcome
    {
        private MatchOutcome(MatchResult? result)
        {
            Result = result;
        }

        /// <summary>The match was canceled, because a player never finished loading it.</summary>
        public static MatchOutcome Canceled { get; } = new MatchOutcome(null);

        /// <summary>The results of the match, or null when the match was canceled.</summary>
        public MatchResult? Result { get; }

        /// <summary>True when the match was canceled before it ran.</summary>
        public bool WasCanceled => Result is null;

        /// <summary>A match that ended with these results.</summary>
        public static MatchOutcome Completed(MatchResult result)
            => new MatchOutcome(result ?? throw new ArgumentNullException(nameof(result)));
    }
}
