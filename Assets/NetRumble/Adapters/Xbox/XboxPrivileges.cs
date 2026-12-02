// The XBOX privileges of the signed-in player over Unity's GDK package: a direct check, and the system's fix window.
// Ported from Godot NetRumble privilege_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The XBOX privileges of the signed-in player over Unity's GDK package: a direct check
    /// with <c>XUserCheckPrivilege</c>, and the system's window with
    /// <c>XUserResolvePrivilegeWithUiAsync</c>, which the XBOX rules ask for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The check.</b> <see cref="Check"/> asks the GDK at once and keeps no answer, so each online
    /// entry asks again. A check that cannot run gives <see cref="PrivilegeOutcome.NotChecked"/> with
    /// the reason for the log: no Gaming Runtime, no XBOX user, or a build without the GDK. The game
    /// then lets the player go on. A call that failed gives <see cref="PrivilegeOutcome.CheckFailed"/>
    /// with the GDK's code, and the game treats it as a denial, as the XBOX rules ask (XR-045).
    /// </para>
    /// <para>
    /// <b>The window.</b> <see cref="Resolve"/> returns a request at once, and <see cref="Update"/>
    /// opens the window. The window works with its own copy of the user's handle, which its callback
    /// closes, so a sign-out that closes the user of <see cref="XboxUsers"/> does not pull the user
    /// out from under the window. The host of the Gaming Runtime keeps a record of the window until
    /// its callback has run, so the runtime never stops under it. An abandoned window stays open until
    /// the player closes it; its answer is dropped.
    /// </para>
    /// <para>
    /// <b>Answers.</b> Ok when the window reports the problem as fixed, Canceled when the player
    /// closed it, and Failed for any other result, with the GDK's code for the log. Each request that
    /// was not abandoned gets exactly one answer, from <see cref="Update"/>.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one, calls <see cref="Update"/> once a frame after the host has
    /// run the GDK callbacks, and calls <see cref="Dispose"/> before the host of the Gaming Runtime
    /// stops. Use it on the main thread only. It writes no log line; a raw detail names the GDK call
    /// and its code, never the player.
    /// </para>
    /// </remarks>
    public sealed class XboxPrivileges : IPlayerPrivileges, IDisposable
    {
        private readonly GamingRuntimeHost _runtime;
        private readonly XboxUsers _users;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly List<Window> _windows = new List<Window>();
        private readonly List<(RequestId Request, PlatformResult Result)> _answers =
            new List<(RequestId, PlatformResult)>();
        private long _lastRequest;
        private bool _disposed;

        /// <param name="runtime">The host of the Gaming Runtime, whose queue runs the window's callback.</param>
        /// <param name="users">The XBOX user of the game.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxPrivileges(GamingRuntimeHost runtime, XboxUsers users)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _users = users ?? throw new ArgumentNullException(nameof(users));
        }

        /// <inheritdoc />
        public event Action<RequestId, PlatformResult>? ResolveCompleted;

        /// <inheritdoc />
        public PrivilegeCheck Check(PlayerPrivilege privilege)
        {
            _thread.Verify();
            CheckPrivilegeValue(privilege);

#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                return PrivilegeCheck.NotChecked(
                    privilege,
                    "The Xbox Gaming Runtime does not run, so XUserCheckPrivilege cannot run.");
            }

            var user = _users.UserHandle;

            if (user is null)
            {
                return PrivilegeCheck.NotChecked(
                    privilege,
                    "No XBOX user is there, so XUserCheckPrivilege cannot run.");
            }

            int result = Gdk.SDK.XUserCheckPrivilege(
                user,
                Gdk.XUserPrivilegeOptions.None,
                GdkPrivilege(privilege),
                out bool hasPrivilege,
                out var denial);

            if (Gdk.HR.FAILED(result))
            {
                return PrivilegeCheck.CheckFailed(privilege, GdkCallText.Describe("XUserCheckPrivilege", result));
            }

            return hasPrivilege
                ? PrivilegeCheck.Allowed(privilege)
                : PrivilegeCheck.Denied(privilege, DenyReason(denial));
