// Reports the game's achievement percents for its XBOX player: by the Achievements Manager once synced, else directly.
// Ported from Godot NetRumble achievement_service.gd.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// Reports the percent of each achievement of the game's own XBOX player to XBOX services,
    /// through the two paths that Microsoft documents: the Achievements Manager once it has synced the player,
    /// and the plain call (<c>XblAchievementsUpdateAchievementAsync</c>) before that.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Whose achievements.</b> Only the player of the main menu, and only while that player is the XBOX user of
    /// the game. <see cref="PlayerReady"/> names the player at each main menu, before the player's counters load.
    /// The reports come from the
    /// player's own counters, on the player's own device, so a host never reports for another player.
    /// </para>
    /// <para>
    /// <b>The two paths.</b> The first sync of the manager needs the internet. So the reporter adds the player to
    /// the manager only while the connection gate does not say that the device is surely offline, and it waits at
    /// most 30 seconds for that sync. Until the sync, and after a sync that failed, each report uses the plain call.
    /// Once the manager has synced the player, the reporter first reads the manager's cache of the achievement.
    /// When the cache holds the achievement unlocked, or at that percent or more,
    /// the report ends at once as kept, with no call, because the manager refuses such an update.
    /// When the manager refuses an update all the same, the cache decides again whether it holds the report.
    /// Any other refusal is a failure, and the plain call carries the report too, as Microsoft's example does.
    /// Microsoft documents both paths as working with no connection on PC and on the consoles: the system keeps
    /// the update and sends it when the connection comes back, also when the game does not run. A report that
    /// XBOX services already have, at that percent or more, or for an unlocked achievement, counts as delivered.
    /// </para>
    /// <para>
    /// <b>The catch-up.</b> XBOX services keep the highest percent, so a report again changes nothing there.
    /// The reporter reports each achievement above 0 percent again when the manager has synced the player,
    /// and when the connection gate stops saying that the device is surely offline. At the end of each match
    /// (<see cref="RetryUndelivered"/>), it reports again each achievement whose last report failed. The player's
    /// counters load again at each main menu, after each sign-in and each resume, and their tracker announces each
    /// achievement above 0 percent then, so those report everything again too. After a failed sync, the reporter
    /// tries the manager again only at the next main menu or the next return of the connection, never in a loop.
    /// </para>
    /// <para>
    /// <b>The records.</b> The host of the Gaming Runtime and <see cref="XboxServicesHost"/> each keep a record
    /// of a plain call until its callback has run, so neither the runtime nor XBOX services stop under it.
    /// The reporter takes the player out of the manager before the handle of the user closes
    /// (<c>XboxUsers.UserClosing</c>), and at the end before XBOX services clean up (<see cref="Dispose"/>).
    /// </para>
    /// <para>
    /// It writes no log line of its own. Its events give each report, each step of the manager and each catch-up,
    /// with the IDs of the title's achievements, percents and HRESULTs, never the player. A handler of those events
    /// that throws in the callback of a plain call goes to Unity's log, because that callback returns into native code.
    /// Use it on the main thread only. Only a build with "Build for Microsoft GDK" on compiles the GDK calls; in every
    /// other build, a report of an XBOX player ends at once as failed with <see cref="PlatformStatus.Unavailable"/>.
    /// </para>
    /// </remarks>
    public sealed class XboxAchievementReporter : IDisposable
    {
        private const int FirstId = 1;
        private const int LastId = 10;
        private const int MaxPercent = 100;

#if MICROSOFT_GDK_SUPPORT
        // The IDs of the title's achievements as the text that XBOX services take,
        // by their value, so a report makes no string.
        private static readonly string[] IdTexts = MakeIdTexts();
#endif

        private readonly GamingRuntimeHost _runtime;
        private readonly XboxServicesHost _services;
        private readonly XboxUsers _users;
        private readonly IConnectivity _connectivity;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();

        // By the value of the ID: the highest percent asked for the player in this session,
        // for the catch-up; the highest percent whose delivery is not known yet,
        // for the retry at the end of a match; and the plain calls that run.
        private readonly int[] _asked = new int[LastId + 1];
        private readonly int[] _undelivered = new int[LastId + 1];
        private readonly int[] _running = new int[LastId + 1];
#if MICROSOFT_GDK_SUPPORT
        private readonly XboxAchievementsManager _manager = new XboxAchievementsManager();

        // True when a trigger allows one add of the player to the manager.
        private bool _mayAddToManager;
#endif

        // The player of the main menu, and that player's XBOX user ID, or 0 for a player with no XBOX user.
        private PlatformUser? _player;
        private ulong _playerXuid;
        private bool _wasSurelyOffline;
        private bool _disposed;

        /// <param name="runtime">The host of the Gaming Runtime,
        /// whose queue runs the callbacks of the plain call.</param>
        /// <param name="services">The game's XBOX services, which give the services context of the plain call.</param>
        /// <param name="users">The XBOX user of the game.</param>
        /// <param name="connectivity">The device's connection,
        /// which allows the add of the player to the manager.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxAchievementReporter(
            GamingRuntimeHost runtime,
            XboxServicesHost services,
            XboxUsers users,
            IConnectivity connectivity)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _users = users ?? throw new ArgumentNullException(nameof(users));
            _connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            _wasSurelyOffline = connectivity.IsSurelyOffline;
