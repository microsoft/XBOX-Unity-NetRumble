using System;
using System.Threading.Tasks;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // A fixed-size queue of the SDK's tasks, with the operation that each one belongs to.
    // The SDK's C# API returns a new Task for each asynchronous call. That Task is the SDK's garbage.
    // The PlayFab adapter never awaits such a Task and adds no continuation to it. It polls the Task in three steps:
    // 1. Add, on a hot path, keeps the Task in a free slot. A full queue refuses it with PoolFull and never grows.
    // 2. CollectEnded runs once a frame, before the pump, outside the hot paths. It reads the outcome
    //    of each Task that has ended, with SdkTaskOutcome, which says why that step is not a hot path.
    // 3. DeliverEnded, on a hot path in the owner's pump step, gives each outcome to the owner and frees its slot.
    // Until a Task has ended, the SDK's native callback for it can still run. So the queue never drops a Task
    // that runs, not even after Abandon: the runtime waits for each Task to end before its shutdown ends.
    // An owner whose results hold native handles abandons the queue with a cleanup. Then the queue frees
    // the slot of each result that it drops, and it gives the result to the cleanup in the same call,
    // also the result of a Task that ends later. A cleanup that throws does not stop the queue: the queue logs the
    // first exception and counts the others (ISdkTaskCleanup). The end of a Task does not prove that the SDK's
    // callback has returned: the SDK ends the Task first (see PlayFabServices). Use it on the main thread only.
    internal sealed class SdkTaskQueue<TResult> : ISdkTaskSource
        where TResult : class
    {
        private const string CleanupThrewMessage =
            "The cleanup of a dropped SDK task result threw an exception. This is a bug. "
                + "The PlayFab adapter went on, but a native handle of the result may stay open.";
        private const string CleanupThrewAgainMessage =
            "The cleanup of dropped SDK task results threw more exceptions. Their number:";

        private readonly Slot[] _slots;
        private readonly KitDiagnostics _diagnostics;
        private readonly FirstExceptionLog _cleanupThrows;
        private int _count;
        private int _endedCount;
        private bool _abandoned;
        private ISdkTaskCleanup<TResult> _cleanup;

        // capacity: from 1 up. SdkTaskCollector.CreateQueue checks it.
        // log: the log of the runtime, for the exceptions of a cleanup.
        internal SdkTaskQueue(int capacity, KitDiagnostics diagnostics, KitLog log)
        {
            _slots = new Slot[capacity];
            _diagnostics = diagnostics;
            _cleanupThrows = new FirstExceptionLog(log);
        }

        // The number of tasks in the queue: the ones that run,
        // and the ended ones that DeliverEnded has not given out yet.
        internal int Count
        {
            [HotPath]
            get => _count;
        }

        public bool HasWaitingTasks => _count > _endedCount;

        // Keeps a task until it ends. operation: the operation that the task belongs to, or the default handle.
        // After Abandon, it refuses the task with ShutDown.
        [HotPath]
        internal KitResult Add(Task<TResult> task, OperationHandle operation)
        {
            if (task == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_abandoned)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (_count == _slots.Length)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            for (int index = 0; index < _slots.Length; index++)
            {
                ref Slot slot = ref _slots[index];
                if (slot.State == SlotState.Free)
                {
                    slot.Task = task;
                    slot.Operation = operation;
                    slot.State = SlotState.Waiting;
                    _count++;
                    return KitResult.Success;
                }
            }

            return KitResult.Failure(KitErrorCode.InternalError);
        }

        public void CollectEnded()
        {
            if (_count == _endedCount)
            {
                return;
            }

            for (int index = 0; index < _slots.Length; index++)
            {
                ref Slot slot = ref _slots[index];
                if (slot.State != SlotState.Waiting || !slot.Task.IsCompleted)
                {
                    continue;
                }

                if (_abandoned)
                {
                    // The SDK's callback has run, and the outcome reaches nobody.
                    // Only a cleanup reads it, to close what the result holds.
                    TResult dropped = null;
                    if (_cleanup != null)
                    {
                        _ = SdkTaskOutcome.Read(slot.Task, _diagnostics, out dropped);
                    }

                    slot = default;
                    _count--;
                    CleanUp(dropped);
                    continue;
                }

                slot.Failure = SdkTaskOutcome.Read(slot.Task, _diagnostics, out slot.Result);
                slot.Task = null;
                slot.State = SlotState.Ended;
                _endedCount++;
            }

            if (_abandoned)
            {
                ReportRepeatedCleanupFailuresWhenEmpty();
            }
        }

        // Gives each collected outcome to the receiver, once, and frees its slot.
        // The receiver may add new tasks during the call.
        [HotPath]
        internal void DeliverEnded(ISdkTaskReceiver<TResult> receiver)
        {
            if (_endedCount == 0)
            {
                return;
            }

            for (int index = 0; index < _slots.Length; index++)
            {
                ref Slot slot = ref _slots[index];
                if (slot.State != SlotState.Ended)
                {
                    continue;
                }

                OperationHandle operation = slot.Operation;
                TResult result = slot.Result;
                KitResult failure = slot.Failure;
                slot = default;
                _count--;
                _endedCount--;
                receiver.OnSdkTaskEnded(operation, result, failure);
            }
        }

        // Stops the outcomes, when the owner's shutdown runs out of time. No outcome reaches the owner after this call.
        // It drops the outcomes that the owner has not taken, and it refuses new tasks. It keeps each task that still
        // runs, because the SDK's callback for it can still run: CollectEnded frees that slot when the task ends.
        internal void Abandon()
        {
            _abandoned = true;
            for (int index = 0; index < _slots.Length; index++)
            {
                ref Slot slot = ref _slots[index];
                if (slot.State == SlotState.Ended)
                {
                    TResult dropped = slot.Result;
                    slot = default;
                    _count--;
                    _endedCount--;
                    CleanUp(dropped);
                }
            }

            ReportRepeatedCleanupFailuresWhenEmpty();
        }

        // Abandon for results that hold native handles, such as PlayFab entities.
        // When the queue drops a result, now or when its task ends, it frees the slot,
        // and then it gives the result to the cleanup in the same call. The runtime begins the close
        // of PlayFab services only after that call has returned, so each handle closes before them.
        internal void Abandon(ISdkTaskCleanup<TResult> cleanup)
        {
            _cleanup = cleanup;
            Abandon();
        }

        public void ReportRepeatedCleanupFailures() => _cleanupThrows.ReportRepeated(CleanupThrewAgainMessage);

        // The slot of the result is free before this call. So a cleanup that throws cannot keep the slot taken or get
        // the same result again. The guard never rethrows, so the collection still reads the queues after this one.
        private void CleanUp(TResult result)
        {
            if (_cleanup == null || result == null)
            {
                return;
            }

            try
            {
                _cleanup.CleanUp(result);
            }
            catch (Exception exception)
            {
                _cleanupThrows.Report(CleanupThrewMessage, exception);
            }
        }

        // Writes the number of the counted exceptions once the abandoned queue has dropped its last result.
        // After Abandon, the queue takes no new task, so no cleanup runs after that.
        private void ReportRepeatedCleanupFailuresWhenEmpty()
        {
            if (_count == 0)
            {
                ReportRepeatedCleanupFailures();
            }
        }

        private struct Slot
        {
            public Task<TResult> Task;
            public OperationHandle Operation;
            public TResult Result;
            public KitResult Failure;
            public SlotState State;
        }

        private enum SlotState : byte
        {
            Free = 0,
            Waiting = 1,
            Ended = 2,
        }
    }
}
