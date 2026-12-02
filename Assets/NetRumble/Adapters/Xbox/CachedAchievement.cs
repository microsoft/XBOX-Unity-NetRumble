// What the Achievements Manager's cache holds for one achievement, and the rule for whether XBOX has a percent already.
#nullable enable

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// What the synced cache of the Achievements Manager holds for one achievement of the player:
    /// whether it is unlocked, and its percent. <see cref="Holds"/> is the
    /// reporter's one rule for a report that XBOX services have already.
    /// </summary>
    /// <remarks>
    /// The default value knows nothing: it is not unlocked and has no percent, so it holds no report.
    /// A read of the cache that fails gives that value, so the update goes ahead and the manager's own answer counts.
    /// </remarks>
    internal readonly struct CachedAchievement
    {
        private readonly bool _unlocked;
        private readonly int _percent;

        /// <param name="unlocked">True when the cache holds the achievement unlocked.</param>
        /// <param name="percent">The percent in the cache,
        /// or 0 when the cache gives none that the reporter can read.</param>
        public CachedAchievement(bool unlocked, int percent)
        {
            _unlocked = unlocked;
            _percent = percent;
        }

        /// <summary>
        /// True when the cache holds the achievement unlocked, or at <paramref name="percent"/> or more.
        /// XBOX services then have the report already, and the manager refuses its update.
        /// </summary>
        /// <param name="percent">The percent of the report, 1 to 100.</param>
        public bool Holds(int percent) => _unlocked || _percent >= percent;
    }
}
