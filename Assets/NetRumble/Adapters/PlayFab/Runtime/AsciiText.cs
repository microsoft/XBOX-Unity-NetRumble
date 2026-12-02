using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The shared rules of the fixed-size ASCII values.
    // Each value type keeps its characters as bytes in a fixed buffer and calls these helpers with a pinned pointer.
    internal static unsafe class AsciiText
    {
        private const char FirstPrintable = ' ';
        private const char LastPrintable = '~';

        // Accepts 1 to maxLength ASCII letters and digits.
        internal static KitResult CheckLettersAndDigits(ReadOnlySpan<char> text, int maxLength)
        {
            KitResult length = CheckLength(text, maxLength);
            if (length.Failed)
            {
                return length;
            }

            for (int index = 0; index < text.Length; index++)
            {
                if (!IsLetterOrDigit(text[index]))
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        // Accepts 1 to maxLength printable ASCII characters, from the space to the tilde.
        internal static KitResult CheckPrintable(ReadOnlySpan<char> text, int maxLength)
        {
            KitResult length = CheckLength(text, maxLength);
            if (length.Failed)
            {
                return length;
            }

            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];
                if (character < FirstPrintable || character > LastPrintable)
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        // Stores checked text. The destination holds at least text.Length bytes.
        internal static void Store(ReadOnlySpan<char> text, byte* destination)
        {
            for (int index = 0; index < text.Length; index++)
            {
                destination[index] = (byte)text[index];
            }
        }

        // Stores checked text with each lowercase letter changed to uppercase.
        internal static void StoreUpperCase(ReadOnlySpan<char> text, byte* destination)
        {
            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];
                if (character >= 'a' && character <= 'z')
                {
                    character = (char)(character - ('a' - 'A'));
                }

                destination[index] = (byte)character;
            }
        }

        // Copies the characters into a buffer that the caller owns. Copies nothing when the buffer is too small.
        internal static KitResult CopyTo(byte* source, int length, Span<char> destination, out int charsWritten)
        {
            if (length > destination.Length)
            {
                charsWritten = 0;
                return KitResult.Failure(KitErrorCode.BufferTooSmall);
            }

            for (int index = 0; index < length; index++)
            {
                destination[index] = (char)source[index];
            }

            charsWritten = length;
            return KitResult.Success;
        }

        // Creates a new string. Only the CopyToString methods call it.
        // Their name says that they create an object, so they may allocate.
        internal static string ToNewString(byte* source, int length)
        {
            if (length == 0)
            {
                return string.Empty;
            }

            char* characters = stackalloc char[length];
            for (int index = 0; index < length; index++)
            {
                characters[index] = (char)source[index];
            }

            return new string(characters, 0, length);
        }

        internal static bool SequenceEqual(byte* left, byte* right, int length)
        {
            for (int index = 0; index < length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }

            return true;
        }

        // FNV-1a over the bytes. The hash does not depend on the process, so it is the same in every run.
        internal static int Hash(byte* source, int length)
        {
            uint hash = 2166136261;
            for (int index = 0; index < length; index++)
            {
                hash = unchecked((hash ^ source[index]) * 16777619);
            }

            return unchecked((int)hash);
        }

        private static KitResult CheckLength(ReadOnlySpan<char> text, int maxLength)
        {
            if (text.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            return text.Length > maxLength ? KitResult.Failure(KitErrorCode.TextTooLong) : KitResult.Success;
        }

        private static bool IsLetterOrDigit(char character) =>
            (character >= 'A' && character <= 'Z')
                || (character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9');
    }
}
