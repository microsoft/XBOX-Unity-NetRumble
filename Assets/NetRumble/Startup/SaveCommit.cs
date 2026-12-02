// The commit of the player's saves when the game must keep its data: a suspend, the start of a sign-out, and the quit.
// Godot NetRumble commits its saves in services.gd and main.gd.
#nullable enable

using System;
using NetRumble.Game.Profile;

namespace NetRumble.Startup
{
    /// <summary>
    /// The commit of the player's saves at the moments when the game must keep its data: a
    /// suspend, the start of a sign-out of the XBOX account, and the quit.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game writes the match history when a match ends, the achievement counters when a match ends with results,
    /// and the player's settings when the player leaves the options and after each choice of the lobby.
    /// So a commit writes only what changed after those writes: the settings when a change still waits,
    /// for example after a save that failed, and the achievement counters when they changed after their last write,
    /// for example the kills of a match that a suspend ended. The outcome line counts the saves that the commit wrote:
    /// <c>saves commit worked files=0</c> when nothing waited, up to <c>files=2</c>. A write that fails gives
    /// <c>saves commit failed</c>, with the number of saves that the commit wrote. The commit writes only while
    /// the player's saves are ready, so a change of a player who has signed out is not written to anybody's saves.
    /// </para>
    /// <para>
    /// Godot asks a question when the commit before the quit fails: retry, or go back to the game.
    /// The quit drain has no step that shows a screen, so the game does not ask it yet, and the quit goes on.
    /// </para>
    /// </remarks>
    internal sealed class SaveCommit
    {
        private readonly SettingsStore _settings;
        private readonly AchievementStore _achievements;

        /// <param name="settings">The store of the player's settings, which writes a change that waits.</param>
        /// <param name="achievements">The store of the player's achievement counters,
        /// which writes counters that changed.</param>
        public SaveCommit(SettingsStore settings, AchievementStore achievements)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _achievements = achievements ?? throw new ArgumentNullException(nameof(achievements));
        }

        /// <summary>
        /// Commits what waits to be written, and writes the outcome line with the number of saves that it wrote.
        /// </summary>
        public void Commit() => Report(_settings.Commit(), _achievements.Commit());

        /// <summary>
        /// The step of a suspend: it commits, and says in a few words
        /// what the commit did, for the log of the suspend steps.
        /// </summary>
        public SuspendStepResult CommitForSuspend()
        {
            var settings = _settings.Commit();
            var achievements = _achievements.Commit();
            Report(settings, achievements);
            return SuspendStepResult.Done(Summary(settings) + "; " + Summary(achievements));
        }

        private static void Report(SettingsCommit settings, AchievementCommit achievements)
        {
            var written =
                (settings == SettingsCommit.Written ? 1 : 0) + (achievements == AchievementCommit.Written ? 1 : 0);

            if (settings == SettingsCommit.Failed || achievements == AchievementCommit.Failed)
            {
                SaveOutcomes.CommitFailed(written);
            }
            else
            {
                SaveOutcomes.Committed(written);
            }
        }

        // A value outside the enumeration is not an outcome. A missing outcome still shows as CS8509.
#pragma warning disable CS8524
        private static string Summary(SettingsCommit commit) => commit switch
        {
            SettingsCommit.NothingWaited => "no change of the settings waited to be written",
            SettingsCommit.Written => "the settings that had changed were written",
            SettingsCommit.Failed => "the write of the settings that had changed failed, so the change is not in the "
                + "saves",
            SettingsCommit.NotReady => "the player's saves were not ready, so the settings that had changed were not "
                + "written",
        };

        private static string Summary(AchievementCommit commit) => commit switch
        {
            AchievementCommit.NothingWaited => "no change of the achievement counters waited to be written",
            AchievementCommit.Written => "the achievement counters that had changed were written",
            AchievementCommit.Failed => "the write of the achievement counters failed, so the change is not in the "
                + "saves",
            AchievementCommit.NotReady => "the player's saves were not ready, so the achievement counters that had "
                + "changed were not written",
        };
#pragma warning restore CS8524
    }
}
