// The game's XBOX services: their start with the title's SCID, the player's services context, and their end.
#nullable enable

using System;
using NetRumble.Platform;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The game's owner of XBOX services in Unity's GDK package: it starts them once with the
    /// title's SCID (<c>XblInitialize</c>), holds the services context of the signed-in player for
    /// the game's own calls, and cleans XBOX services up at the end (<c>XblCleanup</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Who needs it.</b> The PlayFab adapter's Party owner checks XBOX privacy for each other player, and
    /// those checks make XBOX services contexts of their own. So the game starts XBOX services before
    /// it adds its player to Party. The game's own XBOX services calls, such as the check of a chat
    /// text and the reports of the achievements, use the context of this host. The achievements need
    /// XBOX services also without the PlayFab adapter, so the start-up starts them in every session in which
    /// the Gaming Runtime runs.
    /// </para>
    /// <para>
    /// <b>The context.</b> The host makes the context of the signed-in player when a call first needs
    /// it, and keeps it for that user. <see cref="CloseContext"/> closes it: at a sign-out, before the
    /// user's handle closes, and at the end. A call that runs keeps its own reference in XBOX services,
    /// so a close does not cut it.
    /// </para>
    /// <para>
    /// <b>The order at the end.</b> XBOX services close their contexts only while they run. So close
    /// the game's context first, take the player out of the achievements manager, and call
    /// <see cref="Cleanup"/> only after the PlayFab adapter's shutdown has
    /// ended with success, because the Party owner closes its contexts in that shutdown. The cleanup
    /// also waits for the game's own XBOX services calls: while one runs, it skips the cleanup and says
    /// so, and the end of the process reclaims XBOX services. The host of the Gaming Runtime keeps a
    /// record of the cleanup until the cleanup has answered, so the runtime stops after it.
    /// </para>
    /// <para>
    /// <b>The answer of the cleanup.</b> On PC, Unity's GDK package starts two native cleanups. The
    /// first takes XBOX services and cleans them up in steps on the queue of the Gaming Runtime host.
    /// The second repeats it, finds nothing left, and fails at once, during the call, with
    /// <c>E_XBL_NOT_INITIALIZED</c>. So the host counts that one failure at the start as the answer of
    /// the repeated cleanup, and the answer of the cleanup that started decides. Any other failure at
    /// the start, or two of them, means that no cleanup started. Closing the queue cancels the steps
    /// that are still pending, so <see cref="Cleanup"/> runs the queue's callbacks until the cleanup has
    /// answered, for at most 5 seconds. Without an answer, the record stays open, and the host of the
    /// Gaming Runtime keeps the runtime open until that answer or the end of the process.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK calls. In every other build,
    /// and while the Gaming Runtime does not run, the start gives <see cref="PlatformStatus.Unavailable"/>.
    /// Use the host on the main thread only. It writes no log line; a failed result names the GDK call
    /// and its code, never the player.
    /// </para>
    /// </remarks>
    public sealed class XboxServicesHost
    {
        // The SCID is a GUID in its 36-character text form, as XBOX services read it.
        private const int ScidLength = 36;

#if MICROSOFT_GDK_SUPPORT
        // The longest wait of the end for the answer of the cleanup, and the pause between
        // two runs of the queue's callbacks in it. The reports' queue uses the same limit and step.
        internal const int CleanupAnswerSeconds = 5;
        internal const int CleanupPollMilliseconds = 10;

        // E_PENDING: the cleanup gave no answer within its limit.
        private const int NoAnswer = unchecked((int)0x8000000A);

#endif
        private readonly GamingRuntimeHost _runtime;
        private readonly XboxUsers _users;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private int _runningCalls;
        private bool _cleanedUp;
#if MICROSOFT_GDK_SUPPORT
        private Gdk.XblContextHandle? _context;

        // The user of the handle that made the context. A new user of XboxUsers needs a new context.
        private Gdk.XUserHandle? _contextUser;

        // The answers of the cleanup, in two kinds. A failure that comes during the call of XblCleanup
        // is a native cleanup that could not start, because Unity's GDK package gives it at once.
        // Any other answer is the end of a native cleanup that started.
        private bool _inCleanupCall;
        private int _startFailures;
        private int _firstStartFailure;
        private bool _hasEndAnswer;
        private int _endAnswer;

        // The record of the cleanup in the host of the Gaming Runtime,
        // open until the cleanup that started has answered.
        private GdkCall? _cleanupRecord;
#endif

        /// <param name="runtime">The host of the Gaming Runtime,
        /// whose queue runs the callbacks of XBOX services.</param>
        /// <param name="users">The XBOX user of the game, whose handle makes the services context.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxServicesHost(GamingRuntimeHost runtime, XboxUsers users)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _users = users ?? throw new ArgumentNullException(nameof(users));
        }

        /// <summary>True from a start that worked until the cleanup.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>
        /// The HRESULT that decided a cleanup that failed: the answer of the cleanup, the failure of its
        /// start, or <c>E_PENDING</c> (<c>0x8000000A</c>) when no answer came within 5 seconds. 0 when no
        /// cleanup failed, also when the cleanup was skipped. The start-up reads it for its outcome line.
        /// </summary>
        public int CleanupCode { get; private set; }

        /// <summary>
        /// The time of the cleanup: from its start to the answer of the cleanup that started, or to the end of its 5
        /// seconds. Zero when no cleanup ran. The start-up writes it in its outcome line of a cleanup that worked.
        /// </summary>
        public TimeSpan CleanupDuration { get; private set; }

        /// <summary>
        /// Starts XBOX services with the title's SCID. Call it once, after the start of the host of the
        /// Gaming Runtime, and before the game adds its player to Party.
        /// </summary>
        /// <param name="scid">The SCID of the game configuration, from the title check.</param>
        /// <returns>
        /// Ok when XBOX services run. Unavailable in a build without the GDK, or while the Gaming
        /// Runtime does not run. Failed when the SCID is missing or not in its 36-character form, or
        /// when the GDK refused the start.
        /// </returns>
        /// <exception cref="InvalidOperationException">XBOX services have started before.</exception>
        public PlatformResult Start(string? scid)
        {
            _thread.Verify();

            if (IsRunning || _cleanedUp)
            {
                throw new InvalidOperationException("XBOX services start only once.");
            }

#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The Xbox Gaming Runtime does not run, so XBOX services do not start.");
            }

            if (scid is null || scid.Length != ScidLength || !Guid.TryParse(scid, out _))
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "The game configuration names no SCID in its 36-character form, so XBOX services do not start.");
            }

            int result = Gdk.SDK.XBL.XblInitialize(scid);

            if (Gdk.HR.FAILED(result))
            {
                return PlatformResult.Fail(PlatformStatus.Failed, GdkCallText.Describe("XblInitialize", result));
            }

            IsRunning = true;
            return PlatformResult.Ok();
