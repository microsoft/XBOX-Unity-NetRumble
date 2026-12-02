using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Cleans text from players or the network before the PlayFab adapter logs it.
    // It removes every character of the Unicode categories Cc (control), Cf (format), Zl (line separator)
    // and Zp (paragraph separator), the whole tag block U+E0000 to U+E007F, and unpaired surrogates.
    // The ranges come from the Unicode data of .NET 10.0.12.
    internal static class LogText
    {
        private const string CutMark = "...";

        // Appends the cleaned text. It keeps at most limit characters, and it never splits a surrogate pair.
        // It appends CutMark when it cut text that it would have kept.
        internal static void AppendCleaned(ref LogTextWriter writer, ReadOnlySpan<char> text, int limit)
        {
            int kept = 0;
            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];
                if (IsHighSurrogate(character) && index + 1 < text.Length && IsLowSurrogate(text[index + 1]))
                {
                    char low = text[index + 1];
                    index++;
                    if (IsRemovedOutsideBasicPlane(CodePoint(character, low)))
                    {
                        continue;
                    }

                    if (kept + 2 > limit)
                    {
                        writer.Append(CutMark);
                        return;
                    }

                    writer.Append(character);
                    writer.Append(low);
                    kept += 2;
                    continue;
                }

                if (IsSurrogate(character) || IsRemovedInBasicPlane(character))
                {
                    continue;
                }

                if (kept + 1 > limit)
                {
                    writer.Append(CutMark);
                    return;
                }

                writer.Append(character);
                kept++;
            }
        }

        private static bool IsHighSurrogate(char character) => character >= '\uD800' && character <= '\uDBFF';

        private static bool IsLowSurrogate(char character) => character >= '\uDC00' && character <= '\uDFFF';

        private static bool IsSurrogate(char character) => character >= '\uD800' && character <= '\uDFFF';

        private static int CodePoint(char high, char low) => 0x10000 + ((high - 0xD800) << 10) + (low - 0xDC00);

        // Control characters can forge log lines (CWE-117).
        // Format characters and separators can hide, reorder or break text.
        private static bool IsRemovedInBasicPlane(char character) =>
            character < '\u0020'
            || (character >= '\u007F' && character <= '\u009F')
            || character == '\u00AD'
            || (character >= '\u0600' && character <= '\u0605')
            || character == '\u061C'
            || character == '\u06DD'
            || character == '\u070F'
            || (character >= '\u0890' && character <= '\u0891')
            || character == '\u08E2'
            || character == '\u180E'
            || (character >= '\u200B' && character <= '\u200F')
            || (character >= '\u2028' && character <= '\u202E')
            || (character >= '\u2060' && character <= '\u2064')
            || (character >= '\u2066' && character <= '\u206F')
            || character == '\uFEFF'
            || (character >= '\uFFF9' && character <= '\uFFFB');

        private static bool IsRemovedOutsideBasicPlane(int codePoint) =>
            codePoint == 0x110BD
            || codePoint == 0x110CD
            || (codePoint >= 0x13430 && codePoint <= 0x1343F)
            || (codePoint >= 0x1BCA0 && codePoint <= 0x1BCA3)
            || (codePoint >= 0x1D173 && codePoint <= 0x1D17A)
            || (codePoint >= 0xE0000 && codePoint <= 0xE007F);
    }
}
