// The checks that each sign-in command makes before it starts a PlayFab call.

using NetRumble.Adapters.PlayFab.Runtime;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    public sealed partial class PlayerSignIn
    {
        // Success when the settings turn on Xbox sign-in and the build has the SDK's Xbox sign-in,
        // and FeatureUnavailable otherwise. Create and IsXboxSignInAvailable both use this rule.
        private static KitResult CheckXboxSignIn(KitConfiguration configuration) =>
            configuration.IsEnabled(KitFeatures.XboxSignIn)
                ? SignInCalls.CheckXboxSignInBuilt()
                : KitResult.Failure(KitErrorCode.FeatureUnavailable);

        [HotPath]
        private static KitResult CheckDisplayName(string displayName)
        {
            if (displayName is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (displayName.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            for (int index = 0; index < displayName.Length; index++)
            {
                char character = displayName[index];
                if (character < FirstDisplayNameCharacter || character > LastDisplayNameCharacter)
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        [HotPath]
        private static bool IsDefined(AccountCreation accountCreation) =>
            accountCreation == AccountCreation.ExistingAccountOnly
                || accountCreation == AccountCreation.CreateWhenMissing;

        [HotPath]
        private KitResult CheckCanSignIn()
        {
            SignInState state = _state.Current;
            if (state == SignInState.ShuttingDown || state == SignInState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            return state == SignInState.SignedOut ? KitResult.Success : KitResult.Failure(KitErrorCode.InvalidState);
        }

        // The Xbox user of the session, for PartyOwner.AddXboxPlayer.
        // It reads the user from the game's identity again, and it fails when no player is
        // signed in with an Xbox user, or when the identity gives no user or another user now.
        // So the Party owner never runs the privacy checks for another user than the player of the session's entity.
        [HotPath]
        internal KitResult GetSignedInXboxUser(out XUserHandle xboxUser)
        {
            xboxUser = null;
            if (_state.Current != SignInState.SignedIn || _method != SignInMethod.XboxUser)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            XUserHandle user = _identity.XboxUser;
            KitResult same = CheckSameXboxUser(user);
            if (same.Failed)
            {
                return same;
            }

            xboxUser = user;
            return KitResult.Success;
        }

        // A refresh and the Party owner need the Xbox user who signed in,
        // because PlayFab replaces the token of the same entity, and Party authenticates that entity.
        [HotPath]
        private KitResult CheckSameXboxUser(XUserHandle user)
        {
            if (user is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            KitResult read = SignInCalls.GetXboxUserId(user, out XboxUserId xboxUserId);
            if (read.Failed)
            {
                return read;
            }

            if (xboxUserId != _xboxUserId)
            {
                _log.Write(LogLevel.Warning, XboxUserChangedMessage);
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            return KitResult.Success;
        }
    }
}
