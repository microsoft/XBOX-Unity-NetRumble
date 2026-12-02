// The Achievements Manager of XBOX services for the game's one player: add, first sync, cache reads and removal.
#nullable enable

#if MICROSOFT_GDK_SUPPORT
using System;
using System.Globalization;
using Gdk = global::Unity.XGamingRuntime;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>What one frame of the manager's work gave.</summary>
    internal enum AchievementsManagerWork : byte
    {
        /// <summary>Nothing changed.</summary>
        Nothing,

        /// <summary>The first sync of the player ended.</summary>
        Synced,

        /// <summary>The work of the manager failed. The caller takes the player out.</summary>
        Failed,

        /// <summary>The first sync did not end within its limit. The caller takes the player out.</summary>
        TimedOut,
    }

    /// <summary>
    /// The Achievements Manager of XBOX services in Unity's GDK package, for one player at a time:
    /// it adds the player, runs the manager's work once a frame, tells when the first sync of the player's
    /// achievements has ended, reads the manager's cache of an achievement, and takes the player out again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The add starts the first sync, which needs the internet. The package gives no result of that sync:
    /// only the event of the synced player says that it worked. So the manager counts the sync as
    /// failed when the work of the manager fails, and when that event has not come within 30 seconds.
    /// The reporter then takes the player out, and reports with the plain call.
    /// </para>
    /// <para>
    /// The manager borrows the handle of the XBOX user, which <see cref="XboxUsers"/> owns,
    /// from the add until <see cref="Remove"/>. So take the player out before that handle closes,
    /// and before XBOX services clean up. Use it on the main thread only. It writes no log line.
    /// </para>
    /// </remarks>
    internal sealed class XboxAchievementsManager
    {
        // The longest wait for the first sync of a player. The package gives no result of the sync, only its event.
        private static readonly TimeSpan SyncLimit = TimeSpan.FromSeconds(30);

        private Gdk.XUserHandle? _user;
        private ulong _xuid;
        private TimeSpan _addedAt;
        private bool _synced;

        /// <summary>True from an add that worked until <see cref="Remove"/>.</summary>
        public bool HasPlayer => _user is not null;

        /// <summary>
        /// True while the first sync of the player runs: from an add that worked
        /// until the event of the synced player, or until <see cref="Remove"/>.
        /// </summary>
        public bool SyncRuns => _user is not null && !_synced;

        /// <summary>The XBOX user ID of the player in the manager, or 0.</summary>
        public ulong PlayerXuid => _xuid;

        /// <summary>The time from the add to <paramref name="now"/>, for the lines of the first sync.</summary>
        public TimeSpan SinceAdd(TimeSpan now) => now - _addedAt;

        /// <summary>
        /// True when the first sync of the player <paramref name="xuid"/> has ended, and the manager still says so.
        /// </summary>
        public bool IsSynced(ulong xuid)
            => _synced && _xuid == xuid && Gdk.HR.SUCCEEDED(Gdk.SDK.XBL.XblAchievementsManagerIsUserInitialized(xuid));

        /// <summary>
        /// Adds the player, which starts the first sync. One player at a time: take the last one out first.
        /// </summary>
        /// <returns>The HRESULT of the add.</returns>
        public int Add(Gdk.XUserHandle user, ulong xuid, TimeSpan now)
        {
            if (_user is not null)
            {
                throw new InvalidOperationException("The achievements manager has a player already.");
            }

            int result = Gdk.SDK.XBL.XblAchievementsManagerAddLocalUser(user);

            if (Gdk.HR.SUCCEEDED(result))
            {
                _user = user;
                _xuid = xuid;
                _addedAt = now;
                _synced = false;
            }

            return result;
        }

        /// <summary>
        /// Runs the work of the manager for this frame. Call it once a frame while <see cref="HasPlayer"/> is true.
        /// </summary>
        /// <param name="now">The time of the frame.</param>
        /// <param name="code">The HRESULT of the work that failed, or 0.</param>
        public AchievementsManagerWork Work(TimeSpan now, out int code)
        {
            code = 0;

            if (_user is null)
            {
                return AchievementsManagerWork.Nothing;
            }

            int result = Gdk.SDK.XBL.XblAchievementsManagerDoWork(out var events);

            if (Gdk.HR.FAILED(result))
            {
                code = result;
                return AchievementsManagerWork.Failed;
            }

            if (!_synced && events is not null)
            {
                foreach (var change in events)
                {
                    if (change is not null
                        && change.eventType == Gdk.XblAchievementsManagerEventType.LocalUserInitialStateSynced
                        && change.xboxUserId == _xuid)
                    {
                        _synced = true;
                        return AchievementsManagerWork.Synced;
                    }
                }
            }

            return !_synced && now - _addedAt >= SyncLimit
                ? AchievementsManagerWork.TimedOut
                : AchievementsManagerWork.Nothing;
        }

        /// <summary>Reports a percent through the manager. Use it only while <see cref="IsSynced"/> is true.</summary>
        /// <returns>The HRESULT of the update.</returns>
        public int Update(ulong xuid, string achievementId, int percent)
            => Gdk.SDK.XBL.XblAchievementsManagerUpdateAchievement(xuid, achievementId, (byte)percent);

        /// <summary>
        /// Reads what the manager's cache holds for one achievement of the player. Use it only while
        /// <see cref="IsSynced"/> is true. The cache changes only in the manager's work (<see cref="Work"/>),
        /// never at an update, so an update checks the cache that a read right before it saw.
        /// </summary>
        /// <returns>The achievement as the cache holds it, or a value that knows nothing when the read fails.</returns>
        public CachedAchievement ReadCache(ulong xuid, string achievementId)
        {
            if (Gdk.HR.FAILED(Gdk.SDK.XBL.XblAchievementsManagerGetAchievement(xuid, achievementId, out var result))
                || result is null)
            {
                return default;
            }

            try
            {
                return Gdk.HR.SUCCEEDED(
                    Gdk.SDK.XBL.XblAchievementsManagerResultGetAchievements(result, out var achievements))
                    && achievements is { Length: > 0 } && achievements[0] is { } achievement
                    ? CachedOf(achievement)
                    : default;
            }
            finally
            {
                Gdk.SDK.XBL.XblAchievementsManagerResultCloseHandle(result);
            }
        }

        /// <summary>
        /// Takes the player out of the manager, while the handle of
        /// the user is still open. Does nothing without a player.
        /// </summary>
        public void Remove()
        {
            var user = _user;
            _user = null;
            _xuid = 0;
            _synced = false;

            if (user is not null)
            {
                _ = Gdk.SDK.XBL.XblAchievementsManagerRemoveLocalUser(user);
            }
        }

        // The manager keeps the percent of a title's achievement as the current value of its one requirement,
        // whose target is 100, and it refuses an update of any other kind of achievement.
        // A requirement in another form gives no percent.
        private static CachedAchievement CachedOf(Gdk.XblAchievement achievement)
        {
            var requirements = achievement.Progression?.Requirements;
            int percent = requirements is { Length: 1 } && requirements[0] is { } requirement
                && PercentOf(requirement.TargetProgressValue) == 100
                ? PercentOf(requirement.CurrentProgressValue)
                : 0;

            return new CachedAchievement(
                achievement.ProgressState == Gdk.XblAchievementProgressState.Achieved,
                percent);
        }

        // A progress value of the cache as a whole number, or 0 when it is not one.
        private static int PercentOf(string? value)
            => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;
    }
}
#endif
