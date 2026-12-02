// The system keyboard of the GDK, through Unity's GDK package: the platform's window to type one line, one at a time.
// Ported from Godot NetRumble nr_system_keyboard.gd, and from MonoGame
// NetRumble GameCorePlatformUiService.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The end of one window of the system keyboard, for the start-up's outcome line: the end of its call,
    /// the kind of its text, and whether the game still took its answer. It holds no text and no title.
    /// </summary>
    public readonly struct SystemKeyboardEnd
    {
        internal SystemKeyboardEnd(XboxCallEnd call, TextEntryScope scope, bool answerTaken)
        {
            Call = call;
            Scope = scope;
            AnswerTaken = answerTaken;
        }

        /// <summary>
        /// The window's result, the HRESULT of its GDK call, and the time from the request to the answer.
        /// </summary>
        public XboxCallEnd Call { get; }

        /// <summary>The kind of text that the window asked for.</summary>
        public TextEntryScope Scope { get; }

        /// <summary>
        /// True when the game took the answer; false when it had given the request back, so the answer went nowhere.
        /// </summary>
        public bool AnswerTaken { get; }
    }

    /// <summary>
    /// NetRumble's adapter of the system keyboard (<see cref="ISystemKeyboard"/>): the platform's own window
    /// where the player types a line of text, through <c>XGameUiShowTextEntryAsync</c> of Unity's GDK package.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The steps.</b> <see cref="Show"/> notes a window, and <see cref="Update"/> opens it on the task queue
    /// of <see cref="GamingRuntimeHost"/>, one window at a time: a window that the game asks for while another
    /// one is open waits until that one has closed. The player answers the window, so it has no deadline.
    /// On a PC, the GDK shows a window with a text field, with an on-screen keyboard only when the
    /// player set Windows to use one; on a console, its on-screen keyboard. The call needs no XBOX user.
    /// </para>
    /// <para>
    /// <b>The answer.</b> The text comes exactly as the GDK gives it. The GDK takes the kind of text and the most
    /// characters only as a hint, and on a PC it sets no limit, so the game checks the text as it checks typed text.
    /// A close of the window with no text, <c>E_ABORT</c> or the cancel code that MonoGame NetRumble reads,
    /// gives <see cref="PlatformStatus.Canceled"/>. <see cref="Ended"/> gives the start-up
    /// the end of each window that it tried to open, for its outcome line, with no text.
    /// </para>
    /// <para>
    /// <b>Records.</b> The host of the Gaming Runtime keeps a record of each window until its callback has run,
    /// so the runtime does not stop under it. A window that the game gave back stays open until the player closes it,
    /// and its answer goes nowhere. <see cref="Dispose"/> ends the adapter at the end of the game:
    /// the windows that wait never open, and no answer goes out any more.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK call. In every other build,
    /// and while the Gaming Runtime does not run, <see cref="IsAvailable"/> is false, and a request ends with
    /// <see cref="PlatformStatus.Unavailable"/>. The text and the title never go into a line, a <c>ToString</c> or a
    /// result's diagnostics: a failure names the GDK call and its code only. Use the adapter on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxSystemKeyboard : ISystemKeyboard, IDisposable
    {
#if MICROSOFT_GDK_SUPPORT
        // HRESULT_FROM_WIN32(ERROR_CANCELLED): MonoGame NetRumble reads it as the player's close of the window.
        private const int CanceledByPlayer = unchecked((int)0x800704C7);
#endif

        private readonly GamingRuntimeHost _runtime;
        private readonly IMonotonicClock _clock;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();

        // Every window from its request until its answer, in the order of the requests. At most one of them is open.
        private readonly List<Window> _windows = new List<Window>();

        // The windows that this update ended, in the order of their requests. Reused, so an update allocates nothing.
        private readonly List<Window> _ended = new List<Window>();
        private long _lastRequest;
        private bool _disposed;

        /// <param name="runtime">The host of the Gaming Runtime, whose queue runs the callback of a window.</param>
        /// <param name="clock">The clock of the time of each window, for the outcome line.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxSystemKeyboard(GamingRuntimeHost runtime, IMonotonicClock clock)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <inheritdoc />
        public event Action<RequestId, TextEntryResult>? Closed;

        /// <summary>
        /// A window that the adapter tried to open ended: its end,
        /// for the start-up's outcome line. Raised from <see cref="Update"/>.
        /// </summary>
        public event Action<SystemKeyboardEnd>? Ended;

        /// <inheritdoc />
        public bool IsAvailable
        {
            get
            {
                _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
                return !_disposed && _runtime.IsRunning;
#else
                return false;
#endif
            }
        }

        /// <inheritdoc />
        public RequestId Show(in TextEntryRequest request)
        {
            _thread.Verify();

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(XboxSystemKeyboard));
            }

            if (request.Title is null)
            {
                throw new ArgumentException("The request is not set.", nameof(request));
            }

            _lastRequest++;
            var id = new RequestId(_lastRequest);
            _windows.Add(new Window(id, request, _clock.NowMilliseconds));
            return id;
        }

        /// <inheritdoc />
        public void Abandon(RequestId request)
        {
            _thread.Verify();

            for (var index = 0; index < _windows.Count; index++)
            {
                var window = _windows[index];

                if (window.Request != request)
                {
                    continue;
                }

                // A window that has not opened never opens.
                // An open window stays the player's, and its answer goes nowhere.
                if (window.HasStarted)
                {
                    window.Abandon();
                }
                else
                {
                    _windows.RemoveAt(index);
                }

                return;
            }
        }

        /// <summary>
        /// Opens the next window that waits while no window is open,
        /// and raises <see cref="Ended"/> and <see cref="Closed"/> for each window that ended.
        /// Call it once a frame, after the dispatch of the host of the Gaming Runtime.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            if (!_disposed)
            {
                OpenNext();
            }

            for (var index = 0; index < _windows.Count; index++)
            {
                if (_windows[index].HasEnded)
                {
                    _ended.Add(_windows[index]);
                    _windows.RemoveAt(index);
                    index--;
                }
            }

            // The answers go out after the list is settled, so a handler may ask for another window at once.
            // A handler that ends the adapter drops the answers that are left.
            for (var index = 0; index < _ended.Count && !_disposed; index++)
            {
                var window = _ended[index];
                var call = new XboxCallEnd(
                    window.Result.Outcome,
                    window.Code,
                    TimeSpan.FromMilliseconds(_clock.NowMilliseconds - window.RequestedAt));
                Ended?.Invoke(new SystemKeyboardEnd(call, window.Entry.Scope, !window.IsAbandoned));

                if (!window.IsAbandoned)
                {
                    Closed?.Invoke(window.Request, window.Result);
                }
            }

            _ended.Clear();
        }

        /// <summary>
        /// The end of the game: the windows that wait never open, and no answer goes out any more. A window
        /// that is open stays the player's, and its callback still ends its record. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();
            _disposed = true;
            _windows.Clear();
        }

