// Sends a report of another player to XBOX reputation feedback, through a function that Unity's GDK package lacks.
// Ported from Godot NetRumble moderation_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Threading;
using NetRumble.Platform;
using NetRumble.Platform.Social;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// Sends a report of another player to the reputation feedback of XBOX services
    /// (<c>XblSocialSubmitReputationFeedbackAsync</c>), with a deadline for each report.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The binding.</b> Unity's GDK package has the kinds of reputation feedback, but no call that sends one.
    /// So this class imports that one function from the library of XBOX services that the package loads
    /// for its own calls. It gives the function the services context of <see cref="XboxServicesHost"/>,
    /// the kind of feedback of the reason, and the package's own async block,
    /// whose native callback the package marks for IL2CPP. A report gives no text of its own, as in Godot.
    /// </para>
    /// <para>
    /// <b>The queue.</b> The class owns the task queue of its calls, and it never uses the private
    /// queue of Unity's GDK package. XBOX services do the work of a report on the thread pool,
    /// and <see cref="Update"/> runs the callbacks of the queue on the main thread, so the result is taken there.
    /// The class makes the queue for its first report, and <see cref="Dispose"/> ends the queue and closes it.
    /// </para>
    /// <para>
    /// <b>The requests.</b> <see cref="Send"/> notes a report, and the next <see cref="Update"/> starts it,
    /// so no report starts inside a call of a screen. Each report gets one answer, from <see cref="Update"/>:
    /// when XBOX services answered, when the report could not start, or at its deadline.
    /// At the deadline, the class cancels the call, and it keeps the call until its callback.
    /// <see cref="Ended"/> gives the start-up the same end, with its HRESULT and its time, for the outcome line.
    /// </para>
    /// <para>
    /// <b>Without the function.</b> When the library or the function is missing, the import fails at the first report.
    /// That report ends with <see cref="PlatformStatus.Unavailable"/>, and <see cref="IsAvailable"/>
    /// is false from then on, so the screens open the profile card in place of a report.
    /// </para>
    /// <para>
    /// The host of the Gaming Runtime and <see cref="XboxServicesHost"/> each keep a record of a
    /// report until its callback has run, so neither the runtime nor XBOX services stop under it.
    /// An Xbox ID names a player, and a reason tells about one: the class never writes either to a log,
    /// and <see cref="Ended"/> holds neither. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxPlayerReports : IPlayerReports, IDisposable
    {
#if MICROSOFT_GDK_SUPPORT
#if !UNITY_STANDALONE_WIN && ENABLE_IL2CPP
        // The library of XBOX services that Unity's GDK package calls: linked into the player on a console.
        private const string XboxServicesLibrary = "__Internal";
#else
        // The library of XBOX services that Unity's GDK package calls: a library of the player on PC.
        private const string XboxServicesLibrary = "Microsoft.Xbox.Services.GDK.C.Thunks";
#endif

        // The reason text of every report: empty, as Godot sends it. The function reads a terminated UTF-8 text.
        private static readonly byte[] NoReasonText = { 0 };

#endif
        private readonly GamingRuntimeHost _runtime;
        private readonly XboxServicesHost _services;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan _budget;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();

        // Every report from its request until its answer went out and its callback has run.
        private readonly List<Report> _reports = new List<Report>();

        // The reports that this update answered, in the order of their requests.
        // Reused, so an update allocates nothing.
        private readonly List<Report> _answered = new List<Report>();
        private readonly Predicate<Report> _isDone = report => report.IsAnswered && !report.HoldsRecords;
        private long _lastRequest;
        private bool _functionMissing;
        private bool _disposed;
#if MICROSOFT_GDK_SUPPORT
        private Gdk.XTaskQueueHandle? _queue;

        // Set by the callback of the queue's end, which can run on another thread.
        private volatile bool _queueEnded;
#endif

        /// <param name="runtime">The host of the Gaming Runtime,
        /// which keeps a record of each report until its callback.</param>
        /// <param name="services">The game's XBOX services, which give the services context.</param>
        /// <param name="clock">The clock of the deadlines of the reports.</param>
        /// <param name="budget">The deadline of each report, from its request.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="budget"/> is not positive.</exception>
        public XboxPlayerReports(
            GamingRuntimeHost runtime,
            XboxServicesHost services,
            IMonotonicClock clock,
            TimeSpan budget)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));

            if (budget <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(budget), "A report needs a positive deadline.");
            }

            _budget = budget;
        }

        /// <inheritdoc />
        public event Action<RequestId, PlatformResult>? Sent;

        /// <summary>
        /// A report ended: the same end as <see cref="Sent"/>, with its HRESULT and its time,
        /// for the start-up's outcome line. Raised from <see cref="Update"/>, before <see cref="Sent"/>.
        /// </summary>
        public event Action<XboxCallEnd>? Ended;

        /// <inheritdoc />
        public bool IsAvailable
        {
            get
            {
                _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
                return !_functionMissing;
#else
                return false;
#endif
            }
        }

        /// <inheritdoc />
        /// <exception cref="ObjectDisposedException">The end of the game has disposed the reports.</exception>
        public RequestId Send(string confirmedXboxUserId, ReportReason reason)
        {
            _thread.Verify();

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(XboxPlayerReports));
            }

            var xboxUserId = XboxUserIdText.Parse(confirmedXboxUserId, nameof(confirmedXboxUserId));

            if (!Enum.IsDefined(typeof(ReportReason), reason))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reason),
                    "A report has one of the reasons of ReportReason.");
            }

            var request = new RequestId(++_lastRequest);
            _reports.Add(
                new Report(
                    request,
                    xboxUserId,
                    reason,
                    _clock.NowMilliseconds,
                    Deadline.After(_clock, _budget),
                    _services));
            return request;
        }

        /// <summary>
        /// Runs the callbacks of the reports' queue, starts the reports that wait,
        /// and answers each report that ended or reached its deadline. Call it once a frame.
        /// Raises <see cref="Ended"/> and then <see cref="Sent"/> for each answer.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

