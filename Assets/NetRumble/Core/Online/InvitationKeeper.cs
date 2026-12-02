// The keeper of a pending invitation: it holds the newest request, waits up to five minutes, then gives it to its join.
// Ported from Godot NetRumble invite_router.gd and main.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Social;

namespace NetRumble.Core.Online
{
    /// <summary>Why a kept invitation waits.</summary>
    /// <remarks>Zero is no wait: no invitation is kept, or the kept one has not had its first tick.</remarks>
    public enum InvitationWait : byte
    {
        /// <summary>No wait.</summary>
        None = 0,

        /// <summary>Nobody is signed in yet, for example after a launch of the game from the invitation.</summary>
        SignIn = 1,

        /// <summary>The player's saves load after the sign-in.</summary>
        Saves = 2,

        /// <summary>No screen of the game takes input yet.</summary>
        Screen = 3,

        /// <summary>
        /// Another join runs: of an earlier invitation, of a friend,
        /// or of a typed code. No join starts while another one runs.
        /// </summary>
        JoinRunning = 4,

        /// <summary>The game ends the current play, Practice or an online session, and waits for its end.</summary>
        PlayEnding = 5,

        /// <summary>The shared cleanup still works on earlier online work, and that work can still end.</summary>
        CleanupPending = 6,

        /// <summary>
        /// The shared cleanup needs a restart of the multiplayer services, and the game has no limit or rule for one.
        /// The earlier work can still end without it.
        /// </summary>
        RecoveryLimitMissing = 7,

        /// <summary>
        /// The request names only a player, so the game looks up that player's activity
        /// for the connection string of the match, before it ends the current play.
        /// </summary>
        LookUp = 8,

        Network = 9,
    }

    /// <summary>How a kept invitation ended.</summary>
    /// <remarks>Zero is not an end, so an unset value never reads as one.</remarks>
    public enum InvitationEnd : byte
    {
        /// <summary>The keeper gave the invitation to its join, which runs from now on.</summary>
        JoinStarts = 1,

        /// <summary>The invitation waited for its whole time, so the game dropped it.</summary>
        Expired = 2,

        /// <summary>
        /// Online play needs a restart of the game, so no join can follow. The game answers the invitation once,
        /// with the words of that state, and does not keep it for a release that will not come.
        /// </summary>
        RestartRequired = 3,

        /// <summary>The invitation names the lobby that the player is in already, so nothing changes.</summary>
        AlreadyInLobby = 4,

        /// <summary>A newer request to join took the invitation's place.</summary>
        Replaced = 5,

        /// <summary>The player canceled the invitation while it waited.</summary>
        Canceled = 6,

        /// <summary>
        /// A sign-out, a change of account or a quit dropped the invitation. That event shows its own message.
        /// </summary>
        Dropped = 7,

        /// <summary>
        /// The look-up of the player that the request names found no match to join: the player has no
        /// activity in this game, the activity offers no join, or the read failed. The current play goes on.
        /// </summary>
        NoMatch = 8,
    }

    /// <summary>What dropped a kept invitation.</summary>
    public enum InvitationDropReason : byte
    {
        /// <summary>Nothing: the invitation ended in another way.</summary>
        None = 0,

        /// <summary>The player signed out.</summary>
        SignOut = 1,

        /// <summary>
        /// Another account took the player's place. The invitation was for the account that was signed in.
        /// </summary>
        AccountChange = 2,

        /// <summary>The game quits.</summary>
        Quit = 3,
    }

    /// <summary>
    /// The state of the game that decides whether a kept invitation can go on. The start-up reads each value again
    /// before each tick, so every value is a state, never an event.
    /// </summary>
    public readonly struct InvitationFacts
    {
        /// <summary>A player is signed in.</summary>
        public bool SignedIn { get; init; }

        /// <summary>The signed-in player's saves are loaded.</summary>
        public bool SavesReady { get; init; }

        /// <summary>
        /// A screen of the game takes input: the main menu, a lobby or a match, and not the sign-in screen.
        /// </summary>
        public bool ScreenTakesInput { get; init; }

        /// <summary>
        /// A join that the keeper did not start runs: of a friend,
        /// of a typed code, or the entry or the opening of an online session.
        /// </summary>
        public bool OtherJoinRunning { get; init; }

        /// <summary>The player plays: Practice, or an online session that holds its seat.</summary>
        public bool PlayRunning { get; init; }

        /// <summary>The kept invitation names a lobby that the player is in now.</summary>
        public bool InSameLobby { get; init; }

        /// <summary>The readiness of the shared cleanup.</summary>
        public CleanupReadiness Readiness { get; init; }

        public bool SurelyOffline { get; init; }
    }

