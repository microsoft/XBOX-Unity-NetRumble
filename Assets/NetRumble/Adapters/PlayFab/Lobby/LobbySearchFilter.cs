using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // Builds the filter of a lobby search: an exact match on each given search property, joined with "and". A string
    // key takes a quoted value, and a number key takes a number (the GDK 260404 header PFLobby.h, lines 1143-1155).
    // Each value must be a token or a number, so the PlayFab adapter never has to escape a quote. PlayFab takes the
    // filter as a string, so CopyToString makes one new string for each search: the only allocation of a search in the
    // PlayFab adapter's own code (the method's name says that it creates an object, so it may allocate). Use it on the
    // main thread only.
    internal sealed class LobbySearchFilter
    {
        // The longest filter that PlayFab accepts (PFLobby.h, line 1151).
        internal const int MaxLength = 500;

        private const string AndText = " and ";
        private const string EqualText = " eq ";
        private const char Quote = '\'';

        private readonly char[] _text = new char[MaxLength];
        private int _length;

        internal bool IsEmpty
        {
            [HotPath]
            get => _length == 0;
        }

        [HotPath]
        internal void Clear() => _length = 0;

        // Adds "key eq 'value'" for a string key, or "key eq value" for a number key.
        // InvalidArgument for a key that is not a search key, InvalidText for a value that is not a token or a number,
        // and TextTooLong when the filter would pass MaxLength. Then the filter does not change.
        [HotPath]
        internal KitResult AddExactMatch(string key, ReadOnlySpan<char> value)
        {
            bool isNumber = LobbySearchKeys.IsNumberKey(key);
            if (!isNumber && !LobbySearchKeys.IsStringKey(key))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult valid = isNumber ? CheckNumber(value) : CheckToken(value);
            if (valid.Failed)
            {
                return valid;
            }

            int quotes = isNumber ? 0 : 2;
            int separator = _length > 0 ? AndText.Length : 0;
            if (_length + separator + key.Length + EqualText.Length + value.Length + quotes > MaxLength)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            if (separator > 0)
            {
                Append(AndText);
            }

            Append(key);
            Append(EqualText);
            if (!isNumber)
            {
                _text[_length++] = Quote;
            }

            Append(value);
            if (!isNumber)
            {
                _text[_length++] = Quote;
            }

            return KitResult.Success;
        }

        [HotPath]
        internal KitResult AddExactMatch(string key, in JoinCode code)
        {
            Span<char> text = stackalloc char[JoinCode.MaxLength];
            KitResult copied = code.CopyTo(text, out int length);
            return copied.Failed ? copied : AddExactMatch(key, text.Slice(0, length));
        }

        // Adds an exact match for each property of the game's list. InvalidArgument for a null value.
        [HotPath]
        internal KitResult AddAll(LobbyPropertySet properties)
        {
            if (properties == null)
            {
                return KitResult.Success;
            }

            for (int index = 0; index < properties.Count; index++)
            {
                string value = properties.ValueAt(index);
                if (value == null)
                {
                    return KitResult.Failure(KitErrorCode.InvalidArgument);
                }

                KitResult added = AddExactMatch(properties.KeyAt(index), value);
                if (added.Failed)
                {
                    return added;
                }
            }

            return KitResult.Success;
        }

        // Creates the filter as a new string, for the SDK, which takes it only as a string.
        // This method allocates, which is allowed, because its name says that it creates an object.
        internal string CopyToString() => new string(_text, 0, _length);

        // A token: 1 to PlayerLobbies.MaxFilterValueLength letters, digits and the characters . _ + -
        [HotPath]
        private static KitResult CheckToken(ReadOnlySpan<char> value)
        {
            KitResult length = CheckLength(value);
            if (length.Failed)
            {
                return length;
            }

            for (int index = 0; index < value.Length; index++)
            {
                if (!IsTokenCharacter(value[index]))
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        // A decimal number: an optional minus sign, digits, and an optional dot with more digits.
        [HotPath]
        private static KitResult CheckNumber(ReadOnlySpan<char> value)
        {
            KitResult length = CheckLength(value);
            if (length.Failed)
            {
                return length;
            }

            int index = value[0] == '-' ? 1 : 0;
            int digitsBefore = CountDigits(value, index);
            index += digitsBefore;
            if (digitsBefore == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            if (index < value.Length && value[index] == '.')
            {
                int digitsAfter = CountDigits(value, index + 1);
                if (digitsAfter == 0)
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }

                index += 1 + digitsAfter;
            }

            return index == value.Length ? KitResult.Success : KitResult.Failure(KitErrorCode.InvalidText);
        }

        [HotPath]
        private static KitResult CheckLength(ReadOnlySpan<char> value)
        {
            if (value.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            return value.Length > PlayerLobbies.MaxFilterValueLength
                ? KitResult.Failure(KitErrorCode.TextTooLong)
                : KitResult.Success;
        }

        [HotPath]
        private static int CountDigits(ReadOnlySpan<char> value, int start)
        {
            int index = start;
            while (index < value.Length && value[index] >= '0' && value[index] <= '9')
            {
                index++;
            }

            return index - start;
        }

        [HotPath]
        private static bool IsTokenCharacter(char character) =>
            (character >= 'a' && character <= 'z')
            || (character >= 'A' && character <= 'Z')
            || (character >= '0' && character <= '9')
            || character == '.'
            || character == '_'
            || character == '+'
            || character == '-';

        [HotPath]
        private void Append(ReadOnlySpan<char> text)
        {
            for (int index = 0; index < text.Length; index++)
            {
                _text[_length++] = text[index];
            }
        }
    }
}
