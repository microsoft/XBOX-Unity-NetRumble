// The sign-in commands: sign in with an Xbox user, refresh, set the display name, and sign out.

using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    public sealed partial class PlayerSignIn
    {
        /// <summary>
        /// Signs the player in to PlayFab with the Xbox user that the game's identity gives.
        /// </summary>
        /// <param name="identity">The game's identity.
        /// Its <see cref="IXboxIdentity.XboxUser"/> gives the signed-in Xbox user.</param>
        /// <param name="accountCreation">
        /// Whether PlayFab may create an account when the Xbox user has none in the title.
        /// Decide it with the user's age group: <see cref="AccountCreation"/> tells why.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the sign-in started. <see cref="KitErrorCode.InvalidArgument"/> for a null identity,
        /// or for an account creation that <see cref="AccountCreation"/> does not name.
        /// <see cref="KitErrorCode.InvalidState"/> when a sign-in runs or a player is signed in. The same code
        /// with a retry hint when the identity has no Xbox user. <see cref="KitErrorCode.FeatureUnavailable"/>
        /// when <see cref="KitFeatures.XboxSignIn"/> is off, or when the build has "Build for GDK" off.
        /// <see cref="KitErrorCode.PoolFull"/> when too many handles are not released, or too many earlier
        /// PlayFab calls still run. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// <see cref="KitErrorCode.SdkError"/> when Unity's GDK package or the SDK failed, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The operation succeeds when PlayFab has signed the player in. Then <see cref="State"/> is
        /// <see cref="SignInState.SignedIn"/>, and <see cref="Entity"/> gives the player's entity.
        /// When the Xbox user has no PlayFab account in the title, PlayFab creates one with
        /// <see cref="AccountCreation.CreateWhenMissing"/>. With <see cref="AccountCreation.ExistingAccountOnly"/>,
        /// PlayFab creates none, and the operation ends with <see cref="KitErrorCode.NotFound"/>
        /// and the HRESULT of PlayFab. A retry does not help then. Another failure from PlayFab
        /// ends the operation with <see cref="KitErrorCode.SdkError"/> and the HRESULT of PlayFab.
        /// It says that a retry may help, because the PlayFab adapter cannot tell from each HRESULT whether it does.
        /// </para>
        /// <para>
        /// A cancel or the deadline ends the operation at once, and the state goes back to
        /// <see cref="SignInState.SignedOut"/> in the next pump. The PlayFab call goes on, because the SDK cannot
        /// cancel it. The PlayFab adapter drops its answer, and it closes the entity of that answer. Keep the Xbox user
        /// of the identity while <see cref="IsXboxUserInUse"/> is true: until then, the call can still use the user.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult SignInWithXboxUser(
            IXboxIdentity identity,
            AccountCreation accountCreation,
            out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckCanSignIn();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (identity is null || !IsDefined(accountCreation))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_xboxSignIn.Failed)
            {
                _log.Write(LogLevel.Warning, XboxSignInUnavailableMessage);
                return _xboxSignIn;
            }

            XUserHandle user = identity.XboxUser;
            if (user is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            KitResult read = SignInCalls.GetXboxUserId(user, out XboxUserId xboxUserId);
            if (read.Failed)
            {
                return read;
            }

            KitResult started = StartOperation(_signIns.Count, out operation, out MonotonicTime deadline);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = SignInCalls.SignInWithXboxUser(
                _services.ServiceConfig,
                user,
                accountCreation,
                out Task<PF.PFResult<PF.PFPlayerEntity>> task);
            KitResult kept = KeepTask(_signIns, called, task, ref operation);
            if (kept.Failed)
            {
                return kept;
            }

            BeginSignIn(operation, deadline, SignInMethod.XboxUser);
            _identity = identity;
            _xboxUserId = xboxUserId;
            _accountCreation = accountCreation;
            return KitResult.Success;
        }

        /// <summary>
        /// Signs the signed-in player in again, so that PlayFab gives the player's entity a new entity token.
        /// </summary>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the refresh started. <see cref="KitErrorCode.InvalidState"/> when no player is signed in,
        /// when a refresh runs already, or when the identity gives another Xbox user.
        /// The same code with a retry hint when the identity has no Xbox user now.
        /// <see cref="KitErrorCode.PoolFull"/> when too many handles are not released, or too many earlier
        /// PlayFab calls still run. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// <see cref="KitErrorCode.SdkError"/> when Unity's GDK package or the SDK failed, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The SDK refreshes the entity token by itself before it expires. When it cannot, PlayFab calls with
        /// the entity fail, for example with the HRESULT of an expired entity token. Then call this method.
        /// It signs the player in again the same way: with the Xbox user that the identity gives now, which must
        /// be the same user, and the <see cref="AccountCreation"/> of the sign-in. The
        /// entity stays the same object, and PlayFab replaces its token in place, so the features that use it go on.
        /// </para>
        /// <para>
        /// The PlayFab adapter does not listen to the SDK's token events. Their handlers are instance methods, and
        /// IL2CPP cannot call such a method from native code. One refresh runs at a time. A cancel or the deadline ends
        /// the operation at once, and the PlayFab call goes on. The entity stays signed in, also when the refresh
        /// fails.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult Refresh(out OperationHandle operation)
        {
            operation = default;
            SignInState state = _state.Current;
            if (state == SignInState.ShuttingDown || state == SignInState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state != SignInState.SignedIn || _refreshOperation != default)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            XUserHandle user = null;
            if (_method == SignInMethod.XboxUser)
            {
                user = _identity.XboxUser;
                KitResult same = CheckSameXboxUser(user);
                if (same.Failed)
                {
                    return same;
                }
            }

            KitResult started = StartOperation(_refreshes.Count, out operation, out MonotonicTime deadline);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = CallRefresh(user, out Task<PF.PFResult> task);
            KitResult kept = KeepTask(_refreshes, called, task, ref operation);
            if (kept.Failed)
            {
                return kept;
            }

            _refreshOperation = operation;
            _refreshDeadline = deadline;
            return KitResult.Success;
        }

        /// <summary>
        /// Changes the display name of the signed-in player's title player account: the name that other players see,
        /// for example the player's gamertag.
        /// </summary>
        /// <param name="displayName">
        /// The display name: 1 or more printable ASCII characters, spaces included. The PlayFab adapter gives it to
        /// PlayFab, keeps no copy and never logs it.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the change started. <see cref="KitErrorCode.InvalidArgument"/> for a null display name.
        /// <see cref="KitErrorCode.InvalidText"/> for an empty display name, or for a display name with a character
        /// that is not printable ASCII. <see cref="KitErrorCode.InvalidState"/> when no player is signed in,
        /// or when a change of the display name runs already. The same code with a retry hint while the PlayFab
        /// call of an earlier change that ended early still runs. <see cref="KitErrorCode.PoolFull"/> when too
        /// many handles are not released. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// <see cref="KitErrorCode.SdkError"/> when the SDK failed, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// PlayFab gives this name with the player's rows in its lists of players, such as leaderboards.
        /// Without it, those rows have no name, and a game must never show another player's entity ID instead.
        /// In a game with Xbox sign-in, use the player's gamertag. Change the name once after each sign-in.
        /// A game treats this change as best effort: a failure does not end the sign-in.
        /// </para>
        /// <para>
        /// The operation succeeds when PlayFab has changed the name. PlayFab can refuse a name,
        /// for example a name that another player of the title has, or a profane name.
        /// Then the operation ends with <see cref="KitErrorCode.SdkError"/> and the HRESULT of PlayFab.
        /// It says that a retry may help, because the PlayFab adapter cannot tell from each HRESULT whether it does.
        /// </para>
        /// <para>
        /// One change runs at a time. A cancel, the deadline or <see cref="SignOut"/> ends the operation at once.
        /// The PlayFab call goes on, because the SDK cannot cancel it. So PlayFab can still change the
        /// name after the operation has ended. A new change starts only after that call has ended,
        /// so the name of the last change that the game started is the name that PlayFab keeps.
        /// </para>
        /// <para>
        /// The PlayFab adapter accepts only printable ASCII.
        /// A classic Xbox gamertag holds only ASCII letters, digits, commas and spaces.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult SetDisplayName(string displayName, out OperationHandle operation)
        {
            operation = default;
            SignInState state = _state.Current;
            if (state == SignInState.ShuttingDown || state == SignInState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state != SignInState.SignedIn || _displayNameOperation != default)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            // A change that ended early still has its PlayFab call.
            // A new call could end before it, and PlayFab would then keep the older name.
            if (_displayNames.Count > 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            KitResult valid = CheckDisplayName(displayName);
            if (valid.Failed)
            {
                return valid;
            }

            KitResult started = StartOperation(_displayNames.Count, out operation, out MonotonicTime deadline);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = SignInCalls.SetDisplayName(
                _entity,
                displayName,
                out Task<PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse>> task);
            KitResult kept = KeepTask(_displayNames, called, task, ref operation);
            if (kept.Failed)
            {
                return kept;
            }

            _displayNameOperation = operation;
            _displayNameDeadline = deadline;
            return KitResult.Success;
        }

        /// <summary>
        /// Signs the player out of PlayFab, or stops a sign-in that runs.
        /// </summary>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidState"/> when no player is signed in and no sign-in runs.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The sign-out ends at once: PlayFab has no sign-out call. The PlayFab adapter closes the player's entity,
        /// ends the session of <see cref="XboxIdOwnerLookup"/>, and the state becomes
        /// <see cref="SignInState.SignedOut"/>. A sign-in, a refresh or a change of the display name that runs ends
        /// with
        /// <see cref="KitErrorCode.Canceled"/>. Its PlayFab call goes on, and its answer is dropped.
        /// </para>
        /// <para>
        /// Stop using the entity first. For example, remove the player from Party with
        /// <c>PartyOwner.RemoveLocalPlayer</c>, and wait until that operation has ended.
        /// After the sign-out, remove the Xbox user of the identity only when <see cref="IsXboxUserInUse"/> is false.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult SignOut()
        {
            SignInState state = _state.Current;
            if (state == SignInState.ShuttingDown || state == SignInState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state == SignInState.SignedOut)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitResult canceled = KitResult.Failure(KitErrorCode.Canceled);
            EndOperation(ref _signInOperation, canceled);
            EndOperation(ref _refreshOperation, canceled);
            EndOperation(ref _displayNameOperation, canceled);
            if (state == SignInState.SignedIn)
            {
                EndSession();
            }

            ClearSignIn();
            MoveTo(SignInState.SignedOut);
            _log.Write(LogLevel.Info, SignedOutMessage);
            return KitResult.Success;
        }
    }
}