    /// <summary>The one end of a kept invitation.</summary>
    /// <remarks>
    /// The outcome carries no words: a screen words it from the string table. <see cref="ToString"/> gives the log
    /// line, which names no player and shows no value of the request.
    /// </remarks>
    public readonly struct InvitationOutcome
    {
        internal InvitationOutcome(
            InvitationEnd end,
            JoinRequestKind kind,
            JoinRequest request,
            InvitationWait lastWait,
            InvitationDropReason dropReason,
            TimeSpan waited)
        {
            End = end;
            Kind = kind;
            Request = request;
            LastWait = lastWait;
            DropReason = dropReason;
            Waited = waited;
        }

        /// <summary>How the invitation ended.</summary>
        public InvitationEnd End { get; }

        /// <summary>Where the invitation's request came from.</summary>
        public JoinRequestKind Kind { get; }

        /// <summary>
        /// The request, which the join takes, for <see cref="InvitationEnd.JoinStarts"/>; empty for every other end.
        /// Never write its values to a log.
        /// </summary>
        public JoinRequest Request { get; }

        /// <summary>
        /// What the invitation waited for at the last tick. After <see cref="InvitationEnd.Expired"/>, it decides the
        /// words: a wait for the shared cleanup shows the words of the cleanup's state, because they say why, and
        /// every other wait shows the words of an expired invitation.
        /// </summary>
        public InvitationWait LastWait { get; }

        /// <summary>
        /// What dropped the invitation, for <see cref="InvitationEnd.Dropped"/>;
        /// <see cref="InvitationDropReason.None"/> otherwise.
        /// </summary>
        public InvitationDropReason DropReason { get; }

        /// <summary>The time from the invitation's arrival to its end.</summary>
        public TimeSpan Waited { get; }

        /// <summary>
        /// The outcome as one log line: the end, the kind, the last wait and the time, never a value of the request.
        /// </summary>
        public override string ToString()
        {
            var line = End + " (" + Kind + ", waited " + (long)Waited.TotalMilliseconds + " ms";
            if (LastWait != InvitationWait.None)
            {
                line += ", last for " + LastWait;
            }

            if (DropReason != InvitationDropReason.None)
            {
                line += ", " + DropReason;
            }

            return line + ")";
        }
    }