#else
            return PrivilegeCheck.NotChecked(
                privilege,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

        /// <inheritdoc />
        /// <exception cref="ObjectDisposedException">The adapter was disposed.</exception>
        public RequestId Resolve(PlayerPrivilege privilege)
        {
            _thread.Verify();
            CheckPrivilegeValue(privilege);

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(XboxPrivileges));
            }

            _lastRequest++;
            var request = new RequestId(_lastRequest);
            _windows.Add(new Window(request, privilege));
            return request;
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

                window.Abandon();

                // A window that has not opened yet never opens.
                if (!window.HasStarted)
                {
                    _windows.RemoveAt(index);
                }

                return;
            }
        }

        /// <summary>
        /// Opens the windows that wait, and answers each window whose callback has run. Call it once a
        /// frame, after the host of the Gaming Runtime has run the GDK callbacks of the frame.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            for (var index = 0; index < _windows.Count; index++)
            {
                var window = _windows[index];

                if (!window.HasStarted && !_disposed)
                {
                    Open(window);
                }

                if (window.TryTakeAnswer(out var result))
                {
                    _answers.Add((window.Request, result));
                }

                if (window.IsDone)
                {
                    _windows.RemoveAt(index);
                    index--;
                }
            }

            // The answers go out after the list is settled, so a handler may ask for another window at once.
            for (var index = 0; index < _answers.Count; index++)
            {
                var (request, result) = _answers[index];
                ResolveCompleted?.Invoke(request, result);
            }

            _answers.Clear();
        }

        /// <summary>
        /// The end of the game: drops every answer, and opens no more windows. A window that is open
        /// stays the platform's, and its callback still closes its copy of the user's handle and ends
        /// the host's record. Call it before the host of the Gaming Runtime stops. A second call does
        /// nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            _disposed = true;

            for (var index = _windows.Count - 1; index >= 0; index--)
            {
                _windows[index].Abandon();

                if (!_windows[index].HasStarted)
                {
                    _windows.RemoveAt(index);
                }
            }
        }

        private static void CheckPrivilegeValue(PlayerPrivilege privilege)
        {
            if (privilege != PlayerPrivilege.Multiplayer && privilege != PlayerPrivilege.Communications)
            {
                throw new ArgumentOutOfRangeException(nameof(privilege), privilege, "The value is not a privilege.");
            }
        }

        private void Open(Window window)
        {
#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                window.EndWithout(
                    PlatformResult.Fail(
                        PlatformStatus.Unavailable,
                        "The Xbox Gaming Runtime does not run, so the privilege window cannot open."));
                return;
            }

            var user = _users.UserHandle;

            if (user is null)
            {
                window.EndWithout(
                    PlatformResult.Fail(
                        PlatformStatus.NotSignedIn,
                        "No XBOX user is there, so the privilege window cannot open."));
                return;
            }

            // The window works with its own copy of the handle, so the game's user can close while the window is open.
            int duplicated = Gdk.SDK.XUserDuplicateHandle(user, out var copy);

            if (Gdk.HR.FAILED(duplicated) || copy is null)
            {
                window.EndWithout(
                    PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XUserDuplicateHandle", duplicated)));
                return;
            }

            window.Start(_runtime.BeginCall(), copy);
            _ = Gdk.SDK.XUserResolvePrivilegeWithUiAsync(
                copy,
                Gdk.XUserPrivilegeOptions.None,
                GdkPrivilege(window.Privilege),
                window.Receive);
#else
            window.EndWithout(
                PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT)."));
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        private static Gdk.XUserPrivilege GdkPrivilege(PlayerPrivilege privilege)
            => privilege == PlayerPrivilege.Communications
                ? Gdk.XUserPrivilege.Communications
                : Gdk.XUserPrivilege.Multiplayer;

        /// <summary>
        /// The reason of a denial, from the GDK's reason.
        /// A denial always has a reason, so None and Unknown become Other.
        /// </summary>
        private static PrivilegeDenyReason DenyReason(Gdk.XUserPrivilegeDenyReason reason) => reason switch
        {
            Gdk.XUserPrivilegeDenyReason.PurchaseRequired => PrivilegeDenyReason.PurchaseRequired,
            Gdk.XUserPrivilegeDenyReason.Restricted => PrivilegeDenyReason.Restricted,
            Gdk.XUserPrivilegeDenyReason.Banned => PrivilegeDenyReason.Banned,
            _ => PrivilegeDenyReason.Other,
        };

        /// <summary>
        /// The answer of a window, from the GDK's result. The player's close of the window is E_ABORT.
        /// </summary>
        private static PlatformResult WindowResult(int hresult)
        {
            if (Gdk.HR.SUCCEEDED(hresult))
            {
                return PlatformResult.Ok();
            }

            return hresult == Gdk.HR.E_ABORT
                ? PlatformResult.Canceled()
                : PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XUserResolvePrivilegeWithUiAsync", hresult));
        }
#endif

        /// <summary>One request for the system's window: its state from the request to the answer.</summary>
        /// <remarks>
        /// The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the window cannot open. The call returns into native code,
        /// so it only keeps the result, closes the copy of the user's handle and ends the host's record, last.
        /// </remarks>
        private sealed class Window
        {
            private GdkCall? _record;
#if MICROSOFT_GDK_SUPPORT
            private Gdk.XUserHandle? _user;
#endif
            private PlatformResult? _result;
            private bool _abandoned;
            private bool _answered;

            public Window(RequestId request, PlayerPrivilege privilege)
            {
                Request = request;
                Privilege = privilege;
            }

            public RequestId Request { get; }

            public PlayerPrivilege Privilege { get; }

            /// <summary>True once the window was asked for, or once its request ended without a window.</summary>
            public bool HasStarted { get; private set; }

            /// <summary>
            /// True when nothing of the window is left: it was answered, or it was abandoned and its callback has run.
            /// </summary>
            public bool IsDone => _answered || (_abandoned && (_record is null || _record.HasEnded));

#if MICROSOFT_GDK_SUPPORT
            public void Start(GdkCall record, Gdk.XUserHandle user)
            {
                _record = record;
                _user = user;
                HasStarted = true;
            }

            /// <summary>The window's callback. It must not throw.</summary>
            public void Receive(int hresult)
            {
                _result = WindowResult(hresult);
                var user = _user;
                _user = null;
                Gdk.SDK.XUserCloseHandle(user);

                // Last: nothing of the window is left open that nobody owns.
                _record?.End();
            }
#endif

            /// <summary>The request ends with a result, and no window opens.</summary>
            public void EndWithout(PlatformResult result)
            {
                _result = result;
                HasStarted = true;
            }

            /// <summary>Nobody waits for the answer any more.</summary>
            public void Abandon() => _abandoned = true;

            /// <summary>Takes the answer once, unless the request was abandoned.</summary>
            public bool TryTakeAnswer(out PlatformResult result)
            {
                if (_answered || _abandoned || _result is not { } ready)
                {
                    result = default;
                    return false;
                }

                _answered = true;
                result = ready;
                return true;
            }
        }
    }
}
