using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    /// <summary>
    /// Writes leaderboard numbers, such as scores and ranks, as decimal text into buffers that the caller owns.
    /// </summary>
    /// <remarks>
    /// A game can show a score or a rank with it, and make no string.
    /// PlayFab sends and takes leaderboard scores as decimal text, and the PlayFab adapter uses the same rules inside.
    /// </remarks>
    public static class ScoreText
    {
        /// <summary>
        /// The largest number of characters of a number: a minus sign and 19 digits.
        /// </summary>
        public const int MaxLength = 20;

        private const int DecimalBase = 10;

        // The magnitude of long.MinValue, which a long cannot hold.
        private const ulong NegativeLimit = (ulong)long.MaxValue + 1;

        /// <summary>
        /// Writes a number in decimal into a buffer that the caller owns.
        /// </summary>
        /// <param name="value">The number, for example a score or a rank.</param>
        /// <param name="destination">The buffer.
        /// It needs room for all the characters, at most <see cref="MaxLength"/>.</param>
        /// <param name="charsWritten">The number of characters written.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small. Then nothing is written.
        /// </returns>
        [HotPath]
        public static KitResult CopyTo(long value, Span<char> destination, out int charsWritten)
        {
            ulong magnitude = value < 0 ? (ulong)(-(value + 1)) + 1 : (ulong)value;
            int digitCount = 1;
            for (ulong rest = magnitude / DecimalBase; rest != 0; rest /= DecimalBase)
            {
                digitCount++;
            }

            int signCount = value < 0 ? 1 : 0;
            int length = signCount + digitCount;
            if (length > destination.Length)
            {
                charsWritten = 0;
                return KitResult.Failure(KitErrorCode.BufferTooSmall);
            }

            if (signCount != 0)
            {
                destination[0] = '-';
            }

            for (int index = length - 1; index >= signCount; index--)
            {
                destination[index] = (char)('0' + (int)(magnitude % DecimalBase));
                magnitude /= DecimalBase;
            }

            charsWritten = length;
            return KitResult.Success;
        }

        // Creates the decimal text of a score for the SDK, which takes scores
        // only as strings (PFLeaderboardsLeaderboardEntryUpdate.Scores).
        // Its name says that it creates an object, so it may allocate, and the allow list names it.
        internal static string CreateString(long score)
        {
            Span<char> digits = stackalloc char[MaxLength];
            _ = CopyTo(score, digits, out int length);
            return new string(digits.Slice(0, length));
        }

        // Reads a score that PlayFab sent: an optional sign and 1 or more decimal digits, within the range of a long.
        [HotPath]
        internal static bool TryParse(string text, out long value)
        {
            value = 0;
            if (text is null || text.Length == 0)
            {
                return false;
            }

            int index = 0;
            bool negative = false;
            char first = text[0];
            if (first == '-' || first == '+')
            {
                negative = first == '-';
                index = 1;
            }

            if (index == text.Length)
            {
                return false;
            }

            ulong magnitude = 0;
            for (; index < text.Length; index++)
            {
                int digit = text[index] - '0';
                if (digit < 0 || digit > 9 || magnitude > (NegativeLimit - (ulong)digit) / DecimalBase)
                {
                    return false;
                }

                magnitude = (magnitude * DecimalBase) + (ulong)digit;
            }

            if (negative)
            {
                value = magnitude == NegativeLimit ? long.MinValue : -(long)magnitude;
                return true;
            }

            if (magnitude > long.MaxValue)
            {
                return false;
            }

            value = (long)magnitude;
            return true;
        }
    }
}
