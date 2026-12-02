// The later PlayFab sign-in, for a player who went on without PlayFab.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class OnlineAccount
    {
        /// <summary>Takes the answers of the later PlayFab sign-in and of its display name.</summary>
        private void TakeLaterSignIn(TimeSpan now)
        {
            if (_laterStep == LaterStep.None || !_laterCalls.TryTakeResult(out var result))
            {
                return;
            }

            if (_laterStep == LaterStep.PublishingGamertag)
            {
                if (result.Failed)
                {
                    WarnDisplayNameNotSet(result);
                }

                ReportDisplayName(result, now - _laterStepStarted);
                _laterStep = LaterStep.None;
                return;
            }

            if (result.Failed)
            {
                EndLaterSignIn(result, now - _laterStepStarted);
                return;
            }

            ReportKitCall(AccountStep.PlayFabSignIn, PlatformResult.Ok(), result, now - _laterStepStarted);
            _lastOnlineFailure = PlatformStatus.Ok;
            BeginLaterDisplayName(now);
        }

        /// <summary>
        /// A later PlayFab sign-in that did not work: its line, and the status for the words of the online choice.
        /// </summary>
        private void EndLaterSignIn(KitResult call, TimeSpan duration)
        {
            var failure = KitResults.ToSignInStep("PlayerSignIn.SignInWithXboxUser", call);
            ReportKitCall(AccountStep.PlayFabSignIn, failure, call, duration);
            _lastOnlineFailure = failure.Status;
            _laterStep = LaterStep.None;
        }

        /// <summary>
        /// Gives the classic gamertag to PlayFab as the display name, after a later PlayFab sign-in, best effort.
        /// </summary>
        private void BeginLaterDisplayName(TimeSpan now)
        {
            _laterStep = LaterStep.None;

            if (_playFab.SignIn is not { } signIn || _xboxUsers.CurrentUser is not { } xboxPlayer)
            {
                return;
            }

            var started = _laterCalls.BeginDisplayName(signIn, xboxPlayer.DisplayName);

            if (started.Failed)
            {
                WarnDisplayNameNotSet(started);
                ReportDisplayName(started, TimeSpan.Zero);
                return;
            }

            _laterStep = LaterStep.PublishingGamertag;
            _laterStepStarted = now;
        }

        /// <summary>
        /// Ends a later PlayFab sign-in at a sign-out, a suspend, a change of the XBOX user or the end of the game.
        /// The PlayFab adapter's sign-out ends a PlayFab sign-in that runs, so no half-made sign-in stays:
        /// its PlayFab call goes on, its answer is dropped, and its line says canceled.
        /// A change of the display name that runs only lets go of its answer.
        /// </summary>
        private void StopLaterSignIn()
        {
            var signInRan = _laterStep == LaterStep.SigningInToPlayFab;
            _laterCalls.Release();
            _laterStep = LaterStep.None;

            if (signInRan)
            {
                _ = SignOutOfPlayFab();
                Report(AccountStep.PlayFabSignIn, PlatformResult.Canceled(), _now - _laterStepStarted);
                _lastOnlineFailure = PlatformStatus.Canceled;
            }
        }
    }
}
