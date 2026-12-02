using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Copies text from players, such as names and chat, into buffers that the caller owns.
    /// </summary>
    /// <remarks>
    /// A feature that gives player text to the game copies it with this rule,
    /// so the game keeps no reference to the feature's memory and no string is created.
    /// </remarks>
    public static class PlayerText
    {
        /// <summary>
        /// Copies text into a buffer that the caller owns.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="destination">The buffer. It needs room for all of the text. It may overlap the text.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small. Then nothing is copied.
        /// </returns>
        [HotPath]
        public static unsafe KitResult CopyTo(ReadOnlySpan<char> text, Span<char> destination, out int charsWritten)
        {
            if (text.Length > destination.Length)
            {
                charsWritten = 0;
                return KitResult.Failure(KitErrorCode.BufferTooSmall);
            }

            fixed (char* source = text)
            fixed (char* target = destination)
            {
                if (target > source)
                {
                    // The buffer can start inside the text, so copy from the end.
                    // Then no character is overwritten before it is read.
                    for (int index = text.Length - 1; index >= 0; index--)
                    {
                        target[index] = source[index];
                    }
                }
                else
                {
                    for (int index = 0; index < text.Length; index++)
                    {
                        target[index] = source[index];
                    }
                }
            }

            charsWritten = text.Length;
            return KitResult.Success;
        }
    }
}
