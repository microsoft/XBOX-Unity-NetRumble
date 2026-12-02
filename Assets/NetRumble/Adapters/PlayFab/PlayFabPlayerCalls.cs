// The PlayFab calls of a player, one at a time: the sign-in with the XBOX user and the change of the display name.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The PlayFab calls of a player, one at a time: the sign-in of the XBOX user that the identity bridge lends,
    /// and the change of the display name. The online account reads the calls of its later PlayFab
    /// sign-in through this seam, so a development run can give those calls a planted failure.
    /// </summary>
    /// <remarks>
    /// A call that the owner lets go with <see cref="Release"/> goes on in PlayFab,
    /// and its answer is dropped. The PlayFab adapter's time limit ends each call:
    /// the result then says <see cref="KitErrorCode.TimedOut"/>. Use it on the main thread only.
    /// </remarks>
    internal interface IPlayFabPlayerCalls
    {
        /// <summary>
        /// Starts the PlayFab sign-in of the XBOX user, with <paramref name="accountCreation"/>:
        /// whether PlayFab may make an account for a user who has none.
        /// A call that runs is let go first. Returns the PlayFab adapter's refusal when the call did not start.
        /// </summary>
        KitResult BeginSignIn(PlayerSignIn signIn, AccountCreation accountCreation);

        /// <summary>
        /// Starts the change of the display name. A call that runs is let go first.
        /// Returns the PlayFab adapter's refusal when the call did not start.
        /// </summary>
        KitResult BeginDisplayName(PlayerSignIn signIn, string displayName);

        /// <summary>
        /// Gives the result of the call once PlayFab has answered or the call has ended,
        /// and releases its handle. False while the call runs, and when no call runs.
        /// </summary>
        bool TryTakeResult(out KitResult result);

        /// <summary>
        /// Lets the running call go: its handle is released, and its answer is dropped. Does nothing when no call runs.
        /// </summary>
        void Release();
    }

    /// <summary>
    /// Runs the PlayFab calls of a player, one at a time: the sign-in of the XBOX user that the identity bridge lends,
    /// and the change of the display name.
    /// It owns the handle of the call's operation, and it releases that handle once.
    /// </summary>
    /// <remarks>
    /// The online account has one of these for the steps of a sign-in, and one for the later PlayFab
    /// sign-in of a player who signed in without PlayFab. So each one has its own operation,
    /// and neither can release the other's.
    /// </remarks>
    internal sealed class PlayFabPlayerCalls : IPlayFabPlayerCalls
    {
        private readonly PlayFabRuntimeHost _playFab;
        private OperationHandle _operation;

        /// <param name="playFab">The host of the PlayFab adapter, with the identity bridge of the XBOX user.</param>
        public PlayFabPlayerCalls(PlayFabRuntimeHost playFab)
            => _playFab = playFab ?? throw new ArgumentNullException(nameof(playFab));

        /// <inheritdoc />
        public KitResult BeginSignIn(PlayerSignIn signIn, AccountCreation accountCreation)
        {
            if (signIn is null)
            {
                throw new ArgumentNullException(nameof(signIn));
            }

            Release();
            var started = signIn.SignInWithXboxUser(_playFab.XboxIdentity, accountCreation, out var operation);
            Keep(started, operation);
            return started;
        }

        /// <inheritdoc />
        public KitResult BeginDisplayName(PlayerSignIn signIn, string displayName)
        {
            if (signIn is null)
            {
                throw new ArgumentNullException(nameof(signIn));
            }

            Release();
            var started = signIn.SetDisplayName(displayName, out var operation);
            Keep(started, operation);
            return started;
        }

        /// <inheritdoc />
        public bool TryTakeResult(out KitResult result)
        {
            if (_operation == default || !_operation.TryGetResult(out result))
            {
                result = default;
                return false;
            }

            Release();
            return true;
        }

        /// <inheritdoc />
        public void Release()
        {
            if (_operation == default)
            {
                return;
            }

            _ = _operation.Release();
            _operation = default;
        }

        private void Keep(KitResult started, OperationHandle operation)
        {
            if (started.Succeeded)
            {
                _operation = operation;
            }
        }
    }
}