#if MICROSOFT_GDK_SUPPORT
            RunCallbacks();
#endif

            foreach (var report in _reports)
            {
                if (report.IsAnswered)
                {
                    continue;
                }

                if (!report.HasStarted)
                {
                    Start(report);
                }

                if (!report.HasResult && report.Deadline.HasPassed(_clock))
                {
                    report.TimeOut();
#if MICROSOFT_GDK_SUPPORT
                    report.Cancel();
#endif
                }

                if (report.HasResult)
                {
                    report.MarkAnswered();
                    _answered.Add(report);
                }
            }

            // Also a report that its deadline answered goes once its late callback has ended its records.
            _reports.RemoveAll(_isDone);

            if (_answered.Count == 0)
            {
                return;
            }

            foreach (var report in _answered)
            {
                Ended?.Invoke(
                    new XboxCallEnd(
                        report.Result,
                        report.Code,
                        TimeSpan.FromMilliseconds(_clock.NowMilliseconds - report.RequestedAt)));
                Sent?.Invoke(report.Request, report.Result);
            }

            _answered.Clear();
        }

        /// <summary>
        /// The end of the game: the reports that wait never start, each call that runs is cancelled,
        /// and the queue ends and closes. The end runs the queue's callbacks until the queue has ended,
        /// for at most 5 seconds, the wait of the cleanup of XBOX services, so the records of the calls end
        /// before the Gaming Runtime stops. When the queue does not end in that time, a record can stay open,
        /// and the host of the Gaming Runtime keeps the runtime open for it. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            _disposed = true;