#if MICROSOFT_GDK_SUPPORT
        // The scope of the GDK for each kind of text:
        // Godot's "alphanumeric" and "chat", and MonoGame's chat with no emoji.
        private static Gdk.XGameUiTextEntryInputScope ScopeOf(TextEntryScope scope)
            => scope == TextEntryScope.Chat
                ? Gdk.XGameUiTextEntryInputScope.ChatWithoutEmoji
                : Gdk.XGameUiTextEntryInputScope.Alphanumeric;

        // The answer of a window: the player's text; Canceled for a close with no text;
        // or a failure that names the call and its code only.
        private static TextEntryResult ResultOf(int hresult, string? text)
        {
            if (hresult == Gdk.HR.E_ABORT || hresult == CanceledByPlayer)
            {
                return TextEntryResult.NoText(PlatformResult.Canceled());
            }

            return Gdk.HR.FAILED(hresult)
                ? TextEntryResult.NoText(
                    PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XGameUiShowTextEntryAsync", hresult)))
                : TextEntryResult.Typed(text ?? string.Empty);
        }
#endif

        // One window at a time: the first window that waits opens once no window is open.
        private void OpenNext()
        {
            Window? next = null;

            foreach (var window in _windows)
            {
                if (window.IsOpen)
                {
                    return;
                }

                if (next is null && !window.HasStarted)
                {
                    next = window;
                }
            }

            if (next is not null)
            {
                Open(next);
            }
        }

        private void Open(Window window)
        {
#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                window.Finish(
                    TextEntryResult.NoText(
                        PlatformResult.Fail(
                            PlatformStatus.Unavailable,
                            "The Xbox Gaming Runtime does not run, so the system keyboard cannot open.")),
                    0);
                return;
            }

            window.Begin(_runtime.BeginCall());
            var entry = window.Entry;

            // When the window cannot open, Unity's GDK package calls back at
            // once with the failure, so the result of the call adds nothing.
            _ = Gdk.SDK.XGameUiShowTextEntryAsync(
                entry.Title,
                string.Empty,
                entry.Text,
                ScopeOf(entry.Scope),
                (uint)entry.MaxLength,
                window.Receive);
#else
            window.Finish(
                TextEntryResult.NoText(
                    PlatformResult.Fail(
                        PlatformStatus.Unavailable,
                        "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).")),
                0);
#endif
        }

        /// <summary>
        /// One window: what it asks for, its answer, and the record that it keeps until its callback has run.
        /// The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the window cannot open. The call returns into native code, so it must not throw.
        /// </summary>
        private sealed class Window
        {
            private GdkCall? _record;

            public Window(RequestId request, in TextEntryRequest entry, long requestedAt)
            {
                Request = request;
                Entry = entry;
                RequestedAt = requestedAt;
            }

            public RequestId Request { get; }

            /// <summary>What the window asks the player for.</summary>
            public TextEntryRequest Entry { get; }

            /// <summary>The reading of the clock at the request.</summary>
            public long RequestedAt { get; }

            public bool HasStarted { get; private set; }

            /// <summary>True once the window has its answer and holds no record.</summary>
            public bool HasEnded { get; private set; }

            /// <summary>True from the start of its GDK call until its callback has run.</summary>
            public bool IsOpen => HasStarted && !HasEnded;

            /// <summary>True when the game gave the request back, so the answer goes nowhere.</summary>
            public bool IsAbandoned { get; private set; }

            public TextEntryResult Result { get; private set; }

            public int Code { get; private set; }

            /// <summary>The call of the window starts now, with its record.</summary>
            public void Begin(GdkCall record)
            {
                HasStarted = true;
                _record = record;
            }

            /// <summary>The game no longer waits for the answer.</summary>
            public void Abandon() => IsAbandoned = true;

#if MICROSOFT_GDK_SUPPORT
            /// <summary>The callback of the window.</summary>
            public void Receive(int hresult, string? text) => Finish(ResultOf(hresult, text), hresult);
#endif

            /// <summary>The end of the window, with or without a call. It ends the record last.</summary>
            public void Finish(TextEntryResult result, int code)
            {
                HasStarted = true;
                Result = result;
                Code = code;
                HasEnded = true;
                _record?.End();
            }
        }
    }
}
