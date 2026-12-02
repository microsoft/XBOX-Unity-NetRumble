// The one entry check of every online session. It runs before any service work and gives the session a cleanup seat.
// Ported from Godot NetRumble services.gd, net_manager.gd,
// platform_session.gd and connectivity_service.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>How an online entry ended.</summary>
    /// <remarks>Zero is not an end, so an unset value never reads as one.</remarks>
    public enum OnlineEntryEnd : byte
    {
        /// <summary>
        /// Every check let the player go on, and the entry opened the session's seat
        /// (<see cref="OnlineEntryResult.Seat"/>). The flow now starts its own work.
        /// </summary>
        Passed = 1,

        /// <summary>The device is surely offline, so the entry refused before any work of a service.</summary>
        Offline = 2,

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account ended the entry. The entry shows no
        /// message, because that event shows its own.
        /// </summary>
        Retired = 3,

        /// <summary>
        /// The platform denied the multiplayer privilege, also after its window, so the entry refused.
        /// </summary>
        NoPrivilege = 4,

        /// <summary>
        /// Earlier online work, of any account, still stands in the way: its cleanup is not done, or
        /// online play needs a restart of the game. <see cref="OnlineEntryResult.Cleanup"/> says which.
        /// </summary>
        EarlierWork = 5,

        /// <summary>Another online session holds the seat of the shared cleanup. It ends first.</summary>
        SessionBusy = 6,

        /// <summary>
        /// The player has no sign-in to the online service, and the sign-in that the entry asked for did not work,
        /// while the device was not surely offline. <see cref="OnlineEntryResult.OnlineSignInFailure"/> says why.
        /// </summary>
        NoOnlineSignIn = 7,

        /// <summary>
        /// The check of the multiplayer privilege failed while the device was not surely offline, so the platform could
        /// not say whether the player may play online. The XBOX rules ask the game to block online play then (XR-045),
        /// so the entry refused.
        /// </summary>
        PrivilegeCheckFailed = 8,
    }

    /// <summary>The one result of an online entry.</summary>
    /// <remarks>
    /// The result carries no words. A screen words a refusal from the string table, so the words stay in
    /// one place. <see cref="ToString"/> gives the log line, which names no player.
    /// </remarks>
    public readonly struct OnlineEntryResult
    {
        private OnlineEntryResult(
            OnlineEntryEnd end,
            ConnectivityStatus connectivity,
            PrivilegeAnswer multiplayer,
            PrivilegeAnswer communications,
            CleanupReadiness cleanup,
            OnlineSeat? seat,
            PlatformStatus onlineSignInFailure = PlatformStatus.Ok)
        {
            End = end;
            Connectivity = connectivity;
            Multiplayer = multiplayer;
            Communications = communications;
            Cleanup = cleanup;
            Seat = seat;
            OnlineSignInFailure = onlineSignInFailure;
        }

        /// <summary>How the entry ended.</summary>
        public OnlineEntryEnd End { get; }

        /// <summary>
        /// The device's connection when the entry checked it. For <see cref="OnlineEntryEnd.Offline"/>,
        /// it says which words the refusal shows. <see cref="ConnectivityStatus.Unknown"/> when the entry
        /// ended before its check.
        /// </summary>
        public ConnectivityStatus Connectivity { get; }

        /// <summary>
        /// The answer for the multiplayer privilege, when the entry got that far.
        /// For <see cref="OnlineEntryEnd.NoPrivilege"/> and <see cref="OnlineEntryEnd.PrivilegeCheckFailed"/>,
        /// its check says which words the refusal shows.
        /// </summary>
        public PrivilegeAnswer Multiplayer { get; }

        /// <summary>
        /// The answer for the communications privilege, when the entry got that far. It decides whether the player
        /// may chat in the session (<see cref="AllowsChat"/>): a denial or a check that failed turns chat off.
        /// </summary>
        public PrivilegeAnswer Communications { get; }

        /// <summary>
        /// The readiness of the shared cleanup when the entry checked the earlier work. For
        /// <see cref="OnlineEntryEnd.EarlierWork"/>, it says which words the refusal shows. Zero, which
        /// is not a readiness, when the entry ended before that check.
        /// </summary>
        public CleanupReadiness Cleanup { get; }

        /// <summary>
        /// The seat of the new session, for an entry that passed; null for every other end. The caller
        /// owns it from the event on: the session closes it at every end, with what it still holds
        /// (<see cref="OnlineSeat.Close"/>), also when the session started no work. A seat that nobody
        /// closes keeps every later online session out.
        /// </summary>
        public OnlineSeat? Seat { get; }

        /// <summary>
        /// For <see cref="OnlineEntryEnd.NoOnlineSignIn"/>, the status of the sign-in to the online
        /// service that did not work, which says which words the refusal shows. Ok for every other end.
        /// </summary>
        public PlatformStatus OnlineSignInFailure { get; }

        /// <summary>True when the player may go on.</summary>
        public bool Passed => End == OnlineEntryEnd.Passed;

        /// <summary>
        /// True when the entry passed and the communications privilege lets the player chat. The flow
        /// allows or stops chat with this answer before the player joins a network, so that denied chat
        /// is absent from the network.
        /// </summary>
        public bool AllowsChat => Passed && Communications.Check.AllowsUse;

        internal static OnlineEntryResult Pass(
            ConnectivityStatus connectivity,
            PrivilegeAnswer multiplayer,
            PrivilegeAnswer communications,
            OnlineSeat seat)
            => new OnlineEntryResult(
                OnlineEntryEnd.Passed,
                connectivity,
                multiplayer,
                communications,
                CleanupReadiness.Clear,
                seat);

        internal static OnlineEntryResult Offline(
            ConnectivityStatus connectivity,
            PrivilegeAnswer multiplayer = default,
            PrivilegeAnswer communications = default)
            => new OnlineEntryResult(OnlineEntryEnd.Offline, connectivity, multiplayer, communications, default, null);

        internal static OnlineEntryResult NoPrivilege(ConnectivityStatus connectivity, PrivilegeAnswer multiplayer)
            => new OnlineEntryResult(OnlineEntryEnd.NoPrivilege, connectivity, multiplayer, default, default, null);

        internal static OnlineEntryResult PrivilegeCheckFailed(
            ConnectivityStatus connectivity,
            PrivilegeAnswer multiplayer)
            => new OnlineEntryResult(
                OnlineEntryEnd.PrivilegeCheckFailed,
                connectivity,
                multiplayer,
                default,
                default,
                null);

        internal static OnlineEntryResult Retired(ConnectivityStatus connectivity, PrivilegeAnswer multiplayer)
            => new OnlineEntryResult(OnlineEntryEnd.Retired, connectivity, multiplayer, default, default, null);

        internal static OnlineEntryResult EarlierWork(
            ConnectivityStatus connectivity,
            PrivilegeAnswer multiplayer,
            PrivilegeAnswer communications,
            CleanupReadiness cleanup)
            => new OnlineEntryResult(
                OnlineEntryEnd.EarlierWork,
                connectivity,
                multiplayer,
                communications,
                cleanup,
                null);

        internal static OnlineEntryResult SessionBusy(
            ConnectivityStatus connectivity,
            PrivilegeAnswer multiplayer,
            PrivilegeAnswer communications)
            => new OnlineEntryResult(
                OnlineEntryEnd.SessionBusy,
                connectivity,
                multiplayer,
                communications,
                default,
                null);

        internal static OnlineEntryResult NoOnlineSignIn(ConnectivityStatus connectivity, PlatformStatus failure)
            => new OnlineEntryResult(
                OnlineEntryEnd.NoOnlineSignIn,
                connectivity,
                default,
                default,
                default,
                null,
                failure);

        /// <summary>
        /// The result as one log line: the end, the device's connection, each privilege that the entry
        /// checked, the readiness of the shared cleanup when the entry checked it, and the status of a sign-in
        /// to the online service that did not work.
        /// </summary>
        public override string ToString()
        {
            var line = End + " (connectivity " + Connectivity;
            if (Multiplayer.Check.Outcome != default)
            {
                line += "; " + Multiplayer;
            }

            if (Communications.Check.Outcome != default)
            {
                line += "; " + Communications;
            }

            if (Cleanup != default)
            {
                line += "; cleanup " + Cleanup;
            }

            if (End == OnlineEntryEnd.NoOnlineSignIn)
            {
                line += "; online sign-in " + OnlineSignInFailure;
            }

            return line + ")";
        }
    }

    /// <summary>
    /// The one entry check of every online session: it runs before Host Match, a join, Quick Match or an
    /// invitation starts any work of a service, and it gives the session its seat of the shared cleanup.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The order.</b> The device's connection comes first, because nothing else can work while the
    /// device is offline, and the player then hears the real reason. The gate fails open: only a device
    /// that is surely offline is refused (<see cref="IConnectivity"/>). The player's sign-in to the online
    /// service comes next (<see cref="IOnlineSignIn"/>). A player who signed in while the device had no
    /// connection has none yet, so the entry asks for it once and waits while it runs, within the
    /// service's own time limit. When it does not work, the entry reads the connection again: a device
    /// that is surely offline now gets the words of the device, and every other failure refuses with the
    /// status of that sign-in. The multiplayer privilege comes next: a denial refuses the entry, and so does
    /// a check that failed, as the XBOX rules ask, unless the device is surely offline by then, which gives the
    /// words of the device. The communications privilege follows: it never refuses, and a denial or a check
    /// that failed turns chat off for the session. Each privilege goes to the platform's window when the
    /// window can fix a denial (<see cref="PrivilegeStep"/>). The earlier online work comes last,
    /// so that a window never holds a seat: no other online session may hold the seat of the shared
    /// cleanup, and the cleanup must be clear, for every account (<see cref="MultiplayerCleanup"/>).
    /// </para>
    /// <para>
    /// <b>The connection again.</b> Just before the seat opens, the entry reads the gate once more. A
    /// window can keep the entry open for minutes, and the device can go offline in that time. An opening
    /// ends at once when the device becomes surely offline, but it hears only of a change that comes
    /// after its start. So no opening starts on a device that is surely offline.
    /// </para>
    /// <para>
    /// <b>The seat.</b> An entry that passes opens the session's seat, and it gives the seat to the
    /// caller in its result (<see cref="OnlineEntryResult.Seat"/>). From then on the caller owns the seat:
    /// the session closes it at every end, with what it still holds. Every other end opens no seat. One
    /// online session holds a seat at a time, so the entry refuses while another session holds one. The
    /// entry does not end that session: the screens end a session before they offer a new one.
    /// </para>
    /// <para>
    /// <b>One result.</b> <see cref="TryBegin"/> starts an entry, and <see cref="Tick"/> runs its checks.
    /// Each entry raises <see cref="Ended"/> exactly once: from <see cref="Tick"/>, or from
    /// <see cref="Retire"/>. Only the sign-in to the online service and the platform's window of a privilege
    /// can make the entry wait. The service's time limit bounds the first. The privilege step bounds the
    /// second with the start-up's limit, or leaves it to the player. A sign-in that a retired entry asked
    /// for goes on, and the next entry waits for it.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one for each signed-in player, and it calls <see cref="Tick"/> at
    /// each fixed step. A suspend, a sign-out, a quit or a change of account calls <see cref="Retire"/>.
    /// The entry holds nothing that needs a cleanup: a window that it gives back stays the platform's,
    /// and the seat of an entry that passed is the caller's.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class OnlineEntry
    {
        private readonly IConnectivity _connectivity;
        private readonly IOnlineSignIn _onlineSignIn;
        private readonly PrivilegeStep _privileges;
        private readonly MultiplayerCleanup _cleanup;
        private Step _step;
        private ConnectivityStatus _connectivityStatus;
        private PrivilegeAnswer _multiplayer;
        private bool _askedForSignIn;

        /// <param name="connectivity">The device's connection.</param>
        /// <param name="onlineSignIn">The signed-in player's sign-in to the online service,
        /// which the entry asks for when the player has none.</param>
        /// <param name="privileges">The step that checks each privilege. The entry is its only user.</param>
        /// <param name="cleanup">
        /// The shared cleanup, which says whether earlier online work stands in the way, and gives the
        /// session's seat.
        /// </param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public OnlineEntry(
            IConnectivity connectivity,
            IOnlineSignIn onlineSignIn,
            PrivilegeStep privileges,
            MultiplayerCleanup cleanup)
        {
            _connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            _onlineSignIn = onlineSignIn ?? throw new ArgumentNullException(nameof(onlineSignIn));
            _privileges = privileges ?? throw new ArgumentNullException(nameof(privileges));
            _cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
        }

        private enum Step : byte
        {
            Idle = 0,
            CheckingConnectivity = 1,
            CheckingMultiplayer = 2,
            CheckingCommunications = 3,
            SigningInOnline = 4,
        }

        /// <summary>
        /// The entry ended. Raised exactly once for each entry, with its result. For an entry that passed,
        /// the handler takes the session's seat (<see cref="OnlineEntryResult.Seat"/>).
        /// </summary>
        public event Action<OnlineEntryResult>? Ended;

        /// <summary>
        /// True from <see cref="TryBegin"/> until <see cref="Ended"/>. A screen shows that the game checks the entry.
        /// </summary>
        public bool IsRunning => _step != Step.Idle;

        /// <summary>
        /// True while the entry waits for the platform's window of a privilege. The game takes no input then.
        /// </summary>
        public bool IsWaitingForWindow => IsRunning && _privileges.IsWaitingForWindow;

        /// <summary>
        /// The player chose an online session: starts an entry. Returns false, and starts nothing, while
        /// an entry runs already. The checks run at the next <see cref="Tick"/>.
        /// </summary>
        public bool TryBegin()
        {
            if (IsRunning)
            {
                return false;
            }

            _connectivityStatus = ConnectivityStatus.Unknown;
            _multiplayer = default;
            _askedForSignIn = false;
            _step = Step.CheckingConnectivity;
            return true;
        }

        /// <summary>
        /// Runs the checks of the entry, and the deadline of a window. Call it once at each fixed step.
        /// Allocates nothing, except the seat of an entry that passes.
        /// </summary>
        public void Tick()
        {
            switch (_step)
            {
                case Step.CheckingConnectivity:
                    CheckConnectivity();
                    break;
                case Step.SigningInOnline:
                    TakeOnlineSignIn();
                    break;
                case Step.CheckingMultiplayer:
                case Step.CheckingCommunications:
                    _privileges.Tick();
                    TakePrivilegeAnswers();
                    break;
            }
        }

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account: ends a running entry with no message, and
        /// gives back the window that it waits for. Starts no work of a service. Does nothing while no entry
        /// runs.
        /// </summary>
        public void Retire()
        {
            if (IsRunning)
            {
                _privileges.Retire();
                Finish(OnlineEntryResult.Retired(_connectivityStatus, _multiplayer));
            }
        }

        private void CheckConnectivity()
        {
            _connectivityStatus = _connectivity.Status;
            if (_connectivity.IsSurelyOffline)
            {
                Finish(OnlineEntryResult.Offline(_connectivityStatus));
                return;
            }

            _step = Step.SigningInOnline;
            TakeOnlineSignIn();
        }

        // The player's sign-in to the online service, before any privilege. The entry asks for it once, and it waits
        // while it runs. Without a signed-in player, the sign-in is not the entry's concern, and the privileges decide.
        private void TakeOnlineSignIn()
        {
            switch (_onlineSignIn.State)
            {
                case OnlineSignInState.SignedIn:
                case OnlineSignInState.NoPlayer:
                    BeginPrivileges();
                    break;

                case OnlineSignInState.SigningIn:
                    break;

                case OnlineSignInState.NotSignedIn when !_askedForSignIn:
                    _askedForSignIn = true;
                    _onlineSignIn.BeginSignIn();
                    break;

                default:
                    EndWithoutOnlineSignIn();
                    break;
            }
        }

        // The sign-in that the entry asked for did not work.
        // The device can have gone offline meanwhile, and then its words are the real reason.
        private void EndWithoutOnlineSignIn()
        {
            _connectivityStatus = _connectivity.Status;
            if (_connectivity.IsSurelyOffline)
            {
                Finish(OnlineEntryResult.Offline(_connectivityStatus));
                return;
            }

            var failure = _onlineSignIn.LastFailure;
            Finish(
                OnlineEntryResult.NoOnlineSignIn(
                    _connectivityStatus,
                    failure == PlatformStatus.Ok ? PlatformStatus.Failed : failure));
        }

        private void BeginPrivileges()
        {
            _step = Step.CheckingMultiplayer;
            _privileges.Begin(PlayerPrivilege.Multiplayer);
            TakePrivilegeAnswers();
        }

        // A check that needs no window answers at once, so both privileges can pass in one tick.
        private void TakePrivilegeAnswers()
        {
            while (_privileges.TryGetAnswer(out var answer))
            {
                if (_step == Step.CheckingCommunications)
                {
                    CheckEarlierWork(answer);
                    return;
                }

                _multiplayer = answer;
                if (answer.Check.Outcome == PrivilegeOutcome.CheckFailed)
                {
                    EndWithFailedCheck(answer);
                    return;
                }

                if (!answer.Check.AllowsUse)
                {
                    Finish(OnlineEntryResult.NoPrivilege(_connectivityStatus, answer));
                    return;
                }

                _step = Step.CheckingCommunications;
                _privileges.Begin(PlayerPrivilege.Communications);
            }
        }

        // The check of the multiplayer privilege failed. The device can have gone offline meanwhile,
        // and then its words are the real reason. Otherwise the entry refuses with the words of a check that failed.
        private void EndWithFailedCheck(PrivilegeAnswer multiplayer)
        {
            _connectivityStatus = _connectivity.Status;
            if (_connectivity.IsSurelyOffline)
            {
                Finish(OnlineEntryResult.Offline(_connectivityStatus, multiplayer));
                return;
            }

            Finish(OnlineEntryResult.PrivilegeCheckFailed(_connectivityStatus, multiplayer));
        }

        // The last check, with no wait. The connection comes first again, because a window can have kept the entry open
        // while the device went offline. Then another session that holds the seat is the nearer reason.
        private void CheckEarlierWork(PrivilegeAnswer communications)
        {
            _connectivityStatus = _connectivity.Status;
            if (_connectivity.IsSurelyOffline)
            {
                Finish(OnlineEntryResult.Offline(_connectivityStatus, _multiplayer, communications));
                return;
            }

            if (_cleanup.HasOpenSeat)
            {
                Finish(OnlineEntryResult.SessionBusy(_connectivityStatus, _multiplayer, communications));
                return;
            }

            // With no other seat open, only earlier work of any account keeps the seat closed.
            if (!_cleanup.TryOpenSeat(out var seat))
            {
                Finish(
                    OnlineEntryResult.EarlierWork(
                        _connectivityStatus,
                        _multiplayer,
                        communications,
                        _cleanup.Readiness));
                return;
            }

            Finish(OnlineEntryResult.Pass(_connectivityStatus, _multiplayer, communications, seat));
        }

        // The entry is idle before the event, so a handler may start the next entry at once.
        private void Finish(OnlineEntryResult result)
        {
            _step = Step.Idle;
            Ended?.Invoke(result);
        }
    }
}