#if MICROSOFT_GDK_SUPPORT
            if (_queue is not { } queue)
            {
                return;
            }

            _queue = null;

            foreach (var report in _reports)
            {
                report.Cancel();
            }

            EndQueue(queue);
            queue.Close();
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        // XBOX services' own function for one report: the services context, the reported player, the kind of feedback,
        // no multiplayer session, the reason text, no evidence, and the async block of the call.
        [DllImport(XboxServicesLibrary, CallingConvention = CallingConvention.StdCall)]
        private static extern int XblSocialSubmitReputationFeedbackAsync(
            IntPtr xboxLiveContext,
            ulong xboxUserId,
            Gdk.XblReputationFeedbackType reputationFeedbackType,
            IntPtr sessionReference,
            byte[] reasonMessage,
            IntPtr evidenceResourceId,
            IntPtr async);

        // The kind of reputation feedback of each reason, as Godot sends them.
        private static Gdk.XblReputationFeedbackType KindOf(ReportReason reason) => reason switch
        {
            ReportReason.AbusiveVoice => Gdk.XblReputationFeedbackType.CommunicationsAbusiveVoice,
            ReportReason.InappropriateMessages => Gdk.XblReputationFeedbackType.InappropriateUserGeneratedContent,
            ReportReason.UnsportingBehavior => Gdk.XblReputationFeedbackType.FairPlayUnsporting,
            ReportReason.Cheating => Gdk.XblReputationFeedbackType.FairPlayCheater,
            _ => throw new ArgumentOutOfRangeException(
                nameof(reason),
                "A report has one of the reasons of ReportReason."),
        };

        private void Start(Report report)
        {
            report.MarkStarted();

            if (_functionMissing)
            {
                report.Finish(FunctionMissing(), 0);
                return;
            }

            if (!_runtime.IsRunning)
            {
                report.Finish(
                    PlatformResult.Fail(
                        PlatformStatus.Unavailable,
                        "The Xbox Gaming Runtime does not run, so no report can start."),
                    0);
                return;
            }

            var context = _services.TryGetContext(out var handle);

            if (context.Failed || handle is null)
            {
                report.Finish(
                    context.Failed
                        ? context
                        : PlatformResult.Fail(PlatformStatus.Failed, "XBOX services gave no services context."),
                    0);
                return;
            }

            if (!TryGetQueue(out var queue, out int queueCode))
            {
                report.Finish(
                    PlatformResult.Fail(PlatformStatus.Failed, GdkCallText.Describe("XTaskQueueCreate", queueCode)),
                    queueCode);
                return;
            }

            report.Begin(_runtime.BeginCall());
            var block = new Gdk.XAsyncBlock(queue, report.Receive, IntPtr.Zero);
            int started;

            try
            {
                started = XblSocialSubmitReputationFeedbackAsync(
                    handle.Handle,
                    report.XboxUserId,
                    KindOf(report.Reason),
                    IntPtr.Zero,
                    NoReasonText,
                    IntPtr.Zero,
                    block.InteropPtr);
            }
            catch (Exception exception) when (exception is DllNotFoundException
                || exception is EntryPointNotFoundException)
            {
                // The player has no such library or function,
                // so no report can go from now on, and the profile card takes them.
                _functionMissing = true;
                block.Dispose();
                report.Finish(FunctionMissing(), 0);
                return;
            }

            // A call that cannot start never calls back, so it ends here, as the package's own calls do.
            if (Gdk.HR.FAILED(started))
            {
                block.Dispose();
                report.Finish(
                    PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XblSocialSubmitReputationFeedbackAsync", started)),
                    started);
                return;
            }

            report.Keep(block);
        }

        private static PlatformResult FunctionMissing()
            => PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "The library of XBOX services has no function for reports, so the profile card takes them.");

        // The queue of the reports, made for the first report: XBOX services work on the thread pool,
        // and each callback waits for the dispatch of the main thread.
        private bool TryGetQueue([NotNullWhen(true)] out Gdk.XTaskQueueHandle? queue, out int code)
        {
            code = 0;

            if (_queue is null)
            {
                code = Gdk.SDK.XTaskQueueCreate(
                    Gdk.XTaskQueueDispatchMode.ThreadPool,
                    Gdk.XTaskQueueDispatchMode.Manual,
                    out var made);

                if (Gdk.HR.FAILED(code) || made is null)
                {
                    queue = null;
                    return false;
                }

                _queue = made;
            }

            queue = _queue;
            return true;
        }

        // Runs the callbacks of the queue that are ready, on the main thread: at most as many as one
        // dispatch of the host of the Gaming Runtime, so a burst of callbacks cannot stall a frame.
        private void RunCallbacks()
        {
            if (_queue is not { } queue)
            {
                return;
            }

            for (var count = 0; count < GamingRuntimeHost.MaxCallbacksPerDispatch; count++)
            {
                if (!Gdk.SDK.XTaskQueueDispatch(queue, Gdk.XTaskQueuePort.Completion, 0))
                {
                    return;
                }
            }
        }

        // Ends the queue, and runs its callbacks until it has ended or the wait of the cleanup of XBOX
        // services has passed. The queue calls back the cancelled calls first, so their records end.
        private void EndQueue(Gdk.XTaskQueueHandle queue)
        {
            if (Gdk.HR.FAILED(
                Gdk.SDK.XTaskQueueTerminate(queue, false, IntPtr.Zero, _ => _queueEnded = true, out var ending)))
            {
                return;
            }

            long deadline = Stopwatch.GetTimestamp() + (XboxServicesHost.CleanupAnswerSeconds * Stopwatch.Frequency);

            while (!_queueEnded && Stopwatch.GetTimestamp() < deadline)
            {
                // Each dispatch runs one callback that is ready.
                while (Gdk.SDK.XTaskQueueDispatch(queue, Gdk.XTaskQueuePort.Completion, 0))
                {
                    if (_queueEnded)
                    {
                        break;
                    }
                }

                if (!_queueEnded)
                {
                    Thread.Sleep(XboxServicesHost.CleanupPollMilliseconds);
                }
            }

            // The handle of the end's callback keeps the callback alive. It may go only once the queue has called it.
            if (_queueEnded)
            {
                ending.Dispose();
            }
        }
