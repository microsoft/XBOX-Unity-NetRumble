// Each sign-in operation: its start, its PlayFab call, and the answer of that call.

using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    public sealed partial class PlayerSignIn
    {
        // Checks for room before the SDK call, because the SDK cannot cancel a call that started:
        // each call keeps its place in its queue until it ends.
        [HotPath]
        private KitResult StartOperation(int runningCalls, out OperationHandle operation, out MonotonicTime deadline)
        {
            operation = default;
            deadline = _clock.Now + _operationTimeout;
            if (runningCalls >= _taskCapacity)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            return _operations.Start(deadline, out operation);
        }

        // Keeps the task of a PlayFab call until it ends, so the runtime waits for it at shutdown.
        // StartOperation checked the room before the call, so Add fails only for a bug.
        [HotPath]
        private KitResult KeepTask<TResult>(
            SdkTaskQueue<TResult> queue,
            KitResult called,
            Task<TResult> task,
            ref OperationHandle operation)
            where TResult : class
        {
            KitResult kept = called.Succeeded ? queue.Add(task, operation) : called;
            if (kept.Failed)
            {
                if (called.Succeeded)
                {
                    _log.Write(LogLevel.Error, TaskNotKeptMessage, in kept);
                }

                EndFailedCommand(ref operation, kept);
            }

            return kept;
        }

        // Starts the PlayFab call of a refresh, with the Xbox user who signed in.
        [HotPath]
        private KitResult CallRefresh(XUserHandle user, out Task<PF.PFResult> task)
            => SignInCalls.RefreshWithXboxUser(_entity, user, _accountCreation, out task);

        // A command that fails after its operation started gives the game no handle, so the operation ends here.
        [HotPath]
        private void EndFailedCommand(ref OperationHandle operation, KitResult failure)
        {
            _ = _operations.Complete(operation, failure);
            _ = operation.Release();
            operation = default;
        }

        [HotPath]
        private void BeginSignIn(OperationHandle operation, MonotonicTime deadline, SignInMethod method)
        {
            _signInOperation = operation;
            _signInDeadline = deadline;
            _method = method;
            MoveTo(SignInState.SigningIn);
        }

        // Each answer of a sign-in reaches this method once. Only the running sign-in may keep its entity.
        // Every other answer belongs to a sign-in that ended early or to an earlier one,
        // so its entity reaches nobody, and it is closed here.
        [HotPath]
        private void OnSignInEnded(OperationHandle operation, PF.PFResult<PF.PFPlayerEntity> result, KitResult failure)
        {
            PF.PFPlayerEntity entity = null;
            EntityId entityId = default;
            KitResult outcome = failure;
            if (outcome.Succeeded)
            {
                outcome = SignInCalls.ReadSignIn(result, out entity);
            }

            if (outcome.Succeeded)
            {
                outcome = SignInCalls.GetEntityId(entity, out entityId);
                if (outcome.Failed)
                {
                    _log.Write(LogLevel.Warning, EntityIdUnreadableMessage, in outcome);
                }
            }

            bool running = _state.Current == SignInState.SigningIn && operation == _signInOperation;
            KitResult completed = _operations.Complete(operation, outcome);
            if (running && completed.Succeeded && outcome.Succeeded)
            {
                AcceptSignIn(entity, entityId);
                return;
            }

            CloseEntity(entity);
            if (!running)
            {
                _log.Write(LogLevel.Info, LateAnswerMessage);
                return;
            }

            if (completed.Succeeded)
            {
                _log.Write(LogLevel.Warning, SignInFailedMessage, in outcome);
            }
            else
            {
                _log.Write(LogLevel.Info, SignInEndedEarlyMessage);
            }

            ClearSignIn();
            MoveTo(SignInState.SignedOut);
        }

        [HotPath]
        private void AcceptSignIn(PF.PFPlayerEntity entity, EntityId entityId)
        {
            _entity = entity;
            _entityId = entityId;
            _signInOperation = default;
            MoveTo(SignInState.SignedIn);
            if (_method == SignInMethod.XboxUser)
            {
                KitResult sandboxRead = SignInCalls.GetSandboxId(out string sandboxId);
                if (sandboxRead.Failed)
                {
                    _log.Write(LogLevel.Warning, SandboxUnreadableMessage, in sandboxRead);
                }

                _lookup.Begin(entity, sandboxId, sandboxRead);
            }

            _log.Write(LogLevel.Info, SignedInMessage);
        }

        // The entity stays signed in after a failed refresh, so only the outcome is logged.
        [HotPath]
        private void OnRefreshEnded(OperationHandle operation, PF.PFResult result, KitResult failure)
        {
            KitResult outcome = failure.Failed ? failure : SignInCalls.ReadOutcome(result);
            bool running = operation == _refreshOperation;
            KitResult completed = _operations.Complete(operation, outcome);
            if (!running)
            {
                return;
            }

            _refreshOperation = default;
            if (completed.Failed)
            {
                return;
            }

            if (outcome.Succeeded)
            {
                _log.Write(LogLevel.Info, RefreshedMessage);
            }
            else
            {
                _log.Write(LogLevel.Warning, RefreshFailedMessage, in outcome);
            }
        }

        // The player stays signed in after a failed change of the display name,
        // so only the outcome is logged, never the name. The answer of a change that
        // ended early finds no live operation, so it changes nothing that the game sees.
        [HotPath]
        private void OnDisplayNameEnded(
            OperationHandle operation,
            PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse> result,
            KitResult failure)
        {
            KitResult outcome = failure.Failed ? failure : SignInCalls.ReadOutcome(result);
            bool running = operation == _displayNameOperation;
            KitResult completed = _operations.Complete(operation, outcome);
            if (!running)
            {
                return;
            }

            _displayNameOperation = default;
            if (completed.Failed)
            {
                return;
            }

            if (outcome.Succeeded)
            {
                _log.Write(LogLevel.Info, DisplayNameSetMessage);
            }
            else
            {
                _log.Write(LogLevel.Warning, DisplayNameFailedMessage, in outcome);
            }
        }

        // The game canceled the sign-in, or its deadline passed: the operation has ended. The PlayFab call goes on,
        // because the SDK cannot cancel it. OnSignInEnded drops its answer. A released handle reads Invalid,
        // so the table tells whether the sign-in runs: a cancel and a release in the same frame end it in the next
        // pump, and a release without a cancel leaves it running until PlayFab answers or the deadline passes.
        [HotPath]
        private void CheckSignInEnded(MonotonicTime now)
        {
            if (_state.Current != SignInState.SigningIn)
            {
                return;
            }

            if (now < _signInDeadline && _operations.IsRunning(_signInOperation))
            {
                return;
            }

            _log.Write(LogLevel.Info, SignInEndedEarlyMessage);
            ClearSignIn();
            MoveTo(SignInState.SignedOut);
        }

        // A refresh that the game canceled, or whose deadline passed, has ended, so the next refresh can start.
        // As for the sign-in, the table tells whether a refresh with a released handle runs.
        [HotPath]
        private void CheckRefreshEnded(MonotonicTime now)
        {
            if (_refreshOperation == default)
            {
                return;
            }

            if (now >= _refreshDeadline || !_operations.IsRunning(_refreshOperation))
            {
                _refreshOperation = default;
            }
        }

        // A change of the display name that the game canceled, or whose deadline passed, has ended,
        // so the next change can start. Its PlayFab call goes on, so PlayFab can still change the name.
        // As for the sign-in, the table tells whether a change with a released handle runs.
        [HotPath]
        private void CheckDisplayNameEnded(MonotonicTime now)
        {
            if (_displayNameOperation == default)
            {
                return;
            }

            if (now >= _displayNameDeadline || !_operations.IsRunning(_displayNameOperation))
            {
                _displayNameOperation = default;
            }
        }
    }
}