#if MICROSOFT_GDK_SUPPORT
            _users.UserClosing += OnUserClosing;
#endif
        }

        /// <summary>A report ended: XBOX services took it, had it already, or it failed.</summary>
        public event Action<AchievementReportEnd>? ReportEnded;

#if MICROSOFT_GDK_SUPPORT
        /// <summary>The Achievements Manager took a step for the player.</summary>
        public event Action<AchievementManagerStep>? ManagerStepped;
#else
        /// <summary>The Achievements Manager took a step for the player.</summary>
        /// <remarks>
        /// A build without Unity's GDK support has no Achievements Manager, so this event never comes.
        /// </remarks>
        public event Action<AchievementManagerStep>? ManagerStepped
        {
            add { }
            remove { }
        }
#endif

        /// <summary>A catch-up reported this number of achievements again, at least one.</summary>
        public event Action<AchievementCatchUpTrigger, int>? CaughtUp;

        /// <summary>
        /// The main menu opened for <paramref name="player"/>, after a sign-in or a resume.
        /// Call it before the player's counters load, so their announcements report for this player.
        /// It forgets the reports of the last player, and it allows one more add of the player to the manager.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="player"/> is null.</exception>
        public void PlayerReady(PlatformUser player)
        {
            _thread.Verify();

            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_disposed)
            {
                return;
            }

            // The counters load next, and their tracker announces each achievement above 0 percent again.
            Array.Clear(_asked, 0, _asked.Length);
            Array.Clear(_undelivered, 0, _undelivered.Length);
            _player = player;
            _playerXuid = XuidOf(player);
#if MICROSOFT_GDK_SUPPORT
            _mayAddToManager = true;

            if (_manager.HasPlayer && _manager.PlayerXuid != _playerXuid)
            {
                RemoveFromManager(AchievementManagerRemoval.PlayerChanged);
            }
