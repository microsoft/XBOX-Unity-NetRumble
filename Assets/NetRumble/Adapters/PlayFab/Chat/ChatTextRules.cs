using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // The rules of typed text that the Party owner and the player's chat share.
    internal static class ChatTextRules
    {
        // c_maxChatTextMessageStringLength in Party.h, line 203: UTF-8 bytes without the closing null.
        internal const int MaxUtf8Bytes = 1023;

        // True when the text has no character other than white space, so it says nothing.
        // Godot NetRumble refuses such a text too (6db9e8e: scripts/services/chat_service.gd, lines 167-168).
        [HotPath]
        internal static bool IsBlank(string text)
        {
            for (int index = 0; index < text.Length; index++)
            {
                if (!char.IsWhiteSpace(text[index]))
                {
                    return false;
                }
            }

            return true;
        }

        // Counts the UTF-8 bytes of the text as the SDK encodes it.
        // An unpaired surrogate becomes a 3-byte replacement character.
        [HotPath]
        internal static int Utf8ByteCount(string text)
        {
            const char FirstHighSurrogate = '\uD800';
            const char LastHighSurrogate = '\uDBFF';
            const char FirstLowSurrogate = '\uDC00';
            const char LastLowSurrogate = '\uDFFF';
            int byteCount = 0;
            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];
                if (character < '\u0080')
                {
                    byteCount += 1;
                }
                else if (character < '\u0800')
                {
                    byteCount += 2;
                }
                else if (character >= FirstHighSurrogate && character <= LastHighSurrogate && index + 1 < text.Length
                    && text[index + 1] >= FirstLowSurrogate && text[index + 1] <= LastLowSurrogate)
                {
                    byteCount += 4;
                    index++;
                }
                else
                {
                    byteCount += 3;
                }
            }

            return byteCount;
        }
    }
}
