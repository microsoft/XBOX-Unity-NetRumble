// The end of each operation, and the close of the session and its PlayFab entity.

using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    public sealed partial class PlayerSignIn
    {
        // Ends an operation that the sign-in still runs. It has no effect when the operation has ended already.
        [HotPath]
        private void EndOperation(ref OperationHandle operation, KitResult result)
        {
            if (operation == default)
            {
                return;
            }

            _ = _operations.Complete(operation, result);
            operation = default;
        }

        // Ends the session of the signed-in player: the Xbox ID checks stop, and the entity closes.
        [HotPath]
        private void EndSession()
        {
            _lookup.End();
            CloseEntity(_entity);
            _entity = null;
            _entityId = default;
        }

        [HotPath]
        private void CloseEntity(PF.PFPlayerEntity entity)
        {
            KitResult closed = SignInCalls.CloseEntity(entity);
            if (closed.Failed)
            {
                _log.Write(LogLevel.Warning, EntityNotClosedMessage, in closed);
            }
        }

        // A sign-in answer that the queue drops after the forced shutdown reaches no operation and no session.
        // Only its entity matters, and it closes here. This is shutdown work, outside the hot paths.
        private void CloseLateEntity(PF.PFResult<PF.PFPlayerEntity> result)
        {
            if (SignInCalls.ReadSignIn(result, out PF.PFPlayerEntity entity).Succeeded)
            {
                CloseEntity(entity);
            }
        }

        [HotPath]
        private void ClearSignIn()
        {
            _signInOperation = default;
            _refreshOperation = default;
            _displayNameOperation = default;
            _method = SignInMethod.None;
            _identity = null;
            _xboxUserId = default;
            _accountCreation = default;
        }

        // The first step of the shutdown: the running operations end with ShutDown, and the entity closes.
        private void CloseSession(SignInState state)
        {
            _operations.Close();
            if (state == SignInState.SignedIn)
            {
                EndSession();
            }

            ClearSignIn();
            MoveTo(SignInState.ShuttingDown);
        }

        [HotPath]
        private bool HasCalls() => _signIns.Count > 0
            || _refreshes.Count > 0
            || _displayNames.Count > 0
            || _lookup.CallCount > 0;

        // The shutdown ends when every PlayFab call of the sign-in has ended,
        // and the pump has closed each entity that they made.
        [HotPath]
        private void FinishShutdownWhenIdle()
        {
            if (!HasCalls())
            {
                MoveTo(SignInState.ShutDown);
            }
        }

        [HotPath]
        private void MoveTo(SignInState next)
        {
            KitResult moved = _state.MoveTo(next);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }
    }
}
