// Progress that the achievement tracker adds to the counting achievements, and that no save holds.
#nullable enable

namespace NetRumble.Game.Profile
{
    /// <summary>
    /// Progress that the achievement tracker adds to the counting achievements, and that no save holds
    /// (<see cref="AchievementTracker.HeadStart"/>).
    /// </summary>
    public interface IAchievementHeadStart
    {
        /// <summary>
        /// The head start for the counters that play counted. The tracker adds its asteroids and kills to the counting
        /// achievements of those counts, and joins its sets to the sets of play.
        /// </summary>
        AchievementCounters For(in AchievementCounters counted);
    }
}