#else
            return PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        /// <summary>
        /// Gets the services context of the signed-in player, and makes it when a call first needs it.
        /// Returns a failure when XBOX services do not run, when no XBOX user is there, or when the GDK
        /// refused the context. Never close the context: <see cref="CloseContext"/> does.
        /// </summary>
        internal PlatformResult TryGetContext(out Gdk.XblContextHandle? context)
        {
            _thread.Verify();
            context = null;

            if (!IsRunning)
            {
                return PlatformResult.Fail(PlatformStatus.Unavailable, "XBOX services do not run.");
            }

            var user = _users.UserHandle;

            if (user is null)
            {
                CloseContext();
                return PlatformResult.Fail(
                    PlatformStatus.NotSignedIn,
                    "No XBOX user is there, so no XBOX services context exists.");
            }

            // A context belongs to the user that made it, so another user needs a new one.
            if (_context is not null && !ReferenceEquals(_contextUser, user))
            {
                CloseContext();
            }

            if (_context is null)
            {
                int result = Gdk.SDK.XBL.XblContextCreateHandle(user, out var created);

                if (Gdk.HR.FAILED(result) || created is null)
                {
                    return PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XblContextCreateHandle", result));
                }

                _context = created;
                _contextUser = user;
            }

            context = _context;
            return PlatformResult.Ok();
        }
#endif

        /// <summary>
        /// Records a call of the game that uses XBOX services, from its start until its callback. The
        /// cleanup waits while one runs. The callback calls <see cref="EndCall"/>.
        /// </summary>
        internal void BeginCall() => _runningCalls++;

        /// <summary>Ends the record of a call that <see cref="BeginCall"/> started.</summary>
        internal void EndCall()
        {
            if (_runningCalls > 0)
            {
                _runningCalls--;
            }
        }

        /// <summary>
        /// Closes the services context of the signed-in player, if the host made one. Call it at a
        /// sign-out, before the user's handle closes, and at the end before <see cref="Cleanup"/>. A
        /// call that runs keeps its own reference in XBOX services. A second call does nothing.
        /// </summary>
        public void CloseContext()
        {
            _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
            var context = _context;
            _context = null;
            _contextUser = null;

            if (context is not null)
            {
                Gdk.SDK.XBL.XblContextCloseHandle(context);
            }
#endif
        }

        /// <summary>
        /// Cleans XBOX services up at the end: it closes the game's context, then reclaims what XBOX
        /// services hold, and waits for the answer of that cleanup. Call it once, only after the PlayFab adapter's
        /// shutdown has ended with success, and before the host of the Gaming Runtime stops. A second call
        /// does nothing.
        /// </summary>
        /// <returns>
        /// Ok when the cleanup answered with success, or when XBOX services never ran. Failed when the
        /// cleanup answered a failure, could not start, or gave no answer within 5 seconds; then
        /// <see cref="CleanupCode"/> gives the HRESULT. Failed, with the cleanup skipped, while a call of
        /// the game that uses XBOX services still runs: the end of the process reclaims them then.
        /// </returns>
        public PlatformResult Cleanup()
        {
            _thread.Verify();
            CloseContext();

            if (!IsRunning)
            {
                return PlatformResult.Ok();
            }

            if (_runningCalls > 0)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "A call of the game still uses XBOX services, so their cleanup is skipped.");
            }

            IsRunning = false;
            _cleanedUp = true;
