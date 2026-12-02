// The router of invitations: it answers each one, keeps each request to join until the game can act, then joins.
// Ported from Godot NetRumble invite_router.gd, acquire_user_screen.gd and main.gd,
// and MonoGame NetRumble InviteRouter.cs.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Social;
using NetRumble.Screens.Menus;
using NetRumble.Screens.Online;

namespace NetRumble.Startup
{
    /// <summary>Why the router stopped the look-up of an invitation before its answer.</summary>
    /// <remarks>Zero is not a reason, so an unset value never reads as one.</remarks>
    internal enum LookUpStop
    {
        /// <summary>The player canceled the invitation, or declined it on the sign-in screen.</summary>
        Cancel = 1,

        /// <summary>A newer request to join took the invitation's place.</summary>
        NewerRequest,

        /// <summary>The player signed out.</summary>
        SignOut,

        /// <summary>Another account took the player's place.</summary>
        AccountChange,

        /// <summary>The game was suspended. The invitation asks for the look-up again after the resume.</summary>
        Suspend,

        /// <summary>The game quits.</summary>
        Quit,
    }

    /// <summary>
    /// The router of invitations. It keeps each request to join, from the platform or from the game's list of friends,
    /// until the game can act on it, has a request that names only a player looked up, ends the current play with
    /// no message, starts the join of the invitation, and tells the screens of invitations each step and each end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The keeper decides.</b> The rules of when a request can go on belong to the keeper
    /// (<see cref="InvitationKeeper"/>). Once a frame, after the sign-in services, the router gives the keeper the
    /// state of the game: who is signed in, whether the saves are ready, whether a screen takes input, whether another
    /// join or a play runs, whether the player holds the invited lobby, and the readiness of the shared cleanup.
    /// Then the router does what the keeper asks for: a look-up, the end of the current play, or the join.
    /// </para>
    /// <para>
    /// <b>The look-up.</b> A request that names only a player needs the connection string of that player's match,
    /// before anything current ends. One look-up runs at a time, with no time limit of its own and no second try
    /// after a failed answer. A cancel, a newer request, a sign-out, a change of account, a suspend and a quit
    /// end it at once, and the router then ignores its answer: it takes an answer only for the request ID and the
    /// account of the look-up that runs. No match ends the request with one dialog, and the current play goes on.
    /// </para>
    /// <para>
    /// <b>No question, one dialog.</b> The player chose each request, so the router ends the current play
    /// with no question and no message. Each end of a request or of a join goes to the screens of invitations
    /// (<see cref="RequestEnded"/>, <see cref="JoinEnded"/>), which show one dialog for an end with words:
    /// over the main menu, or over the sign-in screen while nobody is signed in.
    /// </para>
    /// <para>
    /// <b>Pending invitations.</b> A pending invitation is one that the player has not accepted in the
    /// platform's window, so the router answers it first (<see cref="PendingInvitationQuestion"/>),
    /// as Godot and MonoGame do. When no play runs, it accepts the invitation at once.
    /// While a play runs, Practice or an online flow, as Godot asks, the screens ask the player
    /// whether to leave the current match and join the friend's match (<see cref="Question"/>):
    /// OK accepts it, and Cancel declines it. The platform gives an accepted one again as an accepted invitation,
    /// which then takes the way of every request, with no second question. The question closes itself,
    /// and declines the invitation, when the play ends, when a change of the screens takes its dialog away, when a
    /// newer invitation or request takes its place, and at a sign-out, a change of account, a suspend and a quit.
    /// </para>
    /// <para>
    /// <b>The account.</b> A sign-out and a change of account drop the kept request, because it was for the
    /// account that was signed in. A suspend keeps it, under its first arrival time, and stops only its look-up.
    /// A quit drops it. The join of an invitation retires with the other online flows at each of these events.
    /// </para>
    /// <para>
    /// <b>The screens.</b> While a request waits, the sign-in screen asks the player to sign in
    /// and join the friend's match, and its Back declines the request (<see cref="Prompt"/>).
    /// The progress screen reads the step of the invitation that is under way and the player who joins, and passes
    /// on the player's Cancel (<see cref="Progress"/>). A screen counts as taking input from the main menu on, until
    /// the next sign-in screen, so no join starts under a sign-in screen that is about to hand over to the main menu.
    /// </para>
    /// <para>
    /// <b>Privacy.</b> A request carries a connection string or a player's ID. The router never writes either one:
    /// its lines give kinds, words, statuses, counts and times (<see cref="InviteOutcomes"/>).
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class InviteRouter : IDisposable
    {
        private readonly InvitationKeeper _keeper;
        private readonly IJoinRequests _requests;
        private readonly IActivityLookup _lookUp;
        private readonly InviteJoin _join;
        private readonly MultiplayerCleanup _cleanup;
        private readonly CurrentPlay _play;
        private readonly IMonotonicClock _clock;
        private readonly IConnectivity _connectivity;
        private readonly SignInServices _signIn;
        private InvitationWait _lastWait;

        // The account of the online player, compared by its stable ID, never written anywhere.
        private string? _accountId;
        private bool _screenTakesInput;

        // The look-up that runs, the account that asked for it, and its start; no request while no look-up runs.
        private RequestId _lookUpRequest;
        private string? _lookUpAccountId;
        private long _lookUpStartedAt;

        // The answer to each pending invitation, with the question while a play runs.
        private readonly PendingInvitationQuestion _question;

        /// <param name="sources">The requests to join, the look-up, the join,
        /// the shared cleanup, the current play and the clock.</param>
        /// <param name="signIn">The sign-in services,
        /// which tell who is signed in and whether the saves are ready.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InviteRouter(InviteSources sources, SignInServices signIn)
        {
            if (sources is null)
            {
                throw new ArgumentNullException(nameof(sources));
            }

            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _requests = sources.Requests;
            _lookUp = sources.LookUp;
            _join = sources.Join;
            _cleanup = sources.Cleanup;
            _play = sources.Play;
            _clock = sources.Clock;
            _connectivity = sources.Connectivity;
            _keeper = new InvitationKeeper(_clock);
            _keeper.LookUpDue += OnLookUpDue;
            _keeper.EndPlayDue += _play.End;
            _keeper.Ended += OnRequestEnded;
            _question = new PendingInvitationQuestion(() => _play.IsRunning);
            _requests.Requested += Request;
            _requests.PendingReceived += _question.Take;
            _question.Asked += InviteOutcomes.PendingAsked;
            _question.Answered += InviteOutcomes.PendingAnswered;
            _question.Closed += InviteOutcomes.PendingQuestionClosed;
            _lookUp.Completed += OnLookUpCompleted;
            _join.Ended += OnJoinEnded;
            _signIn.Online.UserChanged += OnUserChanged;
            _accountId = _signIn.Online.CurrentUser?.LocalId;
            Prompt = new InvitationPrompt(() => _keeper.HasInvitation, Decline);
            Progress = new InvitationProgress(CurrentStep, Cancel, () => _signIn.Online.CurrentUser);
            Question = new InvitationQuestion(
                () => _question.IsAsking,
                _question.Join,
                _question.Stay,
                () => _question.Close(PendingQuestionClose.ScreenChanged));
        }

        /// <summary>
        /// A kept request ended without a join, after its line: the screens show its words, if it has any.
        /// A request whose join starts does not end here: the join's end follows.
        /// </summary>
        public event Action<InvitationOutcome>? RequestEnded;

        /// <summary>
        /// The join of an invitation ended, after its line:
        /// the screens follow a hand-over to its lobby, or show the words.
        /// </summary>
        public event Action<InviteJoinResult>? JoinEnded;

        /// <summary>
        /// The kept request as the sign-in screen and the main menu see it:
        /// whether one waits, and the player's refusal.
        /// </summary>
        public InvitationPrompt Prompt { get; }

        /// <summary>
        /// The invitation that is under way, as its progress screen sees it:
        /// the step to show, the signed-in player who joins, and the player's Cancel.
        /// </summary>
        public InvitationProgress Progress { get; }

        /// <summary>
        /// The question about a pending invitation while a play runs, as the screens see it:
        /// whether it is open while the play still runs, the player's OK or Cancel,
        /// and a dialog that a change of the screens took away with no answer.
        /// </summary>
        public InvitationQuestion Question { get; }

        /// <summary>
        /// Closes the question about a pending invitation when the play has ended, gives the keeper
        /// the state of the game, and writes a line when the kept request waits for something new.
        /// Call it once a frame, after the sign-in services. Allocates nothing, except for a line.
        /// </summary>
        public void Update()
        {
            _question.Tick();

            if (!_keeper.HasInvitation)
            {
                return;
            }

            _keeper.Tick(Facts());
            var wait = _keeper.Wait;

            if (_keeper.HasInvitation && wait != InvitationWait.None && wait != _lastWait)
            {
                _lastWait = wait;
                InviteOutcomes.RequestKept(wait);
            }
        }

        /// <summary>
        /// A request to join: from the platform, or the friend that the player chose in the game's list. It takes the
        /// place of the kept request, and ends that request's look-up and an open question about a pending invitation.
        /// </summary>
        public void Request(JoinRequest request)
        {
            InviteOutcomes.RequestReceived(request);
            _question.Close(PendingQuestionClose.NewerRequest);
            StopLookUp(LookUpStop.NewerRequest);
            _keeper.Keep(request);
        }

        /// <summary>
        /// The player's Cancel while an invitation is under way, on the progress screen:
        /// ends the join that runs, or the request that waits with its look-up, with no message.
        /// </summary>
        public void Cancel()
        {
            if (_join.IsRunning)
            {
                _join.Cancel();
                return;
            }

            Decline();
        }

        /// <summary>A sign-in screen has shown: no screen takes input until the next main menu.</summary>
        public void SignInScreenShown() => _screenTakesInput = false;

        /// <summary>The main menu has shown: the screens take input from now on.</summary>
        public void MainMenuShown() => _screenTakesInput = true;

        /// <summary>
        /// The step of a suspend: an open question about a pending invitation closes, a look-up that runs stops,
        /// and the kept request asks for it again once the player is ready after the resume.
        /// The join of an invitation retires with the other online flows. Starts no work of a service.
        /// </summary>
        public SuspendStepResult Suspend()
        {
            _question.Close(PendingQuestionClose.Suspend);

            if (_lookUpRequest.IsNone)
            {
                return SuspendStepResult.Done("no look-up of an invitation ran");
            }

            StopLookUp(LookUpStop.Suspend);
            _keeper.LookUpStopped();
            return SuspendStepResult.Done("the look-up of an invitation stopped, and it runs again after the resume");
        }

        /// <summary>
        /// The quit: an open question about a pending invitation closes, and a kept request goes,
        /// with its look-up. The join of an invitation retires with the other online flows.
        /// </summary>
        public void DropForQuit()
        {
            _question.Close(PendingQuestionClose.Quit);
            StopLookUp(LookUpStop.Quit);
            _keeper.Drop(InvitationDropReason.Quit);
        }

        /// <summary>
        /// Stops following the account and the requests, at the end of the game,
        /// which raises no change that the router should act on.
        /// </summary>
        public void Dispose()
        {
            _signIn.Online.UserChanged -= OnUserChanged;
            _requests.Requested -= Request;
            _requests.PendingReceived -= _question.Take;
        }

        // The step that the progress screen shows: the join's, else the wait of the kept request. Allocates nothing.
        private InvitationStep CurrentStep()
        {
            if (_join.IsRunning)
            {
                return _join.Step == InviteJoinStep.Entering
                    ? InvitationStep.CheckingPermissions
                    : InvitationStep.Joining;
            }

            if (!_keeper.HasInvitation)
            {
                return InvitationStep.None;
            }

            return _keeper.Wait switch
            {
                InvitationWait.LookUp => InvitationStep.FindingMatch,
                InvitationWait.PlayEnding or InvitationWait.CleanupPending or InvitationWait.RecoveryLimitMissing
                    => InvitationStep.CleaningUp,
                InvitationWait.Network => InvitationStep.CheckingPermissions,
                _ => InvitationStep.Waiting,
            };
        }

        // The state of the game, read again before each tick: every value is a state, never an event.
        private InvitationFacts Facts()
        {
            var player = _signIn.Online.CurrentUser;
            var invitation = _keeper.Invitation;
            return new InvitationFacts
            {
                SignedIn = player is not null,
                SavesReady = player is not null && _signIn.HasReadySaves(player),
                ScreenTakesInput = _screenTakesInput,
                OtherJoinRunning = _play.OtherJoinRuns,
                PlayRunning = _play.IsRunning,
                InSameLobby = !invitation.NamesFriend && _play.HoldsLobby(invitation.ConnectionString),
                Readiness = _cleanup.Readiness,
                SurelyOffline = _connectivity.IsSurelyOffline,
            };
        }

        private void OnLookUpDue()
        {
            _lookUpRequest = _lookUp.ReadActivity(_keeper.Invitation);
            _lookUpAccountId = _accountId;
            _lookUpStartedAt = _clock.NowMilliseconds;
            InviteOutcomes.LookUpBegun();
        }

        // Only the answer of the look-up that runs counts, and only for the account that asked for it.
        private void OnLookUpCompleted(RequestId request, ActivityLookupResult result)
        {
            if (_lookUpRequest.IsNone
                || request != _lookUpRequest
                || !string.Equals(_lookUpAccountId, _accountId, StringComparison.Ordinal))
            {
                return;
            }

            var elapsed = LookUpTime();
            _lookUpRequest = RequestId.None;
            _lookUpAccountId = null;
            InviteOutcomes.LookUpEnded(result, elapsed);
            _keeper.TakeLookUp(result);
        }

        private void OnRequestEnded(InvitationOutcome outcome)
        {
            _lastWait = InvitationWait.None;

            if (outcome.End == InvitationEnd.JoinStarts)
            {
                BeginJoin(outcome.Request);
                return;
            }

            InviteOutcomes.RequestEnded(outcome);
            RequestEnded?.Invoke(outcome);
        }

        private void BeginJoin(JoinRequest request)
        {
            if (_join.TryBegin(request))
            {
                InviteOutcomes.JoinBegun();
                return;
            }

            // The keeper waited for every other join, so no other entry runs here.
            // The request goes with its line, and the next request can follow.
            InviteOutcomes.JoinNotStarted();
            _keeper.JoinEnded();
        }

        private void OnJoinEnded(InviteJoinResult result)
        {
            _keeper.JoinEnded();
            InviteOutcomes.JoinEnded(result);
            JoinEnded?.Invoke(result);
        }

        // A sign-out or another account drops the kept request and closes an open question about a pending invitation.
        // The first sign-in is no change: a request that started the game waits for it.
        private void OnUserChanged(PlatformUser? player)
        {
            var earlier = _accountId;
            _accountId = player?.LocalId;

            if (earlier is null || string.Equals(earlier, _accountId, StringComparison.Ordinal))
            {
                return;
            }

            var signedOut = _accountId is null;
            _question.Close(signedOut ? PendingQuestionClose.SignOut : PendingQuestionClose.AccountChange);
            StopLookUp(signedOut ? LookUpStop.SignOut : LookUpStop.AccountChange);
            _keeper.Drop(signedOut ? InvitationDropReason.SignOut : InvitationDropReason.AccountChange);
        }

        // The player's refusal of the request that waits, on the sign-in screen or on the progress screen.
        private void Decline()
        {
            if (!_keeper.HasInvitation)
            {
                return;
            }

            StopLookUp(LookUpStop.Cancel);
            _keeper.Cancel();
        }

        // Ends the look-up that runs, with its line,
        // so that its later answer changes nothing. The caller tells the keeper.
        private void StopLookUp(LookUpStop stop)
        {
            if (_lookUpRequest.IsNone)
            {
                return;
            }

            InviteOutcomes.LookUpStopped(stop, LookUpTime());
            _lookUpRequest = RequestId.None;
            _lookUpAccountId = null;
        }

        private TimeSpan LookUpTime()
            => TimeSpan.FromMilliseconds(Math.Max(0, _clock.NowMilliseconds - _lookUpStartedAt));
    }
}
