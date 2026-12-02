// The sign-in steps: the Xbox user, the PlayFab sign-in, the display name and the saves.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Storage;
using ConnectivityStatus = NetRumble.Platform.Networking.ConnectivityStatus;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class OnlineAccount
    {
        /// <summary>
        /// True for the steps that go on with the XBOX user of the attempt: the add,
        /// whose user's changes reach the account only once the add has given that user, and every later step.
        /// </summary>
        private static bool GoesOnWithXboxUser(Step step)
        {
            if (step == Step.AddingXboxUser
                || step == Step.SigningInToPlayFab
                || step == Step.PublishingGamertag
                || step == Step.HoldingSavesRequest
                || step == Step.SyncingSaves)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Takes each step that can go on now.
        /// Returns the result once the attempt has ended, or null while a step waits.
        /// </summary>
        private PlatformResult? TakeSteps(TimeSpan now)
        {
            while (true)
            {
                var step = _step;
                PlatformResult? result = step switch
                {
                    Step.Starting => Start(now),
                    Step.EndingOnlineSession => _endingOnlineSession ? null : Start(now),
                    Step.RemovingXboxUser => TakeXboxUserRemoval(now),
                    Step.AddingXboxUser => TakeXboxUser(now),
                    Step.SigningInToPlayFab => TakePlayFabSignIn(now),
                    Step.PublishingGamertag => TakeDisplayName(now),
                    Step.HoldingSavesRequest => TakeSavesHold(now),
                    Step.SyncingSaves => TakeSaves(now),
                    _ => PlatformResult.Fail(PlatformStatus.Failed, "The online account had no step for its attempt."),
                };

                // The attempt has ended, or its step waits for a service.
                if (result.HasValue || _step == step)
                {
                    return result;
                }
            }
        }

        /// <summary>
        /// The first step: the checks that need no service call, before any XBOX call. Then the XBOX user.
        /// </summary>
        private PlatformResult? Start(TimeSpan now)
        {
            _attemptStarted = now;

            if (_player is { } player)
            {
                // After a suspend, the saves of the signed-in player load again. Otherwise the player is ready.
                // The player keeps the PlayFab sign-in that it has, so this attempt needs none.
                _attemptNeedsPlayFab = false;
                return _saves.IsReadyFor(player) ? PlatformResult.Ok() : BeginSavesAgain(player, now);
            }

            _attemptNeedsPlayFab = true;
            _lastOnlineFailure = PlatformStatus.Ok;

            // The player of the last sign-in leaves PlayFab only
            // after the online exit, so a new sign-in waits for that.
            if (_endingOnlineSession)
            {
                _stage = SignInStage.FinishingPreviousSession;
                _step = Step.EndingOnlineSession;
                return null;
            }

            // In another sandbox, the platform can close the game when
            // it asks for sign-in, so the check comes first, each time.
            var check = _titleCheck.Compare();
            StepEnded?.Invoke(
                new AccountStepEnd(
                    AccountStep.TitleCheck,
                    AccountStepEnd.OutcomeOf(check.Result),
                    check.Result.Status,
                    check.Part,
                    check.Code,
                    null,
                    TimeSpan.Zero));

            if (check.Result.Failed)
            {
                return check.Result;
            }

            // The PlayFab adapter starts with the game. When its start failed,
            // the start-up log says why, and the attempt stops: play with no connection
            // covers a PlayFab that cannot be reached, not a PlayFab adapter that does not run.
            if (_playFab.SignIn is not { } signIn)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "The PlayFab adapter does not run in this session, so the PlayFab sign-in cannot start. "
                        + "The start-up log says why.");
            }

            if (!signIn.IsXboxSignInAvailable)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The PlayFab adapter settings or this build have no XBOX sign-in.");
            }

            return BeginXboxUser(now);
        }

        /// <summary>
        /// Adds the XBOX user who started the game. An XBOX user of an earlier
        /// sign-in who has signed out goes first, once the PlayFab adapter no longer uses it.
        /// </summary>
        private PlatformResult? BeginXboxUser(TimeSpan now)
        {
            // A user can leave without a change event that the account has seen, for example while no attempt ran.
            if (_xboxUsers.HoldsUserWhoLeft)
            {
                _removesXboxUser = true;
                RemoveXboxUserWhenFree();
            }

            if (_removesXboxUser)
            {
                _stage = SignInStage.FinishingPreviousSession;
                _deadline = now + XboxUserRemovalTimeLimit;
                _stepStarted = now;
                _step = Step.RemovingXboxUser;
                return null;
            }

            return StartXboxAdd(now);
        }

        /// <summary>
        /// Waits until the update has removed the XBOX user who signed out, then adds the user who is signed in now.
        /// The removal comes first, so a removal in the frame of the deadline still counts.
        /// </summary>
        private PlatformResult? TakeXboxUserRemoval(TimeSpan now)
        {
            if (!_removesXboxUser)
            {
                return StartXboxAdd(now);
            }

            if (now < _deadline)
            {
                return null;
            }

            // The user stays: only the owner may decide to close a handle that a PlayFab call can still read.
            var timedOut = PlatformResult.Fail(
                PlatformStatus.TimedOut,
                "PlayerSignIn.IsXboxUserInUse stayed true for two minutes after the XBOX user signed out, "
                    + "so the game could not add the user again.");
            Report(AccountStep.XboxUserRemoval, timedOut, now - _stepStarted);
            return timedOut;
        }

        /// <summary>
        /// Starts the add of the XBOX user, with its deadline. The add keeps a user who is still signed in.
        /// </summary>
        private PlatformResult? StartXboxAdd(TimeSpan now)
        {
            _stage = SignInStage.SigningInToXbox;
            _xboxAdd = _xboxUsers.AddDefaultUserAsync();
            _deadline = now + XboxAddTimeLimit;
            _stepStarted = now;
            _step = Step.AddingXboxUser;
            return null;
        }

        /// <summary>
        /// Waits for the XBOX add. Its answer comes first, so an answer in the frame of the deadline still counts.
        /// </summary>
        private PlatformResult? TakeXboxUser(TimeSpan now)
        {
            if (_xboxAdd is { IsCompleted: true } add)
            {
                _xboxAdd = null;
                ReportXboxUser(add.Result, now - _stepStarted);
                return add.Result.Failed ? add.Result : BeginPlayFabSignIn(now);
            }

            if (now < _deadline)
            {
                return null;
            }

            // The add stops, and XboxUsers closes the user that the GDK gives later. A user of an earlier add stays.
            _xboxUsers.CancelAdd();
            _xboxAdd = null;
            var timedOut = PlatformResult.Fail(
                PlatformStatus.TimedOut,
                "XUserAddAsync did not answer within two minutes, so the add stopped.");
            Report(AccountStep.XboxUser, timedOut, now - _stepStarted);
            return timedOut;
        }

        /// <summary>
        /// Signs the XBOX user in to PlayFab, with the time limit of the PlayFab adapter.
        /// While the device is surely offline, the attempt skips the call and goes on without PlayFab.
        /// </summary>
        private PlatformResult? BeginPlayFabSignIn(TimeSpan now)
        {
            if (_playFab.SignIn is not { } signIn)
            {
                // The PlayFab adapter stops only when the game ends.
                return PlatformResult.Canceled();
            }

            if (_xboxUsers.CurrentUser is null)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "The XBOX add ended with Ok, but XboxUsers has no user.");
            }

            if (_connectivity.IsSurelyOffline)
            {
                StepEnded?.Invoke(
                    AccountStepEnd.PlayFabDeferred(
                        PlatformStatus.NetworkFailure,
                        _connectivity.Status,
                        0,
                        null,
                        TimeSpan.Zero));
                return GoOnWithoutPlayFab(PlatformStatus.NetworkFailure, now);
            }

            _stage = SignInStage.SigningInToPlayFab;
            var started = _attemptCalls.BeginSignIn(signIn, AccountCreationOfXboxUser());

            if (started.Failed)
            {
                return EndPlayFabSignIn(started, TimeSpan.Zero, now);
            }

            _stepStarted = _now;
            _step = Step.SigningInToPlayFab;
            return null;
        }

        /// <summary>
        /// Whether a PlayFab sign-in of the XBOX user may make a PlayFab account:
        /// only for a teen or an adult, as MonoGame NetRumble decides (XR-013).
        /// A child, or a user whose age group is unknown, signs in only to the account that the user has.
        /// </summary>
        private AccountCreation AccountCreationOfXboxUser()
            => _xboxUsers.AgeGroup.AllowsSilentAccountCreation()
                ? AccountCreation.CreateWhenMissing
                : AccountCreation.ExistingAccountOnly;

        /// <summary>Waits for the PlayFab sign-in. The PlayFab adapter's deadline ends it.</summary>
        private PlatformResult? TakePlayFabSignIn(TimeSpan now)
        {
            if (!_attemptCalls.TryTakeResult(out var result))
            {
                return null;
            }

            if (result.Failed)
            {
                return EndPlayFabSignIn(result, now - _stepStarted, now);
            }

            ReportKitCall(AccountStep.PlayFabSignIn, PlatformResult.Ok(), result, now - _stepStarted);
            return BeginDisplayName(now);
        }

        /// <summary>
        /// A PlayFab sign-in of the attempt that failed. A sign-out or the end of the game ends the attempt.
        /// Every other failure lets the attempt go on without PlayFab, and its line says why.
        /// </summary>
        private PlatformResult? EndPlayFabSignIn(KitResult call, TimeSpan duration, TimeSpan now)
        {
            var failure = KitResults.ToSignInStep("PlayerSignIn.SignInWithXboxUser", call);

            if (failure.WasCanceled)
            {
                ReportKitCall(AccountStep.PlayFabSignIn, failure, call, duration);
                return failure;
            }

            StepEnded?.Invoke(
                AccountStepEnd.PlayFabDeferred(
                    failure.Status,
                    ConnectivityStatus.Unknown,
                    call.HResult,
                    KitResults.ErrorName(call),
                    duration));
            return GoOnWithoutPlayFab(failure.Status, now);
        }

        /// <summary>
        /// The attempt goes on with the XBOX user and the saves alone.
        /// It skips the display name, which waits for the later PlayFab sign-in of an online choice.
        /// </summary>
        private PlatformResult? GoOnWithoutPlayFab(PlatformStatus reason, TimeSpan now)
        {
            _attemptNeedsPlayFab = false;
            _lastOnlineFailure = reason;
            return BeginSaves(now);
        }

        /// <summary>Gives the classic gamertag to PlayFab as the display name, best effort.</summary>
        private PlatformResult? BeginDisplayName(TimeSpan now)
        {
            _stage = SignInStage.PublishingGamertag;

            if (_playFab.SignIn is not { } signIn || _xboxUsers.CurrentUser is not { } xboxPlayer)
            {
                return PlatformResult.Canceled();
            }

            var started = _attemptCalls.BeginDisplayName(signIn, xboxPlayer.DisplayName);

            if (started.Failed)
            {
                WarnDisplayNameNotSet(started);
                ReportDisplayName(started, TimeSpan.Zero);
                return BeginSaves(now);
            }

            _stepStarted = _now;
            _step = Step.PublishingGamertag;
            return null;
        }

        /// <summary>
        /// Waits for the change of the display name. The PlayFab adapter's deadline ends it. A failure only writes a
        /// warning.
        /// </summary>
        private PlatformResult? TakeDisplayName(TimeSpan now)
        {
            if (!_attemptCalls.TryTakeResult(out var result))
            {
                return null;
            }

            if (result.Failed)
            {
                WarnDisplayNameNotSet(result);
            }

            ReportDisplayName(result, now - _stepStarted);
            return BeginSaves(now);
        }

        /// <summary>
        /// Binds the XBOX saves to the player of this sign-in, a new object for each sign-in, with its deadline.
        /// </summary>
        private PlatformResult? BeginSaves(TimeSpan now)
        {
            _stage = SignInStage.SyncingSaves;

            // Only the shutdown of the PlayFab adapter signs the player out here, when the game quits.
            // An attempt that goes on without PlayFab needs only the XBOX user.
            if (!HasNeededPlayFab() || _xboxUsers.CurrentUser is not { } xboxPlayer)
            {
                return PlatformResult.Canceled();
            }

            // The player shares the name of the XBOX user, so a new gamertag reaches the player too.
            var player = new PlatformUser(xboxPlayer.LocalId, xboxPlayer.AccountName, xboxPlayer.XboxUserId);
            return SyncSaves(player, now);
        }

        /// <summary>
        /// Loads the saves of the signed-in player again, after a suspend released them. The player keeps the PlayFab
        /// sign-in that it has, or has none, and keeps the object of the sign-in, so the game sees no new player.
        /// </summary>
        private PlatformResult? BeginSavesAgain(PlatformUser player, TimeSpan now)
        {
            _stage = SignInStage.SyncingSaves;
            return SyncSaves(player, now);
        }

        /// <summary>Starts the preparation of the saves for <paramref name="player"/>, with its deadline.</summary>
        private PlatformResult? SyncSaves(PlatformUser player, TimeSpan now)
        {
            _candidate = player;
            if (_savesHold?.Hold(now) == true)
            {
                _step = Step.HoldingSavesRequest;
                return null;
            }

            return StartSavesPreparation(player, now);
        }

        // Only an account with a hold of the saves request takes this step.
        private PlatformResult? TakeSavesHold(TimeSpan now)
        {
            var state = _savesHold?.Check(now) ?? SavesRequestHoldState.Released;
            if (state == SavesRequestHoldState.TimedOut)
            {
                return PlatformResult.Fail(
                    PlatformStatus.TimedOut,
                    "The development save preparation release did not arrive.");
            }

            return state == SavesRequestHoldState.Released && _candidate is { } player
                ? StartSavesPreparation(player, now)
                : null;
        }

        private PlatformResult? StartSavesPreparation(PlatformUser player, TimeSpan now)
        {
            _savesHold?.RequestStarted();
            _savesPreparation = _saves.PrepareAsync(player);
            _deadline = now + SaveSyncTimeLimit;
            _stepStarted = now;
            _step = Step.SyncingSaves;
            return null;
        }

        /// <summary>
        /// Waits for the saves. Their answer comes first, so an answer in the frame of the deadline still counts.
        /// </summary>
        private PlatformResult? TakeSaves(TimeSpan now)
        {
            if (_savesPreparation is { IsCompleted: true } preparation)
            {
                _savesPreparation = null;
                var prepared = preparation.Result;
                var loaded = prepared.Status == SaveStatus.Ok ? LoadSaves() : FailureOf(prepared);
                Report(AccountStep.Saves, loaded, now - _stepStarted);
                return loaded.Failed ? loaded : Finish();
            }

            if (now < _deadline)
            {
                return null;
            }

            // The folder call goes on: its answer is dropped,
            // and it closes its own handle of the XBOX user when it comes.
            _savesPreparation = null;
            _saves.Release();
            var timedOut = PlatformResult.Fail(
                PlatformStatus.TimedOut,
                "XGameSaveFilesGetFolderWithUiAsync did not answer within five minutes, so the save sync stopped.");
            Report(AccountStep.Saves, timedOut, now - _stepStarted);
            return timedOut;
        }

        /// <summary>
        /// Reads the three saves and checks them, in Godot's order, before anything sees a ready player. A save that
        /// does not exist yet is a first run. The saves tell the start-up each read and its status, never the content.
        /// </summary>
        private PlatformResult LoadSaves()
        {
            foreach (var file in new[] { SaveFile.Profile, SaveFile.History, SaveFile.Stats })
            {
                var loaded = _saves.Read(file);

                if (loaded.Status != SaveStatus.Ok && loaded.Status != SaveStatus.Missing)
                {
                    return FailureOf(loaded);
                }
            }

            return PlatformResult.Ok();
        }
    }
}
