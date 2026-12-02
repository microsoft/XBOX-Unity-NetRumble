using System;
using System.Threading.Tasks;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Reads the outcome of an SDK task that has ended: the one place where the PlayFab adapter reads an SDK Task.
    // It is not a hot path. Task<T>.Result reaches class-library code that waits for a Task,
    // and that code allocates. It never runs here, because the caller reads only Tasks that have ended,
    // but the allocation gate cannot prove that. A failed Task gives SdkError with the standard HRESULT.
    // Only KitDiagnostics.TaskExceptionDetails reads Task.Exception, because each read makes a new AggregateException.
    internal static class SdkTaskOutcome
    {
        internal static KitResult Read<TResult>(Task<TResult> task, KitDiagnostics diagnostics, out TResult result)
            where TResult : class
        {
            result = null;
            TaskStatus status = task.Status;
            if (status == TaskStatus.RanToCompletion)
            {
                result = task.Result;
                return KitResult.Success;
            }

            if (status == TaskStatus.Canceled)
            {
                return KitResult.Failure(KitErrorCode.Canceled);
            }

            if ((diagnostics & KitDiagnostics.TaskExceptionDetails) == 0)
            {
                return KitResult.Failure(KitErrorCode.SdkError);
            }

            // Only the HRESULT of the exception is kept, never its text.
            Exception exception = task.Exception;
            Exception cause = exception?.InnerException ?? exception;
            return KitResult.Failure(KitErrorCode.SdkError, cause == null ? 0 : cause.HResult, retryMayHelp: false);
        }
    }
}
