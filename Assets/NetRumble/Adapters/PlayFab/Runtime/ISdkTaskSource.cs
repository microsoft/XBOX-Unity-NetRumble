namespace NetRumble.Adapters.PlayFab.Runtime
{
    // A queue of SDK tasks whose ended tasks the runtime collects once a frame, before the pump.
    internal interface ISdkTaskSource
    {
        // True while the queue has a task that the runtime has not collected yet: a task that runs,
        // or one that ended since the last collection. Until a task has ended, the SDK's callback for it can still run.
        // After Abandon with a cleanup, the collection also gives the task's result to the cleanup.
        // So the runtime waits for these tasks before it closes PlayFab services and before it finishes its shutdown.
        bool HasWaitingTasks { get; }

        // Reads the outcome of each SDK task that has ended. It is not a hot path: see SdkTaskOutcome.
        void CollectEnded();

        // Writes the number of the exceptions of the cleanup that the queue counted and did not
        // write yet (ISdkTaskCleanup). The queue writes it by itself when it is empty after Abandon.
        // The runtime also calls this when its shutdown stops waiting while tasks still run,
        // because a quit or a script reload can end the wait before the queue is empty.
        void ReportRepeatedCleanupFailures();
    }
}