    /// <summary>
    /// The keeper of an invitation that the game cannot act on yet. It holds the newest request to join, waits until
    /// the player and earlier online work are ready, asks the start-up to look up a request that names only a player
    /// and to end the current play, and gives the request to its join.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every request waits here first.</b> A request can arrive at any moment: before the sign-in, during a match,
    /// while another join runs. To act on it from the platform's event would decide, at the least sure moment,
    /// whether the game can join, and a wrong answer would lose the invitation. So the keeper keeps each request, and
    /// its tick decides when the request can go on.
    /// </para>
    /// <para>
    /// <b>One request at a time.</b> The keeper holds one request. A newer request takes the place of a kept one,
    /// which ends with <see cref="InvitationEnd.Replaced"/>. A request that arrives while the keeper's own join runs
    /// waits for that join's end, so it never races it.
    /// </para>
    /// <para>
    /// <b>The order of each tick.</b> The time limit comes first: a request that waited
    /// <see cref="OnlineTimeBudgets.InvitationKeepSeconds"/> ends <see cref="InvitationEnd.Expired"/>.
    /// Then the request waits while a join runs, while nobody is signed in, while the saves load and while no screen
    /// takes input. A request that names only a player needs the connection string of that player's match first:
    /// the keeper raises <see cref="LookUpDue"/> once, and the start-up looks the player up and gives the answer to
    /// <see cref="TakeLookUp"/>, before anything current ends. A match found takes the player's place in the request;
    /// no match ends the request with <see cref="InvitationEnd.NoMatch"/>. A request for the lobby that the player is
    /// in ends <see cref="InvitationEnd.AlreadyInLobby"/>, and nothing is torn down. While online play needs a restart
    /// of the game, the request ends <see cref="InvitationEnd.RestartRequired"/> at once, because no wait can help.
    /// Then the current play ends: the keeper raises <see cref="EndPlayDue"/> once, and the game asks the player
    /// nothing, because the player chose the invitation. Then the request waits while the shared cleanup is not clear,
    /// and at last it ends <see cref="InvitationEnd.JoinStarts"/>, and its join starts with a seat of its own.
    /// </para>
    /// <para>
    /// <b>One end.</b> Each kept request ends exactly once, with <see cref="Ended"/>. The waits for people, the
    /// sign-in and the screens, have no deadline of their own here: the invitation's time limit bounds them all. A
    /// look-up has no deadline either, because XBOX services limit each call, so the time limit does not run while a
    /// look-up runs. The request keeps its first arrival time after the look-up.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one keeper, keeps each request that arrives, and ticks the keeper at each fixed
    /// step with the state of the game. A sign-out, a change of account and a quit drop a kept request. A suspend
    /// does not: the request waits, under its first arrival time, until the player is ready again.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class InvitationKeeper
    {
        private static readonly long LifetimeMilliseconds = (long)(OnlineTimeBudgets.InvitationKeepSeconds * 1000.0f);
        private static readonly long NetworkWaitMilliseconds =
            (long)(OnlineTimeBudgets.InvitationNetworkWaitSeconds * 1000.0f);

        private readonly IMonotonicClock _clock;
        private JoinRequest _kept;
        private long _arrivedAt;
        private InvitationWait _wait;
        private bool _endPlayAsked;
        private bool _joinRunning;
        private long? _offlineSince;

        // True from LookUpDue until the look-up's answer or its stop. The time limit does not run meanwhile.
        private bool _lookUpAsked;

        /// <param name="clock">The clock of the online flows, which the time limit reads.</param>
        /// <exception cref="ArgumentNullException"><paramref name="clock"/> is null.</exception>
        public InvitationKeeper(IMonotonicClock clock)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <summary>
        /// The game must end the current play now, with no message: Practice, or the online session. Raised at most
        /// once for each kept request. The request then waits until the play has ended and the shared cleanup is clear.
        /// </summary>
        public event Action? EndPlayDue;

        /// <summary>
        /// The game must look up, now, the activity of the player that the kept request names
        /// (<see cref="Invitation"/>), and give the answer to <see cref="TakeLookUp"/>.
        /// Raised at most once for each look-up: again only after <see cref="LookUpStopped"/>.
        /// The kept request waits with <see cref="InvitationWait.LookUp"/> meanwhile.
        /// </summary>
        public event Action? LookUpDue;

        /// <summary>A kept request ended. Raised exactly once for each request that the keeper kept.</summary>
        public event Action<InvitationOutcome>? Ended;

        /// <summary>
        /// True while a request is kept. The sign-in screen then says that the player joins a friend after the sign-in.
        /// </summary>
        public bool HasInvitation => !_kept.IsEmpty;

        /// <summary>
        /// The kept request, or the empty request. The start-up compares its connection string
        /// with the player's lobby, and gives a request that names only a player to the look-up.
        /// </summary>
        public JoinRequest Invitation => _kept;

        /// <summary>What the kept request waited for at the last tick, or <see cref="InvitationWait.None"/>.</summary>
        public InvitationWait Wait => _wait;

        /// <summary>
        /// A request to join arrived: the keeper keeps it, with the time of its arrival. A kept request ends with
        /// <see cref="InvitationEnd.Replaced"/> first.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="request"/> is the empty request.</exception>
        public void Keep(JoinRequest request)
        {
            if (request.IsEmpty)
            {
                throw new ArgumentException(
                    "The keeper keeps a request to join, not the empty request.",
                    nameof(request));
            }

            if (HasInvitation)
            {
                Finish(InvitationEnd.Replaced, InvitationDropReason.None);
            }

            _kept = request;
            _arrivedAt = _clock.NowMilliseconds;
            _endPlayAsked = false;
            _lookUpAsked = false;
            _offlineSince = null;
            _wait = InvitationWait.None;
        }

        /// <summary>
        /// Decides whether the kept request can go on, from the state of the game. Call it once at each fixed step.
        /// Allocates nothing.
        /// </summary>
        public void Tick(in InvitationFacts facts)
        {
            if (!HasInvitation)
            {
                return;
            }

            // No deadline acts on a look-up that has not answered.
            if (!_lookUpAsked && _clock.NowMilliseconds - _arrivedAt >= LifetimeMilliseconds)
            {
                Finish(InvitationEnd.Expired, InvitationDropReason.None);
                return;
            }

            var wait = WaitBeforeTheLobbyCheck(facts);
            FollowNetwork(wait == InvitationWait.None && facts.SurelyOffline);
            if (wait == InvitationWait.None && WaitsForNetwork())
            {
                wait = InvitationWait.Network;
            }

            if (wait != InvitationWait.None)
            {
                _wait = wait;
                return;
            }

            // Only a connection string can name the lobby, so a request that names a player waits
            // for its look-up before the lobby check, and nothing current ends before the answer.
            if (_kept.NamesFriend)
            {
                _wait = InvitationWait.LookUp;
                AskToLookUp();
                return;
            }

            if (facts.InSameLobby)
            {
                Finish(InvitationEnd.AlreadyInLobby, InvitationDropReason.None);
                return;
            }

            if (facts.Readiness == CleanupReadiness.RestartRequired)
            {
                Finish(InvitationEnd.RestartRequired, InvitationDropReason.None);
                return;
            }

            if (facts.PlayRunning)
            {
                _wait = InvitationWait.PlayEnding;
                AskToEndPlay();
                return;
            }

            wait = CleanupWait(facts.Readiness);
            if (wait != InvitationWait.None)
            {
                _wait = wait;
                return;
            }

            _joinRunning = true;
            Finish(InvitationEnd.JoinStarts, InvitationDropReason.None);
        }

        /// <summary>
        /// The join that <see cref="InvitationEnd.JoinStarts"/> started has ended, whatever its result. A request that
        /// waited for it may go on at the next tick. Does nothing while no such join runs.
        /// </summary>
        public void JoinEnded() => _joinRunning = false;

        /// <summary>
        /// The look-up that <see cref="LookUpDue"/> asked for answered. A match found takes the player's place in the
        /// kept request, which goes on at the next tick under its first arrival time. No match, also after a failed
        /// read, ends the request with <see cref="InvitationEnd.NoMatch"/>, and the current play goes on. Does nothing
        /// while no look-up is asked, so the answer of a look-up that the keeper no longer waits for changes nothing.
        /// </summary>
        public void TakeLookUp(in ActivityLookupResult result)
        {
            if (!_lookUpAsked)
            {
                return;
            }

            _lookUpAsked = false;
            if (!result.Found)
            {
                Finish(InvitationEnd.NoMatch, InvitationDropReason.None);
                return;
            }

            _kept = JoinRequest.WithConnectionString(_kept.Kind, result.ConnectionString);
            _wait = InvitationWait.None;
        }

        /// <summary>
        /// The look-up ended with no answer, for example at a suspend. The kept request keeps waiting,
        /// and asks for a new look-up once the player is ready again. Does nothing while no look-up is asked.
        /// </summary>
        public void LookUpStopped() => _lookUpAsked = false;

        /// <summary>
        /// The player canceled the kept request while it waited. Does nothing while no request is kept.
        /// </summary>
        public void Cancel()
        {
            if (HasInvitation)
            {
                Finish(InvitationEnd.Canceled, InvitationDropReason.None);
            }
        }

        /// <summary>
        /// A sign-out, a change of account or a quit: drops the kept request, with no message. Does nothing while no
        /// request is kept. A join that runs ends through its own retire, not here.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/> is not a reason to drop.</exception>
        public void Drop(InvitationDropReason reason)
        {
            if (reason < InvitationDropReason.SignOut || reason > InvitationDropReason.Quit)
            {
                throw new ArgumentOutOfRangeException(nameof(reason), "Not a reason to drop an invitation.");
            }

            if (HasInvitation)
            {
                Finish(InvitationEnd.Dropped, reason);
            }
        }

        // The waits for the player and for other joins, in the order in which they clear.
        private InvitationWait WaitBeforeTheLobbyCheck(in InvitationFacts facts)
        {
            if (_joinRunning || facts.OtherJoinRunning)
            {
                return InvitationWait.JoinRunning;
            }

            if (!facts.SignedIn)
            {
                return InvitationWait.SignIn;
            }

            if (!facts.SavesReady)
            {
                return InvitationWait.Saves;
            }

            return facts.ScreenTakesInput ? InvitationWait.None : InvitationWait.Screen;
        }

        // Only a clear cleanup lets a join start. An unset readiness waits, as earlier work that is not done does.
        private static InvitationWait CleanupWait(CleanupReadiness readiness)
            => readiness switch
            {
                CleanupReadiness.Clear => InvitationWait.None,
                CleanupReadiness.RecoveryLimitMissing => InvitationWait.RecoveryLimitMissing,
                _ => InvitationWait.CleanupPending,
            };

        private void FollowNetwork(bool offlineWhileReady)
        {
            if (!offlineWhileReady)
            {
                _offlineSince = null;
                return;
            }

            _offlineSince ??= _clock.NowMilliseconds;
        }

        private bool WaitsForNetwork()
            => _offlineSince is { } since && _clock.NowMilliseconds - since < NetworkWaitMilliseconds;

        private void AskToEndPlay()
        {
            if (_endPlayAsked)
            {
                return;
            }

            _endPlayAsked = true;
            EndPlayDue?.Invoke();
        }

        private void AskToLookUp()
        {
            if (_lookUpAsked)
            {
                return;
            }

            _lookUpAsked = true;
            LookUpDue?.Invoke();
        }

        // The keeper is empty before the event, so a handler may keep the next request at once.
        private void Finish(InvitationEnd end, InvitationDropReason dropReason)
        {
            var waited = TimeSpan.FromMilliseconds(Math.Max(0, _clock.NowMilliseconds - _arrivedAt));
            var outcome = new InvitationOutcome(
                end,
                _kept.Kind,
                end == InvitationEnd.JoinStarts ? _kept : default,
                _wait,
                dropReason,
                waited);
            _kept = default;
            _wait = InvitationWait.None;
            _endPlayAsked = false;
            _lookUpAsked = false;
            _offlineSince = null;
            Ended?.Invoke(outcome);
        }
    }
}
