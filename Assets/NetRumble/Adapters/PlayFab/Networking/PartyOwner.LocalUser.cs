// The checks of each call, the local Party user, and the start of Party.

using System;
using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyOwner
    {
        private static StateMachine<PartyOwnerState> CreateStateMachine() =>
            new StateMachine<PartyOwnerState>(
                PartyOwnerState.NoLocalPlayer,
                new StateTransition<PartyOwnerState>(PartyOwnerState.NoLocalPlayer, PartyOwnerState.AddingLocalPlayer),
                new StateTransition<PartyOwnerState>(
                    PartyOwnerState.AddingLocalPlayer,
                    PartyOwnerState.LocalPlayerReady),
                new StateTransition<PartyOwnerState>(
                    PartyOwnerState.AddingLocalPlayer,
                    PartyOwnerState.RemovingLocalPlayer),
                new StateTransition<PartyOwnerState>(
                    PartyOwnerState.LocalPlayerReady,
                    PartyOwnerState.RemovingLocalPlayer),
                new StateTransition<PartyOwnerState>(
                    PartyOwnerState.RemovingLocalPlayer,
                    PartyOwnerState.NoLocalPlayer),
                new StateTransition<PartyOwnerState>(PartyOwnerState.NoLocalPlayer, PartyOwnerState.ShuttingDown),
                new StateTransition<PartyOwnerState>(PartyOwnerState.AddingLocalPlayer, PartyOwnerState.ShuttingDown),
                new StateTransition<PartyOwnerState>(PartyOwnerState.LocalPlayerReady, PartyOwnerState.ShuttingDown),
                new StateTransition<PartyOwnerState>(PartyOwnerState.RemovingLocalPlayer, PartyOwnerState.ShuttingDown),
                new StateTransition<PartyOwnerState>(PartyOwnerState.ShuttingDown, PartyOwnerState.ShutDown));

        private static KitResult FromStateChange(PARTY_STATE_CHANGE_RESULT result, uint errorDetail) =>
            PartyStateChangeResults.ToFailure(result, errorDetail);

        private KitResult CheckCanAddPlayer()
        {
            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            // A restart of the multiplayer services keeps Party stopped until it ends.
            if (_restartHold)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            return state == PartyOwnerState.NoLocalPlayer
                ? KitResult.Success
                : KitResult.Failure(KitErrorCode.InvalidState);
        }

        // A slot for a reader of Party's state changes takes one reader, and only before the shutdown.
        private KitResult CheckCanAttach(IPartyStateChangeHandler handler, IPartyStateChangeHandler current)
        {
            if (handler is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            return current is null ? KitResult.Success : KitResult.Failure(KitErrorCode.AlreadyExists);
        }

        // Success while the owner adds the local player or has it, so the session has chat rules and remote players.
        [HotPath]
        private KitResult CheckHasSession()
        {
            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            return IsAddingOrReady() ? KitResult.Success : KitResult.Failure(KitErrorCode.InvalidState);
        }

        // The GDK asks a game to wait for the networking stack before it initializes Party (Party.h,
        // PartyManager::Initialize), also after a resume. Both adds come here,
        // so each add asks the connectivity gate once, before it starts an operation or initializes Party.
        // The gate fails open: it refuses only when the platform's hint is sure that the device is offline.
        private KitResult AddLocalPlayer(PF.PFEntity entity, IChatPolicy policy, out OperationHandle operation)
        {
            operation = default;
            KitResult online = _connectivity.CheckOnlinePlay();
            if (online.Failed)
            {
                return online;
            }

            MonotonicTime deadline = _clock.Now + _settings.OperationTimeout;
            KitResult started = _operations.Start(deadline, out operation);
            if (started.Failed)
            {
                return started;
            }

            KitResult created = CreateLocalUser(entity);
            if (created.Failed)
            {
                _operations.Complete(operation, created);
                operation.Release();
                operation = default;
                return created;
            }

            _entity = entity;
            _policy = policy;
            _addOperation = operation;
            _stepDeadline = deadline;
            MoveTo(PartyOwnerState.AddingLocalPlayer);
            return KitResult.Success;
        }

        // Initializes Party with the entity's title (Party.h: the title must be the entity's title),
        // creates the local user, and starts to create its chat control.
        private KitResult CreateLocalUser(PF.PFEntity entity)
        {
            PF.PFResult<string> titleId = PartyCalls.GetTitleId(entity);
            if (titleId.Failed())
            {
                KitResult failure = KitResult.Failure(KitErrorCode.SdkError, titleId.HResult, false);
                _log.Write(LogLevel.Error, TitleIdFailedMessage, failure);
                return failure;
            }

            KitResult initialized = InitializeParty(titleId.Result);
            if (initialized.Failed)
            {
                return initialized;
            }

            uint error = PartyCalls.CreateLocalUser(_party, entity, out _localUser);
            if (error == PartyCalls.Success)
            {
                error = PartyCalls.GetLocalDevice(_party, out PARTY_DEVICE_HANDLE localDevice);
                if (error == PartyCalls.Success)
                {
                    error = PartyCalls.CreateChatControl(localDevice, _localUser);
                }
            }

            if (error != PartyCalls.Success)
            {
                KitResult failure = KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
                _log.Write(LogLevel.Error, LocalUserFailedMessage, failure);
                CleanUpParty();
                return failure;
            }

            return KitResult.Success;
        }

        private KitResult InitializeParty(string titleId)
        {
            uint error;
            try
            {
                error = PartyCalls.Initialize(titleId, out _party);
            }
            catch (Exception exception) when (exception is DllNotFoundException
                || exception is EntryPointNotFoundException)
            {
                // A player without the Party library fails here.
                // The SDK may look for the library by a name that the GDK does not ship.
                _party = null;
                _log.WriteException(LogLevel.Error, PartyLibraryFailedMessage, exception);
                return KitResult.Failure(KitErrorCode.SdkError, exception.HResult, false);
            }

            if (error != PartyCalls.Success)
            {
                _party = null;
                KitResult failure = KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
                _log.Write(LogLevel.Error, InitializeFailedMessage, failure);
                return failure;
            }

            return KitResult.Success;
        }
    }
}
