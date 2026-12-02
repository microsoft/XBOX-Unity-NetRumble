using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The settings of the <see cref="PlayerChat"/>.
    /// </summary>
    /// <remarks>
    /// The chat takes each of its sizes and time limits from these settings, not from the settings
    /// asset of the runtime. The constructor checks each value, so every object of this type is valid.
    /// </remarks>
    public sealed class PlayerChatSettings
    {
        /// <summary>
        /// The largest value of <see cref="MaxTextLength"/>.
        /// </summary>
        /// <remarks>
        /// Each character of a .NET string takes at least one UTF-8 byte, so a text within Party's limit,
        /// <see cref="PlayerChat.MaxTextUtf8Bytes"/>, has at most this number of characters.
        /// </remarks>
        public const int MaxTextLengthLimit = PlayerChat.MaxTextUtf8Bytes;

        /// <summary>
        /// The default value of <see cref="MaxReceivedTexts"/>.
        /// </summary>
        public const int DefaultMaxReceivedTexts = 8;

        /// <summary>
        /// The largest value of <see cref="MaxReceivedTexts"/>.
        /// </summary>
        public const int MaxReceivedTextsLimit = 64;

        /// <summary>
        /// The default value of <see cref="OperationCapacity"/>.
        /// </summary>
        public const int DefaultOperationCapacity = 8;

        /// <summary>
        /// The default value of <see cref="ListenerCapacity"/>.
        /// </summary>
        public const int DefaultListenerCapacity = 4;

        /// <summary>
        /// The default value of <see cref="TextCheckTimeout"/>, in seconds.
        /// </summary>
        public const int DefaultTextCheckTimeoutSeconds = 10;

        /// <summary>
        /// Makes the settings.
        /// </summary>
        /// <param name="maxTextLength">
        /// The value of <see cref="MaxTextLength"/>, from 1 to <see cref="MaxTextLengthLimit"/>.
        /// Use <see cref="MaxTextLengthLimit"/> to keep only Party's limit.
        /// </param>
        /// <param name="maxReceivedTexts">The value of <see cref="MaxReceivedTexts"/>,
        /// from 1 to <see cref="MaxReceivedTextsLimit"/>.</param>
        /// <param name="operationCapacity">The value of <see cref="OperationCapacity"/>,
        /// from 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <param name="listenerCapacity">The value of <see cref="ListenerCapacity"/>,
        /// from 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <param name="textCheckTimeout">The value of <see cref="TextCheckTimeout"/>.
        /// It must be more than zero.</param>
        /// <exception cref="ArgumentOutOfRangeException">A value is outside its range.</exception>
        public PlayerChatSettings(
            int maxTextLength,
            int maxReceivedTexts,
            int operationCapacity,
            int listenerCapacity,
            TimeSpan textCheckTimeout)
        {
            if (maxTextLength < 1 || maxTextLength > MaxTextLengthLimit)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxTextLength),
                    maxTextLength,
                    "The number must be from 1 to PlayerChatSettings.MaxTextLengthLimit.");
            }

            if (maxReceivedTexts < 1 || maxReceivedTexts > MaxReceivedTextsLimit)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxReceivedTexts),
                    maxReceivedTexts,
                    "The number must be from 1 to PlayerChatSettings.MaxReceivedTextsLimit.");
            }

            if (operationCapacity < 1 || operationCapacity > SlotAllocator.MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(operationCapacity),
                    operationCapacity,
                    "The number must be from 1 to SlotAllocator.MaxCapacity.");
            }

            if (listenerCapacity < 1 || listenerCapacity > SlotAllocator.MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(listenerCapacity),
                    listenerCapacity,
                    "The number must be from 1 to SlotAllocator.MaxCapacity.");
            }

            if (textCheckTimeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(textCheckTimeout),
                    textCheckTimeout,
                    "The time limit must be more than zero.");
            }

            MaxTextLength = maxTextLength;
            MaxReceivedTexts = maxReceivedTexts;
            OperationCapacity = operationCapacity;
            ListenerCapacity = listenerCapacity;
            TextCheckTimeout = textCheckTimeout;
        }

        /// <summary>
        /// Gets the largest number of characters in a typed text, in both directions.
        /// </summary>
        /// <remarks>
        /// <see cref="PlayerChat.SendText"/> refuses a longer text, and the chat drops a longer received text.
        /// Party's own limit, <see cref="PlayerChat.MaxTextUtf8Bytes"/> UTF-8 bytes, always applies too.
        /// For example, Godot NetRumble allows 100 characters.
        /// </remarks>
        public int MaxTextLength { get; }

        /// <summary>
        /// Gets the largest number of received texts that wait for the game's text check.
        /// </summary>
        /// <remarks>
        /// The chat drops a received text when this many texts wait already, and it logs a warning.
        /// </remarks>
        public int MaxReceivedTexts { get; }

        /// <summary>
        /// Gets the largest number of send operations whose handles are live at once.
        /// </summary>
        /// <remarks>
        /// A handle is live from <see cref="PlayerChat.SendText"/> until the game releases it, also after the
        /// send has ended. One send runs at a time, so the other live handles belong to sends that have ended.
        /// When every place is in use, <see cref="PlayerChat.SendText"/> returns <see cref="KitErrorCode.PoolFull"/>.
        /// </remarks>
        public int OperationCapacity { get; }

        /// <summary>
        /// Gets the largest number of listeners in <see cref="PlayerChat.Listeners"/>,
        /// and the largest number in <see cref="PlayerChat.CaptionListeners"/>.
        /// </summary>
        public int ListenerCapacity { get; }

        /// <summary>
        /// Gets the time limit of each text check, and of each send of typed text.
        /// </summary>
        public TimeSpan TextCheckTimeout { get; }
    }
}
