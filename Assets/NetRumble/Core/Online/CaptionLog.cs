// The captions of a match: the last six phrases of other players' voices, six seconds each, and a notice if none come.
// Ported from MonoGame NetRumble SttOverlay.cs.
#nullable enable

using System;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// One row of the captions: a phrase with its speaker, or the notice that captions are not available.
    /// </summary>
    public readonly struct CaptionRow
    {
        private readonly string? _text;

        private CaptionRow(PlayerKey speaker, string? text, long shownAtMilliseconds)
        {
            Speaker = speaker;
            _text = text;
            ShownAtMilliseconds = shownAtMilliseconds;
        }

        /// <summary>
        /// The player who spoke, from Party's authenticated chat control,
        /// never from the text. <see cref="PlayerKey.None"/> for the notice.
        /// </summary>
        public PlayerKey Speaker { get; }

        /// <summary>
        /// True for the notice that captions are not available. It has no speaker and no text: the screens word it.
        /// </summary>
        public bool IsNotice => Speaker.IsNone;

        /// <summary>
        /// The phrase, empty for the notice. It comes from a player's voice,
        /// so show it as plain text, never as rich text, and never write it to a log.
        /// </summary>
        public string Text => _text ?? string.Empty;

        /// <summary>When the row came, on the game's monotonic clock.</summary>
        internal long ShownAtMilliseconds { get; }

        internal static CaptionRow Phrase(PlayerKey speaker, string text, long shownAtMilliseconds)
            => new CaptionRow(speaker, text, shownAtMilliseconds);

        internal static CaptionRow Notice(long shownAtMilliseconds)
            => new CaptionRow(PlayerKey.None, null, shownAtMilliseconds);
    }

    /// <summary>
    /// The captions of a match: the last <see cref="MaxLines"/> rows, oldest first, each for
    /// <see cref="LineMilliseconds"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="MatchChat"/> owns the captions and changes them, and the screens read them.
    /// A new row after <see cref="MaxLines"/> rows drops the oldest, and a row goes when it has shown for
    /// <see cref="LineMilliseconds"/>, as in MonoGame NetRumble. The captions keep nothing after their match.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Read them on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class CaptionLog
    {
        /// <summary>The number of rows that the captions keep.</summary>
        public const int MaxLines = 6;

        /// <summary>How long a row shows, in milliseconds.</summary>
        public const int LineMilliseconds = 6000;

        private readonly CaptionRow[] _rows = new CaptionRow[MaxLines];
        private int _count;

        internal CaptionLog()
        {
        }

        /// <summary>The number of rows now, from 0 to <see cref="MaxLines"/>.</summary>
        public int Count => _count;

        /// <summary>The row at <paramref name="index"/>. Row 0 is the oldest.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The index is negative,
        /// or not below <see cref="Count"/>.</exception>
        public CaptionRow this[int index]
            => (uint)index < (uint)_count
                ? _rows[index]
                : throw new ArgumentOutOfRangeException(nameof(index), index, "The captions have no row there.");

        // A new row after MaxLines rows drops the oldest.
        internal void Add(CaptionRow row)
        {
            if (_count == MaxLines)
            {
                Array.Copy(_rows, 1, _rows, 0, MaxLines - 1);
                _count--;
            }

            _rows[_count] = row;
            _count++;
        }

        // Rows come in the order of the clock, so the rows that have shown long enough are the first rows.
        internal void DropExpired(long nowMilliseconds)
        {
            var expired = 0;
            while (expired < _count && nowMilliseconds - _rows[expired].ShownAtMilliseconds >= LineMilliseconds)
            {
                expired++;
            }

            if (expired == 0)
            {
                return;
            }

            Array.Copy(_rows, expired, _rows, 0, _count - expired);
            Array.Clear(_rows, _count - expired, expired);
            _count -= expired;
        }

        internal void Clear()
        {
            Array.Clear(_rows, 0, _count);
            _count = 0;
        }

        // Removes each row that the rule does not keep. The other rows keep their order.
        internal void KeepOnly(Func<CaptionRow, bool> keep)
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
