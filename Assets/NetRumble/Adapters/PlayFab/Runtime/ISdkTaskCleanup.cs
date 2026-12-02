namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Closes what the result of an SDK task holds, when the result reaches no owner.
    /// </summary>
    /// <typeparam name="TResult">The type of the result that the SDK gives.</typeparam>
    /// <remarks>
    /// <para>
    /// An owner gives a cleanup to <see cref="SdkTaskQueue{TResult}"/> when its forced shutdown abandons the queue.
    /// Then the queue gives the cleanup each result that it drops: at once, or when the task ends.
    /// A result can hold a native handle, such as the PlayFab entity of a sign-in.
    /// PlayFab services close only after every SDK task has ended and each call of the cleanup has ended.
    /// So each such handle closes before them.
    /// </para>
    /// <para>
    /// The queue calls the cleanup on the main thread: in Abandon, and in the runtime's
    /// step that reads SDK tasks. Both are shutdown work, outside the hot paths.
    /// The queue frees the slot of the result first, so it gives each result once.
    /// </para>
    /// <para>
    /// A cleanup must not throw. If it throws, the queue logs it and goes on:
    /// it logs the first exception with its HRESULT, and it counts the others. The handle can then stay open,
    /// but the shutdown can still end. A cleanup also must not start new work or give anything to the game.
    /// </para>
    /// </remarks>
    internal interface ISdkTaskCleanup<in TResult>
        where TResult : class
    {
        /// <summary>
        /// Closes what one dropped result holds. It keeps nothing of the result.
        /// </summary>
        /// <param name="result">The result of a task that ended, never null. The SDK made it.</param>
        void CleanUp(TResult result);
    }
}
