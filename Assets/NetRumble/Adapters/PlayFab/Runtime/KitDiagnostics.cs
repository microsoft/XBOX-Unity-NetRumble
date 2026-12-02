using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Diagnostics that make garbage. They are all off by default, so the PlayFab adapter's frame work allocates
    /// nothing.
    /// </summary>
    /// <remarks>
    /// Turn them on in development, when you need more detail, and turn them off for a measurement.
    /// </remarks>
    [Flags]
    public enum KitDiagnostics
    {
        /// <summary>
        /// No diagnostic. The log keeps its newest messages in buffers that it made at start-up.
        /// The PlayFab adapter writes them to the Unity console only when the start or the shutdown fails.
        /// </summary>
        None = 0,

        /// <summary>
        /// Writes the log to the Unity console once a frame. Each message that reaches the console allocates,
        /// because Unity's console API takes a string.
        /// </summary>
        ConsoleLog = 1 << 0,

        /// <summary>
        /// Reads the exception of a failed SDK task, so that its result holds the HRESULT of the exception.
        /// Each read allocates, because <c>Task.Exception</c> makes a new object.
        /// Without it, a failed SDK task gives <c>KitErrorCode.SdkError</c> with the standard HRESULT.
        /// </summary>
        TaskExceptionDetails = 1 << 1,
    }
}
