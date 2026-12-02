// The end of a sign-in attempt, its stop, the sign-out of PlayFab, and the report of each step's end.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using UnityEngine;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class OnlineAccount
    {
        /// <summary>The last step: the player of this sign-in, whose saves have loaded.</summary>
        private PlatformResult Finish()
        {
            // Only the shutdown of the PlayFab adapter signs the player out here, when the game quits.
            if (!HasNeededPlayFab() || _candidate is not { } player || !_saves.IsReadyFor(player))
            {
                return PlatformResult.Canceled();
            }

            _player = player;
            _candidate = null;
            return PlatformResult.Ok();
        }

        /// <summary>
        /// True when the attempt has the PlayFab sign-in that it needs: it needs none, or the PlayFab adapter still has
        /// it. Only the shutdown of the PlayFab adapter ends that sign-in during an attempt, when the game quits.
        /// </summary>
        private bool HasNeededPlayFab() => !_attemptNeedsPlayFab || _playFab.SignIn is { State: SignInState.SignedIn };

        /// <summary>True when the saves of the signed-in player are ready.</summary>
        private bool SignedInPlayerHasReadySaves => _player is { } player && _saves.IsReadyFor(player);

        /// <summary>
        /// Ends the attempt that runs, at a suspend or a sleep, with Canceled in the first update after the resume,
        /// the step that runs, and a later PlayFab sign-in that runs, with the PlayFab adapter's sign-out. It starts no
        /// wait.
        /// </summary>
        private void EndAttemptForSuspend()
        {
            StopStep();
            StopLaterSignIn();
            _endedByChange = null;

            if (_attempt is not null)
            {
                _canceled.Enqueue(_attempt);
                _attempt = null;
            }

            _stage = SignInStage.None;
        }

        /// <summary>
        /// Ends the step that runs. A call that a service still runs for it goes on, and its answer is dropped.
        /// </summary>
        private void StopStep()
        {
            switch (_step)
            {
                case Step.AddingXboxUser:
                    // The add stops, and XboxUsers closes the user that the GDK gives later. A user of an earlier
                    // add stays, because a PlayFab call of an earlier attempt can still read its handle: the account
                    // removes a user only when it leaves the system, and only once the PlayFab adapter no longer uses
                    // it.
                    _xboxUsers.CancelAdd();
                    _xboxAdd = null;
                    break;

                case Step.SigningInToPlayFab:
                    // The PlayFab call goes on after the sign-out, and it can still read the handle of the XBOX user.
                    // The user stays: the account removes it only when it leaves the system,
                    // and only once the PlayFab adapter no longer uses it.
                    _ = SignOutOfPlayFab();
                    break;

                case Step.PublishingGamertag:
                    // The call of the display name uses the player's PlayFab entity, not the XBOX user's handle.
                    _ = SignOutOfPlayFab();
                    break;

                case Step.SyncingSaves:
                    // The folder call has its own handle of the XBOX user, so the user stays as it is.
                    // A player who loads the saves again after a suspend keeps the PlayFab sign-in:
                    // only a sign-out of that player ends it.
                    _savesPreparation = null;
                    _saves.Release();

                    if (_player is null)
                    {
                        _ = SignOutOfPlayFab();
                    }

                    break;
            }

            _candidate = null;
            _savesHold?.Clear();
            _attemptCalls.Release();
            _step = Step.None;
        }

        /// <summary>
        /// Leaves nothing of an attempt that ended without a player: it releases the saves,
        /// and it signs out of PlayFab when the attempt had signed in, so that the next attempt can sign in again.
        /// While the online exit of the last player runs, that player's sign-out waits for the exit.
        /// </summary>
        private void LeaveNoSignIn()
        {
            _candidate = null;
            _savesPreparation = null;
            _saves.Release();

            if (!_endingOnlineSession && _playFab.SignIn is { State: SignInState.SignedIn })
            {
                _ = SignOutOfPlayFab();
            }
        }

        /// <summary>
        /// Starts the PlayFab sign-out of the player who has just gone: first the online exit, which ends the
        /// player's online session, then the PlayFab sign-out. With nothing to end, the sign-out comes at once.
        /// Otherwise the update takes it when the exit has ended, or at the exit's time limit.
        /// </summary>
        private void BeginPlayFabSignOut()
        {
            _onlineExit.Begin();

            if (_onlineExit.HasEnded)
            {
                EndPlayFabSignOut();
                return;
            }

            _endingOnlineSession = true;
            _onlineExitDeadline = null;
            Debug.Log(
                "NetRumble account: the player's online session ends first, and then the account signs the player out "
                    + "of PlayFab.");
        }

        /// <summary>
        /// Takes the PlayFab sign-out of a player who signed out once the online exit has ended, or at its time limit,
        /// which counts from the first update of the exit. A late exit goes on, and the log says so.
        /// </summary>
        private void TakeOnlineExit(TimeSpan now)
        {
            if (!_endingOnlineSession)
            {
                return;
            }

            _onlineExitDeadline ??= now + _onlineExit.TimeLimit;

            if (!_onlineExit.HasEnded)
            {
                if (now < _onlineExitDeadline)
                {
                    return;
                }

                Debug.LogWarning(
                    "NetRumble account: the player's online session did not end within its time limit, "
                        + "so the account signs the player out of PlayFab now.");
            }

            _endingOnlineSession = false;
            _onlineExitDeadline = null;
            EndPlayFabSignOut();
        }

        /// <summary>
        /// Signs the player who has gone out of PlayFab, and tells the start-up how the sign-out ended.
        /// A player who has no PlayFab sign-in needs no call:
        /// the PlayFab adapter would refuse it, because nobody is signed in and no sign-in runs.
        /// </summary>
        private void EndPlayFabSignOut()
        {
            if (_playFab.SignIn is { State: SignInState.SignedOut })
            {
                StepEnded?.Invoke(AccountStepEnd.WorkedWithoutPlayFab(AccountStep.SignOut, TimeSpan.Zero));
                return;
            }

            ReportSignOut(SignOutOfPlayFab());
        }

        /// <summary>
        /// Signs the player out of PlayFab. Returns the PlayFab adapter's answer, or null when the PlayFab adapter does
        /// not run.
        /// </summary>
        private KitResult? SignOutOfPlayFab()
        {
            // The PlayFab adapter refuses a sign-out only when nobody is signed in and no sign-in runs,
            // or after its shutdown has begun. Then nothing is left to end.
            return _playFab.SignIn?.SignOut();
        }

        /// <summary>Ends the attempts that a sign-out stopped, with Canceled.</summary>
        private void EndCanceledAttempts()
        {
            while (_canceled.Count > 0)
            {
                _canceled.Dequeue().SetResult(PlatformResult.Canceled());
                Report(AccountStep.SignIn, PlatformResult.Canceled(), TimeSpan.Zero);
            }
        }

        /// <summary>
        /// Tells the start-up how a step ended.
        /// A step without a PlayFab adapter call gives only the HRESULT of a GDK call, or 0.
        /// </summary>
        private void Report(AccountStep step, PlatformResult result, TimeSpan duration, int code = 0)
            => StepEnded?.Invoke(AccountStepEnd.Of(step, result, duration, code));

        /// <summary>
        /// Tells the start-up how the add of the XBOX user ended.
        /// The line of an added user whose PlayFab sign-ins may make no PlayFab account says so (XR-013),
        /// so that a reader of the lines can tell why PlayFab may answer that the user has no account.
        /// </summary>
        private void ReportXboxUser(PlatformResult result, TimeSpan duration)
        {
            if (result.Succeeded && AccountCreationOfXboxUser() == AccountCreation.ExistingAccountOnly)
            {
                StepEnded?.Invoke(AccountStepEnd.XboxUserWithoutAccountCreation(duration));
                return;
            }

            Report(AccountStep.XboxUser, result, duration, _xboxUsers.LastAddCode);
        }

        /// <summary>
        /// Tells the start-up how a whole attempt ended. An attempt that ends with a player who has no
        /// PlayFab sign-in says so, so that a reader of the lines can tell it from a sign-in with PlayFab.
        /// </summary>
        private void ReportSignIn(PlatformResult result, TimeSpan duration)
        {
            if (result.Succeeded && _playFab.SignIn is not { State: SignInState.SignedIn })
            {
                StepEnded?.Invoke(AccountStepEnd.WorkedWithoutPlayFab(AccountStep.SignIn, duration));
                return;
            }

            Report(AccountStep.SignIn, result, duration);
        }

        /// <summary>
        /// Tells the start-up how a step with a PlayFab adapter call ended, with the codes of the call's result.
        /// </summary>
        private void ReportKitCall(AccountStep step, PlatformResult result, KitResult call, TimeSpan duration)
            => StepEnded?.Invoke(AccountStepEnd.OfKitCall(step, result, call, duration));

        /// <summary>
        /// Tells the start-up how the change of the display name ended.
        /// A call that ended before PlayFab answered may have taken effect.
        /// </summary>
        private void ReportDisplayName(KitResult call, TimeSpan duration)
            => StepEnded?.Invoke(AccountStepEnd.OfDisplayName(call, duration));

        /// <summary>Tells the start-up how the sign-out of a signed-in player ended.</summary>
        private void ReportSignOut(KitResult? call)
        {
            if (call is not { } answer)
            {
                // The PlayFab adapter does not run any more, so nothing is signed in to PlayFab.
                StepEnded?.Invoke(
                    new AccountStepEnd(
                        AccountStep.SignOut,
                        StepOutcome.EndedByShutdown,
                        PlatformStatus.Ok,
                        TitleCheckPart.None,
                        0,
                        null,
                        TimeSpan.Zero));
                return;
            }

            var outcome = answer.Succeeded
                ? StepOutcome.Worked
                : answer.Code == KitErrorCode.ShutDown ? StepOutcome.EndedByShutdown : StepOutcome.Failed;
            var status = outcome == StepOutcome.Failed ? PlatformStatus.Failed : PlatformStatus.Ok;
            StepEnded?.Invoke(
                new AccountStepEnd(
                    AccountStep.SignOut,
                    outcome,
                    status,
                    TitleCheckPart.None,
                    answer.HResult,
                    KitResults.ErrorName(answer),
                    TimeSpan.Zero));
        }
    }
}
