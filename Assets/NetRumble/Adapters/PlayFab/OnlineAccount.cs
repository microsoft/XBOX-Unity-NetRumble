// The online account sign-in chain: title check, XBOX saves and later PlayFab sign-in when the route needs it.
// Godot NetRumble signs a player in with services.gd and identity_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Storage;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The online account of every build. It signs the XBOX player in to PlayFab in Godot NetRumble's order, loads the
    /// player's XBOX saves, reports each step, and gives each attempt exactly one result.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The chain.</b> An attempt takes these steps in this order. It compares the running title and the
    /// sandbox of the device with the game configuration, before any XBOX call. It checks that the PlayFab adapter
    /// runs. It adds the XBOX user who started the game, signs that user in to PlayFab, and gives the user's classic
    /// gamertag to PlayFab as the display name. Then it gets the player's XBOX saves ready, and it reads and checks
    /// the three saves. Only when the chain has ended with Ok does <see cref="CurrentUser"/> hold the player.
    /// </para>
    /// <para>
    /// <b>Play with no connection.</b> Practice, the match history and the options need only the XBOX user and the
    /// saves, so a PlayFab sign-in that cannot happen does not stop an attempt. When the device is surely offline,
    /// the attempt skips it. When its call fails for any reason but a sign-out or the end of the game, the attempt
    /// goes on too. Then it skips the display name, and the player signs in with the XBOX user and the saves alone.
    /// Each such step tells the start-up why (<see cref="StepOutcome.Deferred"/>). Online play needs PlayFab, so the
    /// first online choice asks for it (<see cref="BeginSignIn"/>). That later PlayFab sign-in runs in the update,
    /// with the PlayFab adapter's time limit, and the display name follows it, best effort. A player who has no PlayFab
    /// sign-in signs out with no PlayFab call. Godot NetRumble has no such path: each of its sign-ins needs PlayFab.
    /// </para>
    /// <para>
    /// <b>The age group.</b> As MonoGame NetRumble decides before its first PlayFab sign-in that can make
    /// an account (XR-013), a PlayFab sign-in may make a PlayFab account only for a teen or an adult:
    /// <see cref="XboxUsers.AgeGroup"/> gives the age group that the add read. A child,
    /// a user whose age group is unknown, or a user whose age group the add could not read signs in to the PlayFab
    /// account that the user has, and PlayFab makes none. The line of the add says so, never the age group.
    /// When the user has no account, the attempt goes on without PlayFab, as for any other failure,
    /// and online play is unavailable for that player until the player signs in again: no new PlayFab sign-in can
    /// change the answer, so the online choices start none. Godot NetRumble makes an account for every player.
    /// </para>
    /// <para>
    /// <b>One state machine.</b> An attempt is on one step at a time, and each step that waits for a service has a
    /// deadline: two minutes for the XBOX add, the PlayFab adapter's time limit for each PlayFab call, and five minutes
    /// for the saves. So every attempt ends with exactly one result: Ok, Canceled after <see cref="SignOut"/>, or one
    /// failure status. The raw detail of a failure names the call or the file and its code, for a developer. No log
    /// line prints it: <see cref="StepEnded"/> gives the start-up the status and the codes of each step for its outcome
    /// line.
    /// </para>
    /// <para>
    /// <b>The display name.</b> Other players see it in PlayFab's lists of players. Its change is best effort,
    /// as in Godot: a failure writes a warning with the code and the HRESULT, and the attempt still ends with Ok.
    /// No log line names the player. A gamertag that changes during play reaches PlayFab at the next sign-in,
    /// which gives PlayFab the gamertag again; the game's own name follows it at once.
    /// </para>
    /// <para>
    /// <b>The handle of the XBOX user.</b> The PlayFab sign-in reads the handle that <see cref="XboxUsers"/> owns.
    /// When that sign-in ends before PlayFab answers, after a sign-out or at its deadline,
    /// its PlayFab call goes on, and it can still read the handle. The PlayFab adapter tells when no such call is left:
    /// <c>PlayerSignIn.IsXboxUserInUse</c>. So the account keeps the XBOX user while that is true,
    /// and it removes the user only after that, once a frame after the pump of the PlayFab adapter.
    /// It removes the user only when the user has signed out of the system: a sign-out of the game keeps the user,
    /// so the next attempt signs the same user in. A sign-in that finds such a user waits until the user is removed,
    /// with a deadline, and then adds the user who is signed in on the device. A PlayFab call that never ends keeps
    /// the user until the game ends, because only the owner may decide to close a handle that PlayFab can still read.
    /// </para>
    /// <para>
    /// <b>The changes of the account.</b> The account takes the changes that the system makes to its XBOX user in
    /// its update, one at a time, in the order that the GDK gave them. For the signed-in player, it takes its own
    /// steps for one change and raises <see cref="AccountChanged"/> with its kind before it takes the next change.
    /// When the account starts to sign out, the saves stay bound, so a handler can still commit them,
    /// also when the sign-out itself waits behind that change. When it has signed out, the account releases the saves
    /// and starts the PlayFab sign-out of the player, so <see cref="CurrentUser"/> is null when the event comes.
    /// When the privileges change, the account checks the communications privilege again before the event,
    /// and <see cref="StepEnded"/> gives the answer. When the gamertag changes, the XBOX user has already read the
    /// new one, and the player shares the name of that user, so the player's <see cref="PlatformUser.DisplayName"/>
    /// gives the new gamertag when the event comes. A handler can sign the player out or start a sign-in:
    /// the account takes the next change in the state that the handler left. During an attempt,
    /// an XBOX user who leaves ends the attempt with NotSignedIn once the add has given that user. Other changes
    /// reach the game only for its signed-in player, and the account reacts to no other user of the device.
    /// </para>
    /// <para>
    /// <b>The online exit.</b> A player who signs out, or whose XBOX account signs out, is gone at once: play ends.
    /// Then the online exit (<see cref="IOnlineExit"/>) ends the player's online session, and only after it does the
    /// account sign the player out of PlayFab, because a lobby leave and a Party exit still need the player's sign-in.
    /// The account waits for the exit in its update, until the exit's own time limit, and a new sign-in waits for
    /// that sign-out. With no online session, the sign-out comes at once. The XBOX user of a player who signed out
    /// waits for the PlayFab sign-out too, and also for the end of the online exit, because Party's local player
    /// and the game's XBOX services context hold the user, and <c>PlayerSignIn.IsXboxUserInUse</c> covers neither.
    /// </para>
    /// <para>
    /// <b>The saves.</b> After the display name, or after the XBOX user when the attempt goes on without PlayFab,
    /// the attempt binds <see cref="XboxGameSaves"/> to a new <see cref="PlatformUser"/>, and it reads the three saves,
    /// as Godot does before an account is ready. A save that does not exist yet is a first run.
    /// A save that cannot be read or breaks Godot's rules ends the attempt with Failed. The folder call can show
    /// the system's window while it syncs, so its deadline is longer than the add's. An attempt that ends without
    /// a player releases the saves and signs the player out of PlayFab again, so the next attempt starts clean.
    /// <see cref="HasReadySaves"/> is true only for the signed-in player, while the saves stay bound to that player.
    /// </para>
    /// <para>
    /// Call <see cref="Update"/> once a frame on the main thread, after the GDK callbacks,
    /// the update of the XBOX user and the pump of the PlayFab adapter. Only the update ends an
    /// attempt and raises the events, as the rules of <see cref="IIdentityService"/> say.
    /// </para>
    /// <para>
    /// <b>The ends of the steps.</b> <see cref="StepEnded"/> tells the start-up how each step ended,
    /// with its status and the codes that <see cref="PlatformResult"/> does not carry,
    /// so that the start-up writes one outcome line for it. It comes where the step ends:
    /// in the update, and for a sign-out also in <see cref="SignOut"/> and <see cref="Shutdown"/>.
    /// </para>
    /// <para>
    /// <b>The end of the game.</b> No update follows the end, so the game calls <see cref="Shutdown"/> as the
    /// last update, before the PlayFab adapter shuts down. It takes the steps of a sign-out and releases the saves,
    /// and the attempt that runs and every task that waits, the preparation of the saves too, end at once.
    /// When the online exit has not ended, the PlayFab adapter's shutdown signs the player out after its later
    /// subsystems. The PlayFab adapter then waits for its calls that are left, before the XBOX user's handle closes.
    /// </para>
    /// <para>
    /// <b>A suspend and the resume.</b> The GDK lets go of the save folder while the game is suspended.
    /// So <see cref="Suspend"/> ends the attempt that runs, with Canceled in the first update
    /// after the resume, and it releases the saves. A later PlayFab sign-in that runs ends too.
    /// The player keeps the PlayFab sign-in that it has, and the XBOX user stays. After the resume,
    /// the next attempt for the signed-in player only loads the saves again, with the same deadline as at the sign-in,
    /// also for a player who has no PlayFab sign-in. In the first update after <see cref="Resume"/>,
    /// the account checks that the XBOX user is still signed in: a user who left during the suspend takes the steps
    /// of a sign-out, also when no change event comes, and that sign-out ends an attempt that loads the saves.
    /// </para>
    /// <para>
    /// <b>The sleep of a PC.</b> Windows keeps the process through a Sleep or a Hibernate,
    /// and no platform suspend lets go of the save folder. So <see cref="Sleep"/> ends the attempt that runs,
    /// and a later PlayFab sign-in that runs, as a suspend does, and it keeps the saves of the signed-in
    /// player bound when they are ready, so play goes on after the wake with no new load, also with no
    /// connection and for a player who has no PlayFab sign-in. The resume checks the XBOX user in the same way.
    /// </para>
    /// </remarks>
    public sealed partial class OnlineAccount : IIdentityService, ISignInProgress, IOnlineSignIn
    {
        // Two minutes, the time limit that the PlayFab adapter's sign-in sample gives an XBOX add.
        private static readonly TimeSpan XboxAddTimeLimit = TimeSpan.FromMinutes(2);

        // Two minutes, as for the add: the time that an attempt waits until the PlayFab adapter no longer uses an XBOX
        // user who has signed out, so that the account can remove that user and add the user who is signed in now.
        private static readonly TimeSpan XboxUserRemovalTimeLimit = TimeSpan.FromMinutes(2);

        // Five minutes. The folder call of the saves can show the system's window for a sync or a conflict,
        // which waits for the player, so it gets more time than the silent add.
        private static readonly TimeSpan SaveSyncTimeLimit = TimeSpan.FromMinutes(5);

        private const string DisplayNameNotSetMessage =
            "NetRumble sign-in: PlayFab did not take the gamertag as the display name, so PlayFab's lists of players "
                + "can show no name for this player. ";

        private readonly TitleCheck _titleCheck;
        private readonly XboxUsers _xboxUsers;
        private readonly PlayFabRuntimeHost _playFab;
        private readonly XboxGameSaves _saves;
        private readonly IConnectivity _connectivity;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly Queue<TaskCompletionSource<PlatformResult>> _canceled =
            new Queue<TaskCompletionSource<PlatformResult>>();
        private TaskCompletionSource<PlatformResult>? _attempt;
        private Step _step;
        private TimeSpan _deadline;
        private Task<PlatformResult>? _xboxAdd;
        private Task<SaveResult>? _savesPreparation;

        // The PlayFab calls of the attempt's steps, and of the later PlayFab
        // sign-in of a player who signed in without it. Each has its own operation.
        private readonly PlayFabPlayerCalls _attemptCalls;
        private readonly IPlayFabPlayerCalls _laterCalls;
        private readonly ISavesRequestHold? _savesHold;
        private LaterStep _laterStep;
        private TimeSpan _laterStepStarted;
        private PlatformStatus _lastOnlineFailure;

        // True while the attempt needs a PlayFab sign-in to finish: from its start until its PlayFab step defers.
        // An attempt that only loads the saves again after a resume never needs one.
        private bool _attemptNeedsPlayFab;

        // The result of an attempt that a change of the XBOX user ended in this update, before its step did.
        private PlatformResult? _endedByChange;

        // The player of the attempt, whom the saves bind to.
        // The attempt gives it to the game only after the saves have loaded.
        private PlatformUser? _candidate;
        private PlatformUser? _player;
        private PlatformUser? _announcedPlayer;
        private SignInStage _stage;
        private SignInStage _announcedStage;

        // The time of the last update, and the start of the attempt and of its step, for the durations of StepEnded.
        private TimeSpan _now;
        private TimeSpan _attemptStarted;
        private TimeSpan _stepStarted;

        // True while the XBOX user has signed out of the system and the account has not removed it yet.
        // It removes the user once the PlayFab adapter no longer uses it.
        private bool _removesXboxUser;

        // True after the shutdown. No update follows it, so the account starts no attempt any more.
        private bool _shutDown;

        // True from a resume until the next update, which checks that the XBOX user of the player is still signed in.
        private bool _checksUserAfterResume;

        // The online exit of the player who signs out: the account signs that player out of PlayFab only after it.
        private readonly IOnlineExit _onlineExit;

        // True while the online session of a player who signs out ends,
        // before the PlayFab sign-out. The deadline counts from the first update of the step.
        private bool _endingOnlineSession;
        private TimeSpan? _onlineExitDeadline;

        /// <param name="titleCheck">The title and sandbox check. Each attempt runs it first.</param>
        /// <param name="xboxUsers">The XBOX user. This account adds it,
        /// follows its changes, and the PlayFab adapter borrows its handle.</param>
        /// <param name="playFab">The host of the PlayFab adapter, with the PlayFab sign-in.</param>
        /// <param name="saves">The XBOX saves. This account binds them to its player, and it updates them.</param>
        /// <param name="onlineExit">What ends the online session of a
        /// player who signs out, before the PlayFab sign-out.</param>
        /// <param name="connectivity">The device's connection.
        /// An attempt skips the PlayFab sign-in while it is surely offline.</param>
        public OnlineAccount(
            TitleCheck titleCheck,
            XboxUsers xboxUsers,
            PlayFabRuntimeHost playFab,
            XboxGameSaves saves,
            IOnlineExit onlineExit,
            IConnectivity connectivity)
            : this(titleCheck, xboxUsers, playFab, saves, onlineExit, connectivity, new PlayFabPlayerCalls(playFab))
        {
        }

        /// <summary>
        /// The online account, with the calls of its later PlayFab sign-in,
        /// which a development run can plant a failure in.
        /// </summary>
        /// <param name="titleCheck">The title and sandbox check. Each attempt runs it first.</param>
        /// <param name="xboxUsers">The XBOX user. This account adds it,
        /// follows its changes, and the PlayFab adapter borrows its handle.</param>
        /// <param name="playFab">The host of the PlayFab adapter, with the PlayFab sign-in.</param>
        /// <param name="saves">The XBOX saves. This account binds them to its player, and it updates them.</param>
        /// <param name="onlineExit">What ends the online session of a
        /// player who signs out, before the PlayFab sign-out.</param>
        /// <param name="connectivity">The device's connection.
        /// An attempt skips the PlayFab sign-in while it is surely offline.</param>
        /// <param name="laterCalls">The calls of the later PlayFab sign-in of a
        /// player who signed in without PlayFab, and of its display name.</param>
        /// <param name="savesHold">The hold of the saves request of a development run, or null.</param>
        internal OnlineAccount(
            TitleCheck titleCheck,
            XboxUsers xboxUsers,
            PlayFabRuntimeHost playFab,
            XboxGameSaves saves,
            IOnlineExit onlineExit,
            IConnectivity connectivity,
            IPlayFabPlayerCalls laterCalls,
            ISavesRequestHold? savesHold = null)
        {
            _titleCheck = titleCheck ?? throw new ArgumentNullException(nameof(titleCheck));
            _xboxUsers = xboxUsers ?? throw new ArgumentNullException(nameof(xboxUsers));
            _playFab = playFab ?? throw new ArgumentNullException(nameof(playFab));
            _saves = saves ?? throw new ArgumentNullException(nameof(saves));
            _onlineExit = onlineExit ?? throw new ArgumentNullException(nameof(onlineExit));
            _connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            _attemptCalls = new PlayFabPlayerCalls(playFab);
            _laterCalls = laterCalls ?? throw new ArgumentNullException(nameof(laterCalls));
            _savesHold = savesHold;
        }

        /// <inheritdoc />
        public event Action<PlatformUser?>? UserChanged;

        /// <inheritdoc />
        public event Action<AccountChange>? AccountChanged;

        /// <inheritdoc />
        public event Action<SignInStage>? StageChanged;

        /// <summary>
        /// A step of the account ended: the title check, the XBOX user, the PlayFab sign-in, the display name,
        /// the saves, a whole attempt, the sign-out of a signed-in player, the removal of an XBOX user who signed out,
        /// or the check of the communications privilege after a change. Only the start-up listens,
        /// to write its outcome line, so a handler only records the end and never calls the account.
        /// </summary>
        public event Action<AccountStepEnd>? StepEnded;

        /// <summary>The step that an attempt is on. A step that waits for a service has a deadline.</summary>
        private enum Step
        {
            /// <summary>No attempt runs.</summary>
            None = 0,

            /// <summary>
            /// An attempt has started. The next update checks the title, the sandbox and the PlayFab adapter.
            /// </summary>
            Starting,

            /// <summary>
            /// The online session of the player who signed out ends, and only then does the account sign that
            /// player out of PlayFab. The attempt waits until then, within the time limit of the online exit.
            /// </summary>
            EndingOnlineSession,

            /// <summary>
            /// The XBOX user of an earlier sign-in has signed out, and the PlayFab adapter still uses it.
            /// The update removes it once the PlayFab adapter no longer does, until
            /// <see cref="XboxUserRemovalTimeLimit"/>.
            /// </summary>
            RemovingXboxUser,

            /// <summary>The add of the XBOX user runs, until its answer or <see cref="XboxAddTimeLimit"/>.</summary>
            AddingXboxUser,

            /// <summary>The PlayFab sign-in runs, until PlayFab answers or the PlayFab adapter's time limit
            /// passes.</summary>
            SigningInToPlayFab,

            /// <summary>
            /// The change of the display name runs, until PlayFab answers or the PlayFab adapter's time limit passes.
            /// </summary>
            PublishingGamertag,

            /// <summary>
            /// The hold of the saves request waits for its release or its own deadline.
            /// Only an account with a hold takes this step.
            /// </summary>
            HoldingSavesRequest,

            /// <summary>
            /// The XBOX saves get ready and load, until they answer or <see cref="SaveSyncTimeLimit"/> passes.
            /// </summary>
            SyncingSaves,
        }

        /// <summary>
        /// The step of the later PlayFab sign-in of a player who signed in without PlayFab.
        /// Each call has the PlayFab adapter's time limit.
        /// </summary>
        private enum LaterStep
        {
            /// <summary>No later PlayFab sign-in runs.</summary>
            None = 0,

            /// <summary>The PlayFab sign-in runs, until PlayFab answers or the PlayFab adapter's time limit
            /// passes.</summary>
            SigningInToPlayFab,

            /// <summary>The change of the display name runs, best effort, after the PlayFab sign-in worked.</summary>
            PublishingGamertag,
        }

        /// <summary>
        /// The signed-in player, or null. It holds the player only after the whole chain has ended with Ok.
        /// </summary>
        public PlatformUser? CurrentUser => _player;

        /// <inheritdoc />
        public SignInStage CurrentStage => _announcedStage;

        /// <inheritdoc />
        /// <remarks>
        /// The PlayFab adapter's own state of the sign-in decides it, except while the later PlayFab sign-in waits for
        /// this account's update to take PlayFab's answer: then it is <see cref="OnlineSignInState.SigningIn"/>.
        /// The PlayFab adapter's pump ends the call earlier in the frame than that update,
        /// and online play reads the state between them. So a reader sees the end only after the update
        /// has written the line of the step and kept the status of a failure in <see cref="LastFailure"/>.
        /// </remarks>
        public OnlineSignInState State => _player is null ? OnlineSignInState.NoPlayer
            : _laterStep == LaterStep.SigningInToPlayFab ? OnlineSignInState.SigningIn
            : _playFab.SignIn?.State switch
            {
                SignInState.SignedIn => OnlineSignInState.SignedIn,
                SignInState.SigningIn => OnlineSignInState.SigningIn,
                _ => OnlineSignInState.NotSignedIn,
            };

        /// <inheritdoc />
        public PlatformStatus LastFailure => _lastOnlineFailure;

        /// <summary>
        /// True when the saves of <paramref name="player"/> are ready:
        /// <paramref name="player"/> is the signed-in player of this account, whose sign-in
        /// ended only after the saves had loaded, and the saves are still bound to that player.
        /// </summary>
        public bool HasReadySaves(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            return ReferenceEquals(player, _player) && _saves.IsReadyFor(player);
        }

        /// <summary>
        /// Checks now whether the signed-in player may use real-time voice and text chat:
        /// the communications privilege of the player's XBOX account. A privilege can change at any time,
        /// so the account checks it again after each change of the privileges.
        /// The match chat checks it at its own point of use through <see cref="IPlayerPrivileges"/>.
        /// </summary>
        /// <returns>
        /// Ok when the account has the privilege. NoPrivilege when the settings of the account deny it.
        /// NotSignedIn when no player is signed in, or when the account needs a fix in the system's window.
        /// Unavailable in a build without the GDK. Failed when the check failed.
        /// The raw detail names the call and its HRESULT, or the reason of the denial.
        /// </returns>
        public PlatformResult CheckCommunications()
        {
            _thread.Verify();

            return _player is null
                ? PlatformResult.Fail(
                    PlatformStatus.NotSignedIn,
                    "No player is signed in, so no privilege can be checked.")
                : _xboxUsers.CheckCommunications();
        }

        /// <inheritdoc />
        /// <remarks>After <see cref="Shutdown"/>, it starts no attempt, and its task has ended with Canceled.</remarks>
        public Task<PlatformResult> SignInAsync()
        {
            _thread.Verify();

            // No update follows the shutdown, so an attempt would never end.
            if (_shutDown)
            {
                return Task.FromResult(PlatformResult.Canceled());
            }

            if (_attempt is null)
            {
                // The next update takes the first step, so the attempt ends only from the update.
                // A signed-in player needs no step, unless a suspend released the player's saves.
                _attempt = new TaskCompletionSource<PlatformResult>();
                _step = Step.Starting;
                _stage = _player is null ? SignInStage.Starting : SignInStage.None;
            }

            return _attempt.Task;
        }

        /// <inheritdoc />
        /// <remarks>
        /// The PlayFab sign-in of the signed-in player runs in the update, with the PlayFab adapter's time limit,
        /// and the display name follows it, best effort. Each end writes the line of its step.
        /// It starts nothing after <see cref="Shutdown"/>, and nothing after a PlayFab sign-in that ended
        /// with Unavailable, such as a player who has no PlayFab account and may not have one made (XR-013):
        /// <see cref="LastFailure"/> keeps that status until the player signs in again.
        /// </remarks>
        public void BeginSignIn()
        {
            _thread.Verify();

            if (_shutDown || State != OnlineSignInState.NotSignedIn || _laterStep != LaterStep.None)
            {
                return;
            }

            // The PlayFab adapter does not run, or its sign-in shuts down with the game.
            if (_playFab.SignIn is not { State: SignInState.SignedOut } signIn)
            {
                _lastOnlineFailure = PlatformStatus.Unavailable;
                return;
            }

            // A refusal that no new PlayFab sign-in can change before the
            // player signs in again, so no call runs, as in MonoGame.
            if (_lastOnlineFailure == PlatformStatus.Unavailable)
            {
                return;
            }

            var started = _laterCalls.BeginSignIn(signIn, AccountCreationOfXboxUser());

            if (started.Failed)
            {
                EndLaterSignIn(started, TimeSpan.Zero);
                return;
            }

            _laterStep = LaterStep.SigningInToPlayFab;
            _laterStepStarted = _now;
        }

        /// <inheritdoc />
        /// <remarks>
        /// It ends the step that runs. It releases the saves, and it stops an add of the XBOX user. It keeps the XBOX
        /// user that the device gave, so the next sign-in uses that user again. A signed-in player is gone at once:
        /// the online exit starts, and the account signs the player out of PlayFab when the exit has ended,
        /// or at its time limit, in an update. With no online session to end, that is at once. A player who has
        /// no PlayFab sign-in needs no PlayFab call. A later PlayFab sign-in that runs ends with the sign-out.
        /// The attempt that runs ends with Canceled, and <see cref="UserChanged"/> follows, in the next update.
        /// </remarks>
        public void SignOut()
        {
            _thread.Verify();
            StopStep();
            StopLaterSignIn();
            _endedByChange = null;

            if (_player is not null)
            {
                // Nothing reads or writes the saves of a player who has signed out.
                _saves.Release();
                _player = null;
                BeginPlayFabSignOut();
            }

            if (_attempt is not null)
            {
                _canceled.Enqueue(_attempt);
                _attempt = null;
            }

            _stage = SignInStage.None;
        }

        /// <summary>
        /// The last update of the account, when the game ends. It takes the steps of <see cref="SignOut"/>,
        /// and it ends the saves. Then the attempt that ran and every task that waits end at once,
        /// because no update follows: the attempt with Canceled, and a preparation of the saves with Stale.
        /// From then on, <see cref="SignInAsync"/> starts no attempt, and <see cref="Update"/> does nothing.
        /// </summary>
        /// <remarks>
        /// Call it once, on the main thread, after the screens have closed and before the PlayFab adapter shuts down.
        /// The PlayFab adapter then waits for the PlayFab call that the sign-out leaves running,
        /// and only after that does the XBOX user's handle close. When the online exit of the player has not ended,
        /// no update is left to wait in, so the account does not sign the player out of PlayFab itself:
        /// the PlayFab adapter's shutdown closes its subsystems in reverse order, and the sign-in last.
        /// A folder call of the saves that still runs closes its own handle of the XBOX user when the GDK answers.
        /// It raises no event, because nothing listens at the end, but <see cref="CurrentStage"/> is None and
        /// <see cref="CurrentUser"/> is null after it. A change of the XBOX user that has not reached the account is
        /// dropped, and so is a removal of an XBOX user who signed out: the PlayFab adapter's shutdown ends its calls
        /// first, and then the end of the XBOX user closes the handle. A second call does nothing.
        /// </remarks>
        public void Shutdown()
        {
            _thread.Verify();

            if (_shutDown)
            {
                return;
            }

            _shutDown = true;
            SignOut();
            _saves.Shutdown();
            EndCanceledAttempts();

            // The screens have closed, and a handler could reach objects
            // that the end has disposed, so no event tells this.
            _announcedStage = SignInStage.None;
            _announcedPlayer = null;
        }

        /// <summary>
        /// The platform suspends the game. The attempt that runs ends, with Canceled in the first update after the
        /// resume, and the saves are released, because the GDK lets go of the save folder during a suspend. A later
        /// PlayFab sign-in that runs ends too, with the PlayFab adapter's sign-out. The player keeps the PlayFab
        /// sign-in that it has, and the XBOX user stays, so the next attempt only loads the saves again. It starts no
        /// wait.
        /// </summary>
        /// <returns>True when the saves of the signed-in player were ready, so the suspend released them.</returns>
        public bool Suspend()
        {
            _thread.Verify();

            if (_shutDown)
            {
                return false;
            }

            var releasesReadySaves = SignedInPlayerHasReadySaves;
            EndAttemptForSuspend();
            _saves.Release();
            return releasesReadySaves;
        }

        /// <summary>
        /// The PC goes to Sleep or Hibernate. As at a suspend, the attempt that runs ends,
        /// with Canceled in the first update after the wake, and a later PlayFab sign-in that runs ends too,
        /// so online play needs a new PlayFab sign-in after the wake. The saves of the signed-in player stay bound when
        /// they are ready, because Windows keeps the process and its save folder, so play with no connection goes on;
        /// saves that are not ready yet are released, and the next attempt loads them. It starts no wait.
        /// </summary>
        /// <returns>True when the saves of the signed-in player were ready, so they stay bound.</returns>
        public bool Sleep()
        {
            _thread.Verify();

            if (_shutDown)
            {
                return false;
            }

            var keepsReadySaves = SignedInPlayerHasReadySaves;
            EndAttemptForSuspend();

            if (!keepsReadySaves)
            {
                _saves.Release();
            }

            return keepsReadySaves;
        }

        /// <summary>
        /// The game runs again after a suspend or a sleep.
        /// The next update checks that the XBOX user of the signed-in player is still signed in,
        /// after the changes that came meanwhile. A user who left takes the steps of a sign-out then.
        /// </summary>
        public void Resume()
        {
            _thread.Verify();
            _checksUserAfterResume = !_shutDown;
        }

        /// <summary>
        /// Updates the saves, takes the changes of the XBOX user one at a time and raises the event of each,
        /// takes the next steps of an attempt, ends it when its result is known, and raises the other events.
        /// Call it once a frame on the main thread, after the GDK callbacks, the update of the
        /// XBOX user and the pump of the PlayFab adapter. After <see cref="Shutdown"/>, it does nothing.
        /// </summary>
        /// <param name="now">The time since the game started,
        /// from a clock that never goes back. The deadlines count from it.</param>
        public void Update(TimeSpan now)
        {
            _thread.Verify();

            if (_shutDown)
            {
                return;
            }

            _now = now;

            // A step that a call took since the last update, such as the start of an attempt, comes first.
            AnnounceStage();

            // The saves end their preparation first, so the attempt
            // sees the answer of the GDK in the frame where it comes.
            _saves.Update();
            EndCanceledAttempts();

            // The changes of the XBOX user come before the steps, so an attempt never goes on with a user who has left.
            // Each change raises its event before the next one, and a handler of that event can end the account.
            TakeXboxUserChanges();

            if (_shutDown)
            {
                return;
            }

            // After a resume, a user who left during the suspend counts as signed out, also when no change event came.
            CheckUserAfterResume();

            if (_shutDown)
            {
                return;
            }

            // The PlayFab sign-out of a player who signed out waits for
            // the online exit, and the XBOX user waits for that sign-out.
            TakeOnlineExit(now);
            RemoveXboxUserWhenFree();

            // The later PlayFab sign-in that an online choice asked for.
            TakeLaterSignIn(now);

            var attempt = _attempt;
            var result = attempt is null ? null : _endedByChange ?? TakeSteps(now);
            _endedByChange = null;

            if (result.HasValue)
            {
                _attempt = null;
                _step = Step.None;
                _stage = SignInStage.None;

                // An attempt that ended without a player leaves no sign-in
                // and no bound saves behind, so the next one starts clean.
                if (_player is null)
                {
                    LeaveNoSignIn();
                }
            }

            AnnounceStage();
            AnnouncePlayer();

            // A handler of UserChanged can sign the player out again before the task ends.
            if (attempt is not null && result is { } ended)
            {
                var final = ended.Succeeded && _player is null ? PlatformResult.Canceled() : ended;
                ReportSignIn(final, now - _attemptStarted);
                attempt.SetResult(final);
            }
        }

        /// <summary>
        /// The status of a save step that did not end with Ok or Missing. The raw detail names the call or the file,
        /// never a folder, and the text for the player stays out of it, because the screens word each status.
        /// </summary>
        private static PlatformResult FailureOf(SaveResult result) => result.Status == SaveStatus.Stale
            ? PlatformResult.Canceled()
            : PlatformResult.Fail(PlatformStatus.Failed, result.Diagnostics.Length == 0 ? null : result.Diagnostics);
    }
}
