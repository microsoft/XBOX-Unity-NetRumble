using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The log of the PlayFab adapter: fixed message text, values in a reused buffer, and cleaned untrusted text.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each message is a constant. The log writes numbers and text into one buffer that it reuses,
    /// so a message allocates nothing. It cleans text from players or the network first:
    /// it removes control characters, format characters, line and paragraph separators,
    /// tag characters and unpaired surrogates, and it cuts the text after <see cref="UntrustedTextLimit"/> characters.
    /// It never gives an exception, or the text of an exception, to the sink.
    /// </para>
    /// <para>
    /// The log gives each message to an injected <see cref="ILogSink"/>.
    /// It drops a message that the sink writes while it writes another message.
    /// Never log tokens, session tickets or passwords.
    /// Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class KitLog
    {
        /// <summary>
        /// The largest number of characters of untrusted text in one message.
        /// </summary>
        public const int UntrustedTextLimit = 64;

        private const int DetailsCapacity = 256;
        private const string ErrorCodeText = " Error code ";
        private const string HResultText = ". HRESULT 0x";
        private const string PartyErrorText = " Party error 0x";
        private const string RetryText = " A retry may help.";
        private const string ExceptionHResultText = "Exception HRESULT 0x";

        private readonly ILogSink _sink;
        private readonly char[] _details;
        private LogLevel _level;
        private bool _writing;

        /// <summary>
        /// Makes a log.
        /// </summary>
        /// <param name="sink">The sink that writes the messages.</param>
        /// <param name="level">The most detailed level to write.</param>
        /// <remarks>
        /// The log allocates its buffer here, at setup.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="sink"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a defined level.</exception>
        public KitLog(ILogSink sink, LogLevel level)
        {
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
            if (!IsDefined(level))
            {
                throw new ArgumentOutOfRangeException(nameof(level), "The level must be a defined LogLevel.");
            }

            _level = level;
            _details = new char[DetailsCapacity];
        }

        /// <summary>
        /// Gets the most detailed level that the log writes.
        /// </summary>
        public LogLevel Level
        {
            [HotPath]
            get => _level;
        }

        /// <summary>
        /// Sets the most detailed level that the log writes.
        /// </summary>
        /// <param name="level">The level. <see cref="LogLevel.Off"/> writes nothing.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidArgument"/> when
        /// the level is not defined. Then the level does not change.
        /// </returns>
        [HotPath]
        public KitResult SetLevel(LogLevel level)
        {
            if (!IsDefined(level))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            _level = level;
            return KitResult.Success;
        }

        /// <summary>
        /// Tells whether the log writes messages of a level.
        /// </summary>
        /// <param name="level">The level of a message.</param>
        /// <returns>True when the log writes messages of this level.</returns>
        [HotPath]
        public bool IsEnabled(LogLevel level) => level > LogLevel.Off && level <= _level;

        /// <summary>
        /// Writes a message.
        /// </summary>
        /// <param name="level">The level of the message.</param>
        /// <param name="message">The fixed text of the message. Use a constant.</param>
        [HotPath]
        public void Write(LogLevel level, string message)
        {
            if (CanWrite(level, message))
            {
                Emit(level, message, 0);
            }
        }

        /// <summary>
        /// Writes a message with a number.
        /// </summary>
        /// <param name="level">The level of the message.</param>
        /// <param name="message">The fixed text of the message. Use a constant.</param>
        /// <param name="value">The number. The log writes it in decimal into its reused buffer.</param>
        [HotPath]
        public void Write(LogLevel level, string message, long value)
        {
            if (!CanWrite(level, message))
            {
                return;
            }

            var writer = new LogTextWriter(_details);
            writer.AppendDecimal(value);
            Emit(level, message, writer.Length);
        }

        /// <summary>
        /// Writes a message with a result: its description, its error code, its HRESULT,
        /// the error code of Party when the result has one, and its retry hint.
        /// </summary>
        /// <param name="level">The level of the message.</param>
        /// <param name="message">The fixed text of the message. Use a constant.</param>
        /// <param name="result">The result.</param>
        [HotPath]
        public void Write(LogLevel level, string message, in KitResult result)
        {
            if (!CanWrite(level, message))
            {
                return;
            }

            var writer = new LogTextWriter(_details);
            writer.Append(result.Description);
            writer.Append(ErrorCodeText);
            writer.AppendDecimal((long)result.Code);
            writer.Append(HResultText);
            writer.AppendHex(unchecked((uint)result.HResult));
            writer.Append('.');
            if (result.PartyErrorCode != 0)
            {
                writer.Append(PartyErrorText);
                writer.AppendHex(result.PartyErrorCode);
                writer.Append('.');
            }

            if (result.RetryMayHelp)
            {
                writer.Append(RetryText);
            }

            Emit(level, message, writer.Length);
        }

        /// <summary>
        /// Writes a message with text from a player or the network, after it cleans the text.
        /// </summary>
        /// <param name="level">The level of the message.</param>
        /// <param name="message">The fixed text of the message. Use a constant.</param>
        /// <param name="untrustedText">
        /// The text. The log removes every character of the Unicode categories Cc (control), Cf (format), Zl (line
        /// separator) and Zp (paragraph separator), the tag characters U+E0000 to U+E007F, and unpaired surrogates.
        /// It keeps at most <see cref="UntrustedTextLimit"/> characters, and it adds "..." when it cut the text.
        /// </param>
        [HotPath]
        public void WriteUntrustedText(LogLevel level, string message, ReadOnlySpan<char> untrustedText)
        {
            if (!CanWrite(level, message))
            {
                return;
            }

            var writer = new LogTextWriter(_details);
            LogText.AppendCleaned(ref writer, untrustedText, UntrustedTextLimit);
            Emit(level, message, writer.Length);
        }

        /// <summary>
        /// Writes a message about an exception: fixed text and the HRESULT of the exception.
        /// </summary>
        /// <param name="level">The level of the message.</param>
        /// <param name="message">The fixed text of the message. Use a constant.</param>
        /// <param name="exception">
        /// The exception. The log reads only its HRESULT. Null writes the message alone.
        /// </param>
        /// <remarks>
        /// The text of an exception can hold text from players or the network, so it never reaches the sink.
        /// Reading or formatting that text can also allocate.
        /// </remarks>
        [HotPath]
        public void WriteException(LogLevel level, string message, Exception exception)
        {
            if (!CanWrite(level, message))
            {
                return;
            }

            var writer = new LogTextWriter(_details);
            if (exception != null)
            {
                writer.Append(ExceptionHResultText);
                writer.AppendHex(unchecked((uint)exception.HResult));
                writer.Append('.');
            }

            Emit(level, message, writer.Length);
        }

        private static bool IsDefined(LogLevel level) => level >= LogLevel.Off && level <= LogLevel.Verbose;

        private bool CanWrite(LogLevel level, string message) => !_writing && message != null && IsEnabled(level);

        private void Emit(LogLevel level, string message, int detailsLength)
        {
            _writing = true;
            try
            {
                _sink.Write(new LogEntry(level, message, new ReadOnlySpan<char>(_details, 0, detailsLength)));
            }
            finally
            {
                _writing = false;
            }
        }
    }
}