#if MICROSOFT_GDK_SUPPORT
            var watch = System.Diagnostics.Stopwatch.StartNew();
            BeginCleanup();
            WaitForCleanupAnswer();
            CleanupDuration = watch.Elapsed;
            return CleanupResult();
#else
            return PlatformResult.Ok();
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        // Starts the native cleanup, with a record in the host of the Gaming Runtime that stays
        // open until the cleanup that started has answered, so the runtime stops after that answer.
        private void BeginCleanup()
        {
            var record = _runtime.BeginCall();
            _cleanupRecord = record;
            _inCleanupCall = true;

            try
            {
                Gdk.SDK.XBL.XblCleanup(OnCleanupAnswer);
            }
            catch (Exception exception)
            {
                // The rest of the end must still run, so an exception of
                // the package counts as a cleanup that could not start.
                OnCleanupAnswer(exception.HResult < 0 ? exception.HResult : Gdk.HR.E_FAIL);
            }
            finally
            {
                _inCleanupCall = false;
            }

            // No cleanup started, so no answer comes later.
            if (!CleanupStarted())
            {
                record.End();
            }
        }

        // Runs the queue's callbacks until the cleanup that started has answered, or until its limit.
        // The cleanup runs in steps on that queue, and closing the queue would cancel the steps that are still pending.
        private void WaitForCleanupAnswer()
        {
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp()
                + (CleanupAnswerSeconds * System.Diagnostics.Stopwatch.Frequency);

            while (IsCleanupRunning && System.Diagnostics.Stopwatch.GetTimestamp() < deadline)
            {
                _runtime.DispatchCompletions();

                if (IsCleanupRunning)
                {
                    System.Threading.Thread.Sleep(CleanupPollMilliseconds);
                }
            }
        }

        // True while a native cleanup that started has not answered.
        private bool IsCleanupRunning => !_hasEndAnswer && CleanupStarted();

        // The callback of the cleanup. Unity's GDK package calls it once for each native
        // cleanup that it starts: at once, during the call, for a cleanup that could not start,
        // and from the queue at the end of a cleanup that started.
        private void OnCleanupAnswer(int hresult)
        {
            if (_inCleanupCall && Gdk.HR.FAILED(hresult))
            {
                if (_startFailures == 0)
                {
                    _firstStartFailure = hresult;
                }

                _startFailures++;
                return;
            }

            // A failure among the ends counts, so a success of another end never hides it.
            if (!_hasEndAnswer || (!Gdk.HR.FAILED(_endAnswer) && Gdk.HR.FAILED(hresult)))
            {
                _endAnswer = hresult;
            }

            _hasEndAnswer = true;
            _cleanupRecord?.End();
        }

        // True when a native cleanup could start: no failure came at the start,
        // or only the one failure of the repeated cleanup.
        private bool CleanupStarted()
            => _startFailures == 0 || (_startFailures == 1 && _firstStartFailure == Gdk.HR.E_XBL_NOT_INITIALIZED);

        // The result of the cleanup for the start-up, with the HRESULT that decided a failure.
        private PlatformResult CleanupResult()
        {
            int decided = DecidingAnswer();

            if (!Gdk.HR.FAILED(decided))
            {
                return PlatformResult.Ok();
            }

            CleanupCode = decided;
            return decided == NoAnswer
                ? PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "XblCleanup gave no answer within " + CleanupAnswerSeconds + " seconds.")
                : PlatformResult.Fail(PlatformStatus.Failed, GdkCallText.Describe("XblCleanup", decided));
        }

        // The answer of the cleanup that started decides. Without a cleanup that started,
        // the failure of the start decides; without an answer, the missing answer does.
        private int DecidingAnswer()
        {
            if (!CleanupStarted())
            {
                return _firstStartFailure;
            }

            return _hasEndAnswer ? _endAnswer : NoAnswer;
        }
#endif
    }
}
