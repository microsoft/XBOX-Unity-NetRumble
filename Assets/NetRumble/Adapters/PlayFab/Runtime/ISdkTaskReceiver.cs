namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The part of the PlayFab adapter that receives the outcome of its SDK tasks, during its pump step.
    internal interface ISdkTaskReceiver<in TResult>
        where TResult : class
    {
        // Gives the outcome of one SDK task. The task is gone; the call happens once for each task. operation:
        // the operation that the task belongs to, or the default handle. result: the result of the task,
        // or null when the task failed. The SDK made this object; keep a copy of what you need. failure: success
        // when the task gave a result; otherwise SdkError with the HRESULT of the task's exception, or Canceled.
        [HotPath]
        void OnSdkTaskEnded(OperationHandle operation, TResult result, KitResult failure);
    }
}
