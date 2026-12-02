// The reactions to resumes and to Xbox user changes, and the announcements of each stage.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using UnityEngine;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class OnlineAccount
    {
        /// <summary>
        /// After a resume, checks once that the XBOX user of the signed-in player is still signed in.
        /// A user who left during the suspend takes the steps of a sign-out, as if the change event had come.
        /// </summary>
        private void CheckUserAfterResume()
        {
            if (!_checksUserAfterResume)
            {
                return;
            }

            _checksUserAfterResume = false;

            if (_player is null || !_xboxUsers.HoldsUserWhoLeft)
            {
                return;
            }

            Debug.Log(
                "NetRumble account: after the resume, the player's XBOX account is no longer signed in, "
                    + "so the account takes the steps of a sign-out.");
            ReactForPlayer(AccountChange.SignedOut);
        }

        /// <summary>
        /// Ends the attempt of the signed-in player, which loads the saves again after a suspend,
        /// when that player signs out: it cannot finish without the player.
        /// </summary>
        private void EndAttemptOfPlayerWhoLeft()
        {
            if (_attempt is null || _endedByChange is not null)
            {
                return;
            }

            StopStep();
            _endedByChange = PlatformResult.Fail(
                PlatformStatus.NotSignedIn,
                "The XBOX user signed out of the system while the saves loaded again.");
        }

        /// <summary>
        /// Takes the changes of the XBOX user that the GDK has reported since the last update, one at a time, in their
        /// order. Each change gets its steps and its event before the account takes the next one. So a handler of
        /// SigningOut finds the player still signed in and the saves still bound, also when SignedOut waits behind it.
        /// </summary>
        private void TakeXboxUserChanges()
        {
            // A handler of AccountChanged can shut the account down. Then the changes that are left are dropped.
            while (!_shutDown && _xboxUsers.TryTakeChange(out var change))
            {
                ReactTo(change);
            }
        }

        /// <summary>
        /// Reacts to one change of the XBOX user. For the signed-in player,
        /// every kind reaches the game. Without one, only a user who leaves matters:
        /// it ends an attempt that uses the user, and the account removes a user who has signed out.
        /// </summary>
        private void ReactTo(AccountChange change)
        {
            if (_player is not null)
            {
                ReactForPlayer(change);
                return;
            }

            var leaves = change == AccountChange.SigningOut || change == AccountChange.SignedOut;

            // The add has given this XBOX user to the attempt,
            // and the later steps use it, so the attempt cannot finish.
            if (leaves && _attempt is not null && _endedByChange is null && GoesOnWithXboxUser(_step))
            {
                StopStep();
                _endedByChange = PlatformResult.Fail(
                    PlatformStatus.NotSignedIn,
                    "The XBOX user signed out of the system during the sign-in.");
            }

            if (change == AccountChange.SignedOut)
            {
                _removesXboxUser = true;
            }
        }

        /// <summary>
        /// Reacts to one change of the signed-in player's XBOX account: it takes the account's steps,
        /// and then it raises <see cref="AccountChanged"/>, before the account takes the next change.
        /// </summary>
        private void ReactForPlayer(AccountChange change)
        {
            switch (change)
            {
                case AccountChange.SigningOut:
                    // The account is still signed in, and the saves stay
                    // bound to the player, so the game can still commit them.
                    break;

                case AccountChange.SignedOut:
                    // Nothing reads or writes the saves of a player who has signed out.
                    // An attempt that loads the saves again after a suspend ends with the player.
                    // The PlayFab sign-out follows the online exit, the PlayFab adapter lets go of the XBOX
                    // user only after the sign-out, and the account removes the user once it has.
                    EndAttemptOfPlayerWhoLeft();
                    StopLaterSignIn();
                    _saves.Release();
                    _player = null;
                    _removesXboxUser = true;
                    BeginPlayFabSignOut();
                    break;

                case AccountChange.SignedInAgain:
                    // The same player signed in again. The account keeps no answer that came with the old credentials.
                    break;

                case AccountChange.PrivilegesChanged:
                    // A privilege can come or go with the change,
                    // so the account checks the communications privilege again.
                    Report(AccountStep.Communications, CheckCommunications(), TimeSpan.Zero);
                    break;

                case AccountChange.GamertagChanged:
                    // The XBOX user has read the new gamertag,
                    // and the player shares its name, so there is no step to take.
                    break;
            }

            // Before the next change, so the handlers see the account as this change has left it. A handler that signs
            // the player out, or starts a sign-in, changes the state in which the account takes the next change.
            AccountChanged?.Invoke(change);
        }

        /// <summary>
        /// Removes the XBOX user who signed out, once the PlayFab adapter no longer uses it:
        /// no PlayFab call of the sign-in is left that can read its handle, and the online exit has ended.
        /// The PlayFab adapter tells the first once a frame, after its pump. Its check does not cover Party's local
        /// player or the game's XBOX services context, so the user also waits for the online exit, which removes the
        /// player from Party and closes that context. An exit that never ends keeps the user until the game ends.
        /// </summary>
        private void RemoveXboxUserWhenFree()
        {
            // Without a PlayFab sign-in in this session, no PlayFab call can read the handle.
            // The PlayFab sign-out of the player waits for the online exit,
            // so the user waits for it too, also after a sign-out at the exit's time limit.
            if (!_removesXboxUser
                || _endingOnlineSession
                || !_onlineExit.HasEnded
                || _playFab.SignIn is { IsXboxUserInUse: true })
            {
                return;
            }

            _removesXboxUser = false;
            _xboxUsers.RemoveUser();
            Report(AccountStep.XboxUserRemoval, PlatformResult.Ok(), TimeSpan.Zero);
        }

        private static void WarnDisplayNameNotSet(KitResult result)
            => Debug.LogWarning(DisplayNameNotSetMessage + KitCallText.Describe("PlayerSignIn.SetDisplayName", result));

        private void AnnounceStage()
        {
            if (_announcedStage == _stage)
            {
                return;
            }

            _announcedStage = _stage;
            StageChanged?.Invoke(_stage);
        }

        private void AnnouncePlayer()
        {
            if (ReferenceEquals(_announcedPlayer, _player))
            {
                return;
            }

            _announcedPlayer = _player;
            UserChanged?.Invoke(_player);
        }
    }
}
