// The game's adapter of XBOX rich presence: the presence of the signed-in player, through Unity's GDK package.
// Ported from Godot NetRumble activity_service.gd, the presence binding of its GDK add-on (xbox_presence.cpp),
// and MonoGame NetRumble GameCoreActivityService.cs and PresencePublisher.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Social;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// NetRumble's adapter of XBOX rich presence (<see cref="IPresenceWriter"/>), through Unity's GDK package
    /// and the services context of <see cref="XboxServicesHost"/>: <c>XblPresenceSetPresenceAsync</c>,
    /// with the player active in the game and the rich presence string of the state.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The strings of the title.</b> XBOX services show only the rich presence strings
    /// that the title's service configuration defines, by their IDs, under the title's SCID.
    /// The tests use the XBOX title of Godot NetRumble, whose configuration defines three strings with fixed
    /// texts and no token (docs/configuration.md, "Rich presence"): <c>RP_IN_MENU</c> ("Browsing the menus"),
    /// <c>RP_IN_LOBBY</c> ("In a Lobby") and <c>RP_IN_GAME</c> ("Playing a Game"). <see cref="PresenceIdOf"/>
    /// gives each state one of them, so the mode's name does not show. Godot NetRumble sends its texts as the IDs,
    /// and an ID allows only letters, digits and underscores, so no title can define them.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="Set"/> returns a <see cref="RequestId"/> at once,
    /// and <see cref="Update"/> starts its work. Each request gets exactly one answer, from <see cref="Update"/>,
    /// on the main thread. XBOX services limit each call, and they try it again within their own limits,
    /// so no request has a deadline here, and no failed call is tried again here: the game decides what comes next.
    /// </para>
    /// <para>
    /// <b>Records.</b> The host of the Gaming Runtime and <see cref="XboxServicesHost"/> each keep a record
    /// of a call until its callback has run, so neither the runtime nor XBOX services stop under it.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK call. In every other build,
    /// and while the Gaming Runtime does not run, each request ends with <see cref="PlatformStatus.Unavailable"/>.
    /// A failure names the GDK call and its code only, never the player. Use the adapter on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxPresence : IPresenceWriter, IDisposable
    {
        // The IDs of the rich presence strings of the XBOX title that
        // the tests use, as its service configuration names them.
        private const string InMenuId = "RP_IN_MENU";
        private const string InLobbyId = "RP_IN_LOBBY";
        private const string InGameId = "RP_IN_GAME";

        private readonly GamingRuntimeHost _runtime;
        private readonly XboxServicesHost _services;
        private readonly string? _scid;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly List<PresenceCall> _calls = new List<PresenceCall>();
        private readonly List<PresenceCall> _answered = new List<PresenceCall>();
        private long _lastRequest;
        private bool _disposed;

        /// <param name="runtime">The host of the Gaming Runtime, whose queue runs the callbacks of the calls.</param>
        /// <param name="services">The game's XBOX services,
        /// which give the services context of the signed-in player.</param>
        /// <param name="scid">
        /// The SCID of the game configuration, with which XBOX services start,
        /// or null when the configuration names none. The rich presence strings belong to it.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="runtime"/>
        /// or <paramref name="services"/> is null.</exception>
        public XboxPresence(GamingRuntimeHost runtime, XboxServicesHost services, string? scid)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _scid = string.IsNullOrWhiteSpace(scid) ? null : scid;
        }

        /// <inheritdoc />
        public event Action<RequestId, PlatformResult>? Completed;

        /// <inheritdoc />
        /// <exception cref="ObjectDisposedException">The adapter has ended.</exception>
        public RequestId Set(PresenceState state)
        {
            _thread.Verify();

            if (!PresenceStates.IsState(state))
            {
                throw new ArgumentOutOfRangeException(nameof(state), "Not a presence state.");
            }

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(XboxPresence));
            }

            _lastRequest++;
            var call = new PresenceCall(new RequestId(_lastRequest), state);
            _calls.Add(call);
            return call.Request;
        }

        /// <summary>
        /// The ID of the title's rich presence string for a state: the menus show <c>RP_IN_MENU</c>;
        /// hosting, a joined match and a matchmaking group show <c>RP_IN_LOBBY</c>;
        /// Practice and a match that runs show <c>RP_IN_GAME</c>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="state"/> is not a state.</exception>
        internal static string PresenceIdOf(PresenceState state) => state switch
        {
            PresenceState.InMenus => InMenuId,
            PresenceState.PracticeMatch => InGameId,
            PresenceState.HostingMatch => InLobbyId,
            PresenceState.InMatch => InLobbyId,
            PresenceState.InMatchmakingGroup => InLobbyId,
            PresenceState.PlayingMatch => InGameId,
            _ => throw new ArgumentOutOfRangeException(nameof(state), "Not a presence state."),
        };

        /// <summary>
        /// Starts the work of each new request, and answers each request whose work has ended.
        /// Call it once a frame, after the host of the Gaming Runtime has run the GDK callbacks.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            for (var index = 0; index < _calls.Count; index++)
            {
                var call = _calls[index];

                if (!call.HasStarted)
                {
                    Start(call);
                }

                if (call.IsAnswered)
                {
                    _answered.Add(call);
                    _calls.RemoveAt(index);
                    index--;
                }
            }

            // The answers go out after the list is settled, so a handler may make another request at once.
            // A handler that ends the adapter drops the answers that are left.
            for (var index = 0; index < _answered.Count && !_disposed; index++)
            {
                Completed?.Invoke(_answered[index].Request, _answered[index].Result);
            }

            _answered.Clear();
        }

        /// <summary>
        /// The end of the game: starts no more work, and drops every answer. A call that runs stays XBOX services' own,
        /// and its callback still ends its records. Call it before XBOX services clean up. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();
            _disposed = true;
            _calls.Clear();
            _answered.Clear();
        }

        private void Start(PresenceCall call)
        {
            call.MarkStarted();
#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                call.Finish(PlatformResult.Fail(PlatformStatus.Unavailable, "The Xbox Gaming Runtime does not run."));
                return;
            }

            if (_scid is null)
            {
                call.Finish(
                    PlatformResult.Fail(
                        PlatformStatus.Failed,
                        "The game configuration names no SCID, so no rich presence string can be named."));
                return;
            }

            // A presence with no token: no rich presence string of the title takes one.
            int created = Gdk.XblPresenceRichPresenceIds.Create(_scid, PresenceIdOf(call.State), null, out var ids);

            if (Gdk.HR.FAILED(created) || ids is null)
            {
                call.Finish(
                    PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XblPresenceRichPresenceIds.Create", created)));
                return;
            }

            var context = _services.TryGetContext(out var handle);

            if (context.Failed || handle is null)
            {
                call.Finish(
                    context.Failed
                        ? context
                        : PlatformResult.Fail(PlatformStatus.Failed, "XBOX services gave no context."));
                return;
            }

            call.Begin(_runtime.BeginCall(), _services);

            // When the call cannot start, Unity's GDK package calls back at once with the failure.
            Gdk.SDK.XBL.XblPresenceSetPresenceAsync(handle, true, ids, call.Receive);
#else
            call.Finish(
                PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT)."));
#endif
        }

        /// <summary>
        /// One request: its state, its GDK call and its answer. The GDK calls <see cref="Receive"/>
        /// on the main thread, in the host's dispatch, or inside the call when the call cannot start.
        /// The callback returns into native code, so it only keeps the result and ends the records, last.
        /// </summary>
        private sealed class PresenceCall
        {
            private GdkCall? _record;
            private XboxServicesHost? _services;
            private bool _hasAnswer;
            private bool _isWaiting;

            public PresenceCall(RequestId request, PresenceState state)
            {
                Request = request;
                State = state;
            }

            public RequestId Request { get; }

            public PresenceState State { get; }

            public PlatformResult Result { get; private set; }

            public bool HasStarted { get; private set; }

            /// <summary>True when the answer is there and no callback is still to come.</summary>
            public bool IsAnswered => _hasAnswer && !_isWaiting;

            public void MarkStarted() => HasStarted = true;

            public void Finish(PlatformResult result)
            {
                Result = result;
                _hasAnswer = true;
            }

            /// <summary>Records a GDK call that starts now.</summary>
            public void Begin(GdkCall record, XboxServicesHost services)
            {
                _record = record;
                _services = services;
                services.BeginCall();
                _isWaiting = true;
            }

#if MICROSOFT_GDK_SUPPORT
            public void Receive(int hresult)
            {
                Finish(Gdk.HR.SUCCEEDED(hresult)
                    ? PlatformResult.Ok()
                    : PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XblPresenceSetPresenceAsync", hresult)));
                EndCall();
            }
#endif

            // Last in the callback: nothing of the call is left open that nobody owns.
            private void EndCall()
            {
                _isWaiting = false;
                var services = _services;
                var record = _record;
                _services = null;
                _record = null;
                services?.EndCall();
                record?.End();
            }
        }
    }
}