#endif
        }

        /// <summary>
        /// Reports the percent of an achievement for the player of the main menu, when that player is the XBOX user
        /// of the game. <see cref="ReportEnded"/> gives the end, at once or from the callback of the plain call.
        /// </summary>
        /// <param name="achievementId">The ID of the achievement on the title,
        /// 1 to 10. Another value does nothing.</param>
        /// <param name="percent">The percent, 1 to 100;
        /// 100 unlocks the achievement. Another value does nothing.</param>
        public void Report(int achievementId, int percent)
        {
            _thread.Verify();

            if (_disposed || achievementId < FirstId || achievementId > LastId || percent < 1 || percent > MaxPercent)
            {
                return;
            }

            _asked[achievementId] = Math.Max(_asked[achievementId], percent);
            _undelivered[achievementId] = Math.Max(_undelivered[achievementId], percent);
            _ = Send(achievementId, percent);
        }

        /// <summary>
        /// A match ended with its results: reports again each achievement whose last report failed,
        /// unless a plain call for it still runs. <see cref="CaughtUp"/> gives the count when it reported one at least.
        /// </summary>
        public void RetryUndelivered()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            int reported = 0;

            for (int id = FirstId; id <= LastId; id++)
            {
                if (_undelivered[id] > 0 && _running[id] == 0 && Send(id, _undelivered[id]))
                {
                    reported++;
                }
            }

            AnnounceCatchUp(AchievementCatchUpTrigger.MatchEnd, reported);
        }

        /// <summary>
        /// Moves the reports forward once a frame, after the host of the Gaming Runtime
        /// has run the GDK callbacks of the frame: the return of the connection,
        /// the add of the player to the manager, the manager's work, and the limit of its first sync.
        /// </summary>
        /// <param name="now">The time of the frame, on the game's real-time clock.</param>
        public void Update(TimeSpan now)
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            bool surelyOffline = _connectivity.IsSurelyOffline;
            bool connectionBack = _wasSurelyOffline && !surelyOffline;
            _wasSurelyOffline = surelyOffline;
#if MICROSOFT_GDK_SUPPORT

            if (connectionBack)
            {
                _mayAddToManager = true;
            }

            UpdateManager(now, surelyOffline);
#endif

            if (connectionBack)
            {
                CatchUp(AchievementCatchUpTrigger.Connection);
            }
        }

        /// <summary>
        /// The end: takes the player out of the manager, before XBOX services clean up,
        /// and drops the answers of the plain calls that still run. Their records stay until their callbacks.
        /// When the manager's first sync of the player still runs, the step
        /// <see cref="AchievementManagerStepKind.SyncNotEnded"/> comes first. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

#if MICROSOFT_GDK_SUPPORT
            _users.UserClosing -= OnUserClosing;

            if (_manager.HasPlayer)
            {
                // A line says that the end came before the first sync ended,
                // so a run can relate it to the cleanup of XBOX services.
                if (_manager.SyncRuns)
                {
                    Step(AchievementManagerStepKind.SyncNotEnded, 0, TimeSpan.Zero);
                }

                RemoveFromManager(AchievementManagerRemoval.End);
            }
#endif
            _disposed = true;
        }

        // The XBOX user ID of a player, from its decimal text, or 0 for a player with no XBOX user.
        private static ulong XuidOf(PlatformUser player)
            => ulong.TryParse(player.XboxUserId, NumberStyles.None, CultureInfo.InvariantCulture, out var xuid)
                ? xuid
                : 0;

        // True when the player of the main menu has an XBOX user ID, and the XBOX user of the game is that player.
        private bool IsOwnXboxPlayer()
            => _playerXuid != 0 && _player is { } player && _users.CurrentUser is { } current
                && string.Equals(current.XboxUserId, player.XboxUserId, StringComparison.Ordinal);

        // Reports each achievement above 0 percent again, unless a plain call for it still runs.
        private void CatchUp(AchievementCatchUpTrigger trigger)
        {
            int reported = 0;

            for (int id = FirstId; id <= LastId; id++)
            {
                if (_asked[id] > 0 && _running[id] == 0 && Send(id, _asked[id]))
                {
                    reported++;
                }
            }

            AnnounceCatchUp(trigger, reported);
        }

        private void AnnounceCatchUp(AchievementCatchUpTrigger trigger, int reported)
        {
            if (reported > 0)
            {
                CaughtUp?.Invoke(trigger, reported);
            }
        }

        // Sends one report through the manager or the plain call.
        // False when the player of the menu is not the XBOX user.
        private bool Send(int id, int percent)
        {
            if (!IsOwnXboxPlayer())
            {
                return false;
            }

#if MICROSOFT_GDK_SUPPORT
            if (_manager.IsSynced(_playerXuid))
            {
                var outcome = ReportThroughManager(id, percent);

                if (outcome != AchievementReportOutcome.Failed)
                {
                    return true;
                }
            }

            StartCall(id, percent);
#else
            End(
                id,
                percent,
                AchievementReportPath.Call,
                AchievementReportOutcome.Failed,
                0,
                PlatformStatus.Unavailable);
#endif
            return true;
        }

        private void End(
            int id,
            int percent,
            AchievementReportPath path,
            AchievementReportOutcome outcome,
            int code,
            PlatformStatus status)
        {
            if (outcome != AchievementReportOutcome.Failed && _undelivered[id] <= percent)
            {
                _undelivered[id] = 0;
            }

            ReportEnded?.Invoke(new AchievementReportEnd(id, percent, path, outcome, code, status));
        }

