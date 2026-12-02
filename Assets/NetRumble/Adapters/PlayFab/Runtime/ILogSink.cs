namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Receives the log messages of the PlayFab adapter and writes them somewhere, for example to the Unity console.
    /// </summary>
    /// <remarks>
    /// The caller injects the sink into <see cref="KitLog"/>. The Runtime assembly provides the sink for Unity.
    /// </remarks>
    public interface ILogSink
    {
        /// <summary>
        /// Writes one message.
        /// </summary>
        /// <param name="entry">The message. It is valid only during this call, so copy what you keep.</param>
        /// <remarks>
        /// The PlayFab adapter writes messages in steady state, so an implementation must not allocate.
        /// It must not throw.
        /// </remarks>
        [HotPath]
        void Write(in LogEntry entry);
    }
}
