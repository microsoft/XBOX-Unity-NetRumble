using System;
using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    // The check of other players' Xbox ID claims. It asks PlayFab which title player account owns an XUID,
    // with the signed-in player's entity, through the SDK's AccountManagementGetTitlePlayersFromXboxLiveIDsAsync,
    // as Godot NetRumble does (6db9e8e: scripts/services/profile_service.gd, lines 194-230). Godot passes no sandbox,
    // but the native request needs the sandbox of the players' Xbox tokens, so the lookup passes the sandbox of the PC.
    // The PlayerSignIn owns it. It begins a session at each Xbox sign-in, and it ends the session at sign-out
    // and at shutdown.
    // In its pump step, it gives the lookup the answers of its PlayFab calls, before the Party owner reads them.
    // The runtime reads each ended call once a frame, outside the hot paths, because the allocation gate
    // cannot check that read. One lookup runs at a time (IXboxIdOwnerLookup). PlayFab cannot cancel a call,
    // so a released lookup's call goes on: its operation ends at once, and its answer is dropped when it comes.
    // Each failure denies: the answer is a failure, and the owner is empty. Use it on the main thread only.
    internal sealed class PlayFabXboxIdOwnerLookup :
        IXboxIdOwnerLookup,
        ISdkTaskReceiver<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>>
    {
        private const string TaskNotKeptMessage =
            "The PlayFab adapter could not keep the task of an Xbox ID check. This is a bug.";

        // The Party owner drops a lookup that takes too long,
        // so the operations of the lookup have no deadline of their own.
        private static readonly MonotonicTime NoDeadline = MonotonicTime.FromElapsed(TimeSpan.MaxValue);

        private readonly KitLog _log;
        private readonly SdkTaskQueue<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>> _calls;
        private readonly int _callCapacity;

        // One operation for each lookup, so that the answer of a
        // released lookup finds no live operation and is dropped.
        private readonly OperationTable _lookups;

        // The request reads an array of exactly the XUIDs, so one array is reused.
        private readonly string[] _xboxLiveIds = new string[1];

        private PF.PFEntity _entity;
        private string _sandboxId;
        private KitResult _sandboxRead = KitResult.Failure(KitErrorCode.InvalidState);
        private LookupState _state;
        private OperationHandle _lookup;
        private string _xboxUserIdText;
        private KitResult _answer;
        private EntityId _owner;

        // calls: the queue of the PlayFab calls, with room for callCapacity calls.
        // The lookup allocates its table here, at setup.
        internal PlayFabXboxIdOwnerLookup(
            KitLog log,
            SdkTaskQueue<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>> calls,
            int callCapacity)
        {
            _log = log;
            _calls = calls;
            _callCapacity = callCapacity;
            _lookups = new OperationTable(callCapacity);
        }

        public bool IsFinished
        {
            [HotPath]
            get => _state == LookupState.Finished;
        }

        // The number of PlayFab calls that have not ended, or whose answers the lookup has not taken yet.
        internal int CallCount
        {
            [HotPath]
            get => _calls.Count;
        }

        [HotPath]
        public KitResult Start(XboxUserId xboxUserId)
        {
            if (_entity is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            if (_state != LookupState.Idle)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            if (xboxUserId.IsEmpty)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_sandboxRead.Failed)
            {
                return _sandboxRead;
            }

            // Calls of released lookups can still run. Each one keeps its place until it ends.
            if (_calls.Count >= _callCapacity)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            KitResult started = _lookups.Start(NoDeadline, out OperationHandle lookup);
            if (started.Failed)
            {
                return started;
            }

            // The SDK takes the XUIDs as text, so CopyToString makes a
            // string for each XUID that the lookup checks, as its name says.
            string xboxUserIdText = xboxUserId.CopyToString();
            _xboxLiveIds[0] = xboxUserIdText;
            KitResult called = SignInCalls.GetTitlePlayersFromXboxLiveIds(
                _entity,
                _sandboxId,
                _xboxLiveIds,
                out Task<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>> call);
            _xboxLiveIds[0] = null;
            if (called.Failed)
            {
                Drop(lookup);
                return called;
            }

            KitResult kept = _calls.Add(call, lookup);
            if (kept.Failed)
            {
                _log.Write(LogLevel.Error, TaskNotKeptMessage, in kept);
                Drop(lookup);
                return kept;
            }

            _lookup = lookup;
            _xboxUserIdText = xboxUserIdText;
            _state = LookupState.Running;
            return KitResult.Success;
        }

        [HotPath]
        public KitResult ReadOwner(out EntityId owner)
        {
            if (_state != LookupState.Finished)
            {
                owner = default;
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            owner = _owner;
            return _answer;
        }

        [HotPath]
        public void Release()
        {
            if (_state != LookupState.Idle)
            {
                Drop(_lookup);
            }

            _lookup = default;
            _xboxUserIdText = null;
            _answer = KitResult.Success;
            _owner = default;
            _state = LookupState.Idle;
        }

        // Takes the answer of the running lookup.
        // An answer of a released lookup finds no live operation, and it is dropped.
        [HotPath]
        public void OnSdkTaskEnded(
            OperationHandle operation,
            PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse> result,
            KitResult failure)
        {
            if (_lookups.Complete(operation, KitResult.Success).Failed || _state != LookupState.Running)
            {
                return;
            }

            if (failure.Failed)
            {
                _owner = default;
                _answer = failure;
            }
            else
            {
                _answer = SignInCalls.ReadOwner(result, _xboxUserIdText, out _owner);
            }

            _state = LookupState.Finished;
        }

        // Begins the session of a signed-in Xbox player. sandboxRead: the outcome of the read of the sandbox ID.
        [HotPath]
        internal void Begin(PF.PFEntity entity, string sandboxId, KitResult sandboxRead)
        {
            End();
            _entity = entity;
            _sandboxId = sandboxId;
            _sandboxRead = sandboxRead;
        }

        // Ends the session: the running lookup is dropped, and Start fails until the next session.
        [HotPath]
        internal void End()
        {
            Release();
            _entity = null;
            _sandboxId = null;
            _sandboxRead = KitResult.Failure(KitErrorCode.InvalidState);
        }

        [HotPath]
        internal KitResult ReadSandboxId(out string sandboxId)
        {
            sandboxId = _sandboxId;
            return _sandboxRead;
        }

        // Gives the answers of the ended PlayFab calls to the lookup. The PlayerSignIn calls it in its pump step.
        [HotPath]
        internal void TakeAnswers() => _calls.DeliverEnded(this);

        // Drops the answers that the lookup has not taken, when the shutdown runs out of time.
        internal void Abandon()
        {
            End();
            _calls.Abandon();
        }

        // Ends the operation of a lookup and frees its place.
        // Its call, if any, goes on, and its answer finds no live operation.
        [HotPath]
        private static void Drop(OperationHandle lookup)
        {
            _ = lookup.Cancel();
            _ = lookup.Release();
        }

        private enum LookupState
        {
            Idle = 0,
            Running = 1,
            Finished = 2,
        }
    }
}