#if MICROSOFT_GDK_SUPPORT
        private void OnUserClosing()
        {
            if (!_disposed && _manager.HasPlayer)
            {
                RemoveFromManager(AchievementManagerRemoval.UserClosing);
            }
        }

        private static string[] MakeIdTexts()
        {
            var texts = new string[LastId + 1];

            for (int id = FirstId; id <= LastId; id++)
            {
                texts[id] = id.ToString(CultureInfo.InvariantCulture);
            }

            return texts;
        }

        // Reports through the synced manager. Its cache decides whether XBOX services have the report already,
        // never the HRESULT of a refused update: Microsoft documents E_NOT_VALID_STATE for an unlocked achievement, but
        // the manager answers E_UNEXPECTED (0x8000FFFF), a code that does not name its cause. A refusal reads the cache
        // again, because the read before the update can fail. A refusal that the cache does not explain is a failure.
        private AchievementReportOutcome ReportThroughManager(int id, int percent)
        {
            string achievementId = IdTexts[id];

            if (_manager.ReadCache(_playerXuid, achievementId).Holds(percent))
            {
                End(id, percent, AchievementReportPath.Cache, AchievementReportOutcome.Kept, 0, PlatformStatus.Ok);
                return AchievementReportOutcome.Kept;
            }

            int managed = _manager.Update(_playerXuid, achievementId, percent);
            var outcome = OutcomeOf(
                managed,
                Gdk.HR.FAILED(managed) && _manager.ReadCache(_playerXuid, achievementId).Holds(percent));
            End(id, percent, AchievementReportPath.Manager, outcome, managed, PlatformStatus.Ok);
            return outcome;
        }

        // A result of the plain call for a percent that XBOX services have, or for an unlocked achievement.
        private static bool AlreadyThroughCall(int result) => result == Gdk.HR.HTTP_E_STATUS_NOT_MODIFIED;

        private static AchievementReportOutcome OutcomeOf(int result, bool already)
            => Gdk.HR.SUCCEEDED(result) ? AchievementReportOutcome.Worked
                : already ? AchievementReportOutcome.Kept
                : AchievementReportOutcome.Failed;

        // Adds the player to the manager when a trigger allows it, and runs the manager's work while it has the player.
        private void UpdateManager(TimeSpan now, bool surelyOffline)
        {
            if (!_services.IsRunning || !IsOwnXboxPlayer() || _users.UserHandle is not { } user)
            {
                if (_manager.HasPlayer)
                {
                    RemoveFromManager(AchievementManagerRemoval.PlayerChanged);
                }

                return;
            }

            if (!_manager.HasPlayer)
            {
                // The first sync needs the internet, so the add waits while the device is surely offline.
                if (_mayAddToManager && !surelyOffline)
                {
                    _mayAddToManager = false;
                    int added = _manager.Add(user, _playerXuid, now);
                    bool worked = Gdk.HR.SUCCEEDED(added);
                    Step(
                        worked ? AchievementManagerStepKind.Added : AchievementManagerStepKind.AddFailed,
                        worked ? 0 : added,
                        TimeSpan.Zero);
                }

                return;
            }

            switch (_manager.Work(now, out int code))
            {
                case AchievementsManagerWork.Synced:
                    Step(AchievementManagerStepKind.Synced, 0, _manager.SinceAdd(now));
                    CatchUp(AchievementCatchUpTrigger.ManagerSynced);
                    break;

                case AchievementsManagerWork.Failed:
                    Step(AchievementManagerStepKind.Failed, code, _manager.SinceAdd(now));
                    _manager.Remove();
                    break;

                case AchievementsManagerWork.TimedOut:
                    Step(AchievementManagerStepKind.TimedOut, 0, _manager.SinceAdd(now));
                    _manager.Remove();
                    break;
            }
        }

        private void RemoveFromManager(AchievementManagerRemoval reason)
        {
            _manager.Remove();
            ManagerStepped?.Invoke(
                new AchievementManagerStep(AchievementManagerStepKind.Removed, 0, TimeSpan.Zero, reason));
        }

        private void Step(AchievementManagerStepKind kind, int code, TimeSpan sinceAdd)
            => ManagerStepped?.Invoke(new AchievementManagerStep(kind, code, sinceAdd, AchievementManagerRemoval.None));

        // Starts the plain call, with a record in the host of the
        // Gaming Runtime and in XBOX services until its callback.
        private void StartCall(int id, int percent)
        {
            if (!_runtime.IsRunning)
            {
                End(
                    id,
                    percent,
                    AchievementReportPath.Call,
                    AchievementReportOutcome.Failed,
                    0,
                    PlatformStatus.Unavailable);
                return;
            }

            var context = _services.TryGetContext(out var handle);

            if (context.Failed || handle is null)
            {
                End(
                    id,
                    percent,
                    AchievementReportPath.Call,
                    AchievementReportOutcome.Failed,
                    0,
                    context.Failed ? context.Status : PlatformStatus.Failed);
                return;
            }

            var call = new UpdateCall(this, id, percent, _runtime.BeginCall(), _services);
            _services.BeginCall();
            _running[id]++;

            // When the call cannot start, Unity's GDK package calls back at once with the failure.
            Gdk.SDK.XBL.XblAchievementsUpdateAchievementAsync(
                handle,
                _playerXuid,
                IdTexts[id],
                (uint)percent,
                call.Receive);
        }

        private void CallEnded(int id, int percent, int result)
        {
            if (_running[id] > 0)
            {
                _running[id]--;
            }

            if (!_disposed)
            {
                End(
                    id,
                    percent,
                    AchievementReportPath.Call,
                    OutcomeOf(result, AlreadyThroughCall(result)),
                    result,
                    PlatformStatus.Ok);
            }
        }

        /// <summary>
        /// One plain call, and the two records that it keeps until its callback has run.
        /// The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the call cannot start. The callback returns into native code, so it must not throw.
        /// </summary>
        private sealed class UpdateCall
        {
            private readonly XboxAchievementReporter _owner;
            private readonly int _id;
            private readonly int _percent;
            private readonly GdkCall _record;
            private readonly XboxServicesHost _services;

            public UpdateCall(
                XboxAchievementReporter owner,
                int id,
                int percent,
                GdkCall record,
                XboxServicesHost services)
            {
                _owner = owner;
                _id = id;
                _percent = percent;
                _record = record;
                _services = services;
            }

            public void Receive(int hresult)
            {
                try
                {
                    _owner.CallEnded(_id, _percent, hresult);
                }
                catch (Exception exception)
                {
                    UnityEngine.Debug.LogException(exception);
                }
                finally
                {
                    _services.EndCall();

                    // Last: nothing of the call is left open that nobody owns.
                    _record.End();
                }
            }
        }
#endif
    }
}