#else
        private void Start(Report report)
        {
            report.MarkStarted();
            report.Finish(
                PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT)."),
                0);
        }
#endif

        /// <summary>
        /// One report: its request, its deadline, its answer, the async block of its call,
        /// and the two records that it keeps until its callback has run. The callback runs on the main thread,
        /// in the dispatch of the class's queue. It returns into native code, so it must not throw.
        /// </summary>
        private sealed class Report
        {
            private readonly XboxServicesHost _services;
            private GdkCall? _record;
#if MICROSOFT_GDK_SUPPORT
            private Gdk.XAsyncBlock? _block;
#endif

            public Report(
                RequestId request,
                ulong xboxUserId,
                ReportReason reason,
                long requestedAt,
                Deadline deadline,
                XboxServicesHost services)
            {
                Request = request;
                XboxUserId = xboxUserId;
                Reason = reason;
                RequestedAt = requestedAt;
                Deadline = deadline;
                _services = services;
            }

            public RequestId Request { get; }

            public ulong XboxUserId { get; }

            public ReportReason Reason { get; }

            /// <summary>The reading of the clock at the request.</summary>
            public long RequestedAt { get; }

            public Deadline Deadline { get; }

            public bool HasStarted { get; private set; }

            /// <summary>True once the report has the result that its answer gives.</summary>
            public bool HasResult { get; private set; }

            public bool IsAnswered { get; private set; }

            /// <summary>True from the start of the call until its callback has ended the two records.</summary>
            public bool HoldsRecords { get; private set; }

            public PlatformResult Result { get; private set; }

            /// <summary>The HRESULT of the call's end, or 0 when the answer came without one.</summary>
            public int Code { get; private set; }

            public void MarkStarted() => HasStarted = true;

            public void MarkAnswered() => IsAnswered = true;

            /// <summary>
            /// The call starts now, with its record of the Gaming Runtime and its record of XBOX services.
            /// </summary>
            public void Begin(GdkCall record)
            {
                _record = record;
                HoldsRecords = true;
                _services.BeginCall();
            }

            /// <summary>
            /// The deadline passed first: the answer says so, and the call's own end changes it no more.
            /// </summary>
            public void TimeOut()
                => SetResult(
                    PlatformResult.Fail(
                        PlatformStatus.TimedOut,
                        "XBOX services did not take the report within its deadline."),
                    0);

#if MICROSOFT_GDK_SUPPORT
            public void Keep(Gdk.XAsyncBlock block) => _block = block;

            /// <summary>The callback of the call, with the HRESULT of its end.</summary>
            public void Receive(Gdk.XAsyncBlock block)
            {
                int hresult = Gdk.SDK.XAsyncGetStatus(block, false);
                _block = null;
                Finish(
                    Gdk.HR.FAILED(hresult)
                        ? PlatformResult.Fail(
                            PlatformStatus.Failed,
                            GdkCallText.Describe("XblSocialSubmitReputationFeedbackAsync", hresult))
                        : PlatformResult.Ok(),
                    hresult);
            }

            /// <summary>
            /// Cancels the call that runs, once. Its callback still comes, with the end of the cancel.
            /// </summary>
            public void Cancel()
            {
                if (_block is { IsCompleted: false } block)
                {
                    _block = null;
                    Gdk.SDK.XAsyncCancel(block);
                }
            }
#endif

            /// <summary>
            /// The end of the report, with or without a call. It ends the two records, the record of the runtime last.
            /// </summary>
            public void Finish(PlatformResult result, int code)
            {
                SetResult(result, code);

                if (!HoldsRecords)
                {
                    return;
                }

                HoldsRecords = false;
                _services.EndCall();
                _record?.End();
            }

            private void SetResult(PlatformResult result, int code)
            {
                if (HasResult)
                {
                    return;
                }

                HasResult = true;
                Result = result;
                Code = code;
            }
        }
    }
}
