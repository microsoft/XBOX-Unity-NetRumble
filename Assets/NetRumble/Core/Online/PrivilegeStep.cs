// One privilege as an online entry checks it: a direct check, the system's window for a fixable denial, and a recheck.
// Ported from Godot NetRumble privilege_service.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Identity;

namespace NetRumble.Core.Online
{
    /// <summary>Whether the platform's window was shown for a privilege, and how it ended.</summary>
    public enum PrivilegeWindow : byte
    {
        /// <summary>
        /// The check needed no window: the privilege was allowed,
        /// not checked, its check failed, or it was denied for good.
        /// </summary>
        NotShown = 0,

        /// <summary>The window reports the problem as fixed. The check after the window decides.</summary>
        Fixed = 1,

        /// <summary>The player closed the window. The first denial stands.</summary>
        Closed = 2,

        /// <summary>The window failed. The first denial stands.</summary>
        Failed = 3,

        /// <summary>
        /// The window did not answer within the limit that the start-up gave. The first denial stands.
        /// </summary>
        TimedOut = 4,
    }

    /// <summary>The answer for one privilege: the check that counts, and what the platform's window did.</summary>
    public readonly struct PrivilegeAnswer
    {
        internal PrivilegeAnswer(PrivilegeCheck check, PrivilegeWindow window)
        {
            Check = check;
            Window = window;
        }

        /// <summary>
        /// The check that counts: the check after the window when the
        /// window fixed the problem, and the first check otherwise.
        /// </summary>
        public PrivilegeCheck Check { get; }

        /// <summary>Whether the window was shown, and how it ended.</summary>
        public PrivilegeWindow Window { get; }

        /// <summary>
        /// The answer as one log line: the check, and the window when it was shown. It names no player.
        /// </summary>
        public override string ToString()
            => Window == PrivilegeWindow.NotShown ? Check.ToString() : Check + ", window " + Window;
    }

    /// <summary>
    /// Checks one privilege of the signed-in player as an online entry needs it: a direct check, the
    /// platform's window for a denial that the window can fix, and a check again after the window,
    /// so that the player can fix a denial before the game refuses the feature.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The steps.</b> <see cref="Begin"/> checks at once. An allowed privilege, a check that could
    /// not run, a check that failed and a denial for good answer at once. Every other denial opens the platform's
    /// window, and the step waits for it. When the window reports the problem as fixed, the step checks
    /// again, so a player who fixed the setting goes on at once. When the player closes the window, or
    /// the window fails, the first denial stands.
    /// </para>
    /// <para>
    /// <b>The wait.</b> The game cannot close the window, and the player answers it. The start-up gives
    /// the step a limit for that wait, <see cref="OnlineTimeBudgets.PrivilegeWindowSeconds"/>, or none:
    /// with none, the wait has no deadline, as in Godot NetRumble. At the limit, the step gives the window back with
    /// <see cref="IPlayerPrivileges.Abandon"/>, and the first denial stands. The step takes the deadline
    /// once, when the window opens, and an answer that comes after it counts as late.
    /// </para>
    /// <para>
    /// <b>Life.</b> The online entry makes one and uses it for each privilege in turn. The step keeps no
    /// answer between two entries: each entry checks again. It listens to
    /// <see cref="IPlayerPrivileges.ResolveCompleted"/> for as long as it lives, so make it once, with the
    /// adapter that it uses.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class PrivilegeStep
    {
        private readonly IPlayerPrivileges _privileges;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan? _windowLimit;
        private State _state;
        private PlayerPrivilege _privilege;
        private PrivilegeCheck _firstCheck;
        private RequestId _window;
        private Deadline _windowEnds;
        private PrivilegeAnswer _answer;

        /// <param name="privileges">The privileges of the signed-in player.</param>
        /// <param name="clock">The clock of the window's deadline.</param>
        /// <param name="windowLimit">
        /// How long the step waits for the platform's window, or null to wait for the player with no
        /// limit, as Godot NetRumble does.
        /// </param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The limit is not positive.</exception>
        public PrivilegeStep(IPlayerPrivileges privileges, IMonotonicClock clock, TimeSpan? windowLimit)
        {
            if (windowLimit is { } limit && limit <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(windowLimit),
                    limit,
                    "A limit for the window is positive.");
            }

            _privileges = privileges ?? throw new ArgumentNullException(nameof(privileges));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _windowLimit = windowLimit;
            _privileges.ResolveCompleted += OnResolveCompleted;
        }

        private enum State : byte
        {
            Idle = 0,
            WaitingForWindow = 1,
            Answered = 2,
        }

        /// <summary>True while the step waits for the platform's window.</summary>
        public bool IsWaitingForWindow => _state == State.WaitingForWindow;

        /// <summary>
        /// Checks <paramref name="privilege"/> now. The answer is there at once, or after the platform's
        /// window (<see cref="TryGetAnswer"/>).
        /// </summary>
        /// <exception cref="InvalidOperationException">The step waits for a window already.</exception>
        public void Begin(PlayerPrivilege privilege)
        {
            if (_state == State.WaitingForWindow)
            {
                throw new InvalidOperationException("The step waits for the window of another check.");
            }

            _privilege = privilege;
            var check = _privileges.Check(privilege);
            if (!check.CanResolve)
            {
                Answer(new PrivilegeAnswer(check, PrivilegeWindow.NotShown));
                return;
            }

            _firstCheck = check;
            _window = _privileges.Resolve(privilege);
            _windowEnds = _windowLimit is { } limit ? Deadline.After(_clock, limit) : default;
            _state = State.WaitingForWindow;
        }

        /// <summary>
        /// Gets the answer of the last <see cref="Begin"/>.
        /// False while the step waits for the window, and before any check.
        /// </summary>
        public bool TryGetAnswer(out PrivilegeAnswer answer)
        {
            answer = _answer;
            return _state == State.Answered;
        }

        /// <summary>Checks the deadline of the window. Call it once at each fixed step. Allocates nothing.</summary>
        public void Tick()
        {
            if (_state == State.WaitingForWindow && HasWindowTimedOut())
            {
                GiveUpOnWindow();
            }
        }

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account: gives back the window that the step waits
        /// for, and forgets the check. Starts no work. Does nothing while the step does not wait.
        /// </summary>
        public void Retire()
        {
            if (_state == State.WaitingForWindow)
            {
                _privileges.Abandon(_window);
            }

            _window = RequestId.None;
            _state = State.Idle;
        }

        private bool HasWindowTimedOut() => _windowLimit.HasValue && _windowEnds.HasPassed(_clock);

        private void OnResolveCompleted(RequestId request, PlatformResult result)
        {
            if (_state != State.WaitingForWindow || request != _window)
            {
                return;
            }

            // An answer after the deadline is late: the deadline decides first, as at a tick.
            if (HasWindowTimedOut())
            {
                GiveUpOnWindow();
                return;
            }

            _window = RequestId.None;
            if (result.Succeeded)
            {
                Answer(new PrivilegeAnswer(_privileges.Check(_privilege), PrivilegeWindow.Fixed));
                return;
            }

            Answer(
                new PrivilegeAnswer(_firstCheck, result.WasCanceled ? PrivilegeWindow.Closed : PrivilegeWindow.Failed));
        }

        private void GiveUpOnWindow()
        {
            _privileges.Abandon(_window);
            _window = RequestId.None;
            Answer(new PrivilegeAnswer(_firstCheck, PrivilegeWindow.TimedOut));
        }

        private void Answer(PrivilegeAnswer answer)
        {
            _answer = answer;
            _state = State.Answered;
        }
    }
}
