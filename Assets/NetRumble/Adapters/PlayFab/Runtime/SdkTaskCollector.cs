namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The SDK task queues of one runtime. The runtime collects the ended tasks of
    // every queue once a frame, before the pump. Use it on the main thread only.
    internal sealed class SdkTaskCollector
    {
        private readonly ISdkTaskSource[] _sources;
        private readonly KitDiagnostics _diagnostics;
        private readonly KitLog _log;
        private int _count;

        // capacity: the most queues, from 1 up. diagnostics: the diagnostics of the settings, for the outcome
        // of failed tasks. log: the log of the runtime, for the exceptions of a cleanup (ISdkTaskCleanup).
        internal SdkTaskCollector(int capacity, KitDiagnostics diagnostics, KitLog log)
        {
            _sources = new ISdkTaskSource[capacity];
            _diagnostics = diagnostics;
            _log = log;
        }

        // True while a queue has a task that the runtime has not collected yet,
        // also after its owner abandoned the queue.
        internal bool HasWaitingTasks
        {
            get
            {
                for (int index = 0; index < _count; index++)
                {
                    if (_sources[index].HasWaitingTasks)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        // Makes a queue whose ended tasks CollectAll reads. It allocates, so call it at start-up.
        // capacity: the most tasks in the queue, from 1 to SlotAllocator.MaxCapacity.
        internal KitResult CreateQueue<TResult>(int capacity, out SdkTaskQueue<TResult> queue)
            where TResult : class
        {
            queue = null;
            if (capacity < 1 || capacity > SlotAllocator.MaxCapacity)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_count == _sources.Length)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            queue = new SdkTaskQueue<TResult>(capacity, _diagnostics, _log);
            _sources[_count] = queue;
            _count++;
            return KitResult.Success;
        }

        // Reads the outcome of every SDK task that has ended. It is not a hot path: see SdkTaskQueue.
        // Each queue catches the exceptions of its cleanup, so one cleanup cannot stop the read of the later queues.
        internal void CollectAll()
        {
            for (int index = 0; index < _count; index++)
            {
                _sources[index].CollectEnded();
            }
        }

        // Writes, for each queue, the number of the exceptions of its
        // cleanup that it counted and did not write yet (ISdkTaskSource).
        internal void ReportRepeatedCleanupFailures()
        {
            for (int index = 0; index < _count; index++)
            {
                _sources[index].ReportRepeatedCleanupFailures();
            }
        }
    }
}
