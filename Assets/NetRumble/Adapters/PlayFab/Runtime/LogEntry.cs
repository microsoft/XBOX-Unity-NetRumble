using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// One log message that <see cref="KitLog"/> gives to an <see cref="ILogSink"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="Message"/> is fixed text. <see cref="Details"/> holds the values of this message,
    /// such as numbers and cleaned text, in a buffer that <see cref="KitLog"/> reuses.
    /// So an entry is valid only during <see cref="ILogSink.Write"/>. Copy what you keep.
    /// An entry never holds an exception or its text, because that text can come from players or the network.
    /// </remarks>
    public readonly ref struct LogEntry
    {
        internal LogEntry(LogLevel level, string message, ReadOnlySpan<char> details)
        {
            Level = level;
            Message = message;
            Details = details;
        }

        /// <summary>
        /// Gets the level of the message.
        /// </summary>
        public LogLevel Level
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the fixed text of the message. It is a constant, so a sink can keep it without a copy.
        /// </summary>
        public string Message
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the values of the message, or an empty span when it has none.
        /// </summary>
        /// <remarks>
        /// The span is valid only during <see cref="ILogSink.Write"/>.
        /// Text from players or the network is already cleaned.
        /// </remarks>
        public ReadOnlySpan<char> Details
        {
            [HotPath]
            get;
        }
    }
}
