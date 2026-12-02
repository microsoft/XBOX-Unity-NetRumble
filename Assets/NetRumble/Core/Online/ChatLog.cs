// The chat log of a match: the last four typed texts, oldest first, with the player who sent each one.
// Ported from Godot NetRumble nr_chat_log.gd.
#nullable enable

using System;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>One row of the chat log: the player who sent the text, and the text.</summary>
    public readonly struct ChatRow
    {
        private readonly string? _text;

        internal ChatRow(PlayerKey sender, string text)
        {
            Sender = sender;
            _text = text;
        }

        /// <summary>
        /// The player who sent the text, from Party's authenticated endpoint, never from the text.
        /// <see cref="PlayerKey.None"/> for the local player's own text.
        /// </summary>
        public PlayerKey Sender { get; }

        /// <summary>True for the local player's own text, which the chat service took.</summary>
        public bool IsLocal => Sender.IsNone;

        /// <summary>
        /// The text. It comes from a player, so show it as plain text, never as rich text, and never
        /// write it to a log.
        /// </summary>
        public string Text => _text ?? string.Empty;
    }

    /// <summary>The chat log of a match: the last <see cref="MaxRows"/> typed texts, oldest first.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="MatchChat"/> owns the log and changes it, and the screens read it. A new text after
    /// <see cref="MaxRows"/> rows drops the oldest row. The log has no scrollback, and it keeps nothing
    /// after its match.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Read it on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class ChatLog
    {
        /// <summary>The number of rows that the log keeps.</summary>
        public const int MaxRows = 4;

        private readonly ChatRow[] _rows = new ChatRow[MaxRows];
        private int _count;

        internal ChatLog()
        {
        }

        /// <summary>The number of rows now, from 0 to <see cref="MaxRows"/>.</summary>
        public int Count => _count;

        /// <summary>The row at <paramref name="index"/>. Row 0 is the oldest.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The index is negative,
        /// or not below <see cref="Count"/>.</exception>
        public ChatRow this[int index]
            => (uint)index < (uint)_count
                ? _rows[index]
                : throw new ArgumentOutOfRangeException(nameof(index), index, "The log has no row there.");

        // A new row after MaxRows rows drops the oldest.
        internal void Add(ChatRow row)
        {
            if (_count == MaxRows)
            {
                Array.Copy(_rows, 1, _rows, 0, MaxRows - 1);
                _count--;
            }

            _rows[_count] = row;
            _count++;
        }

        internal void Clear()
        {
            Array.Clear(_rows, 0, _count);
            _count = 0;
        }

        // Removes each row that the rule does not keep. The other rows keep their order.
        internal void KeepOnly(Func<ChatRow, bool> keep)
        {
            var kept = 0;
            for (var index = 0; index < _count; index++)
            {
                if (keep(_rows[index]))
                {
                    _rows[kept] = _rows[index];
                    kept++;
                }
            }

            Array.Clear(_rows, kept, _count - kept);
            _count = kept;
        }
    }
}
