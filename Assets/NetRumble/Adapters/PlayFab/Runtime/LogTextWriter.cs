namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Writes the values of a log message into the reused buffer of KitLog, so a log message builds no string. It stops
    // at the end of the buffer instead of throwing, and it writes a number only when the whole number fits. It writes
    // into the array directly: the Span<T>(T[]) constructor of the class library boxes to test its type argument.
    internal ref struct LogTextWriter
    {
        private readonly char[] _buffer;
        private int _length;

        internal LogTextWriter(char[] buffer)
        {
            _buffer = buffer;
            _length = 0;
        }

        internal int Length => _length;

        internal void Append(char character)
        {
            if (_length < _buffer.Length)
            {
                _buffer[_length] = character;
                _length++;
            }
        }

        internal void Append(string text)
        {
            for (int index = 0; index < text.Length; index++)
            {
                Append(text[index]);
            }
        }

        internal void AppendDecimal(long value)
        {
            // The magnitude of long.MinValue does not fit in a long, so it is computed in a ulong.
            ulong magnitude = value < 0 ? (ulong)(-(value + 1)) + 1 : (ulong)value;
            int digitCount = 1;
            for (ulong rest = magnitude / 10; rest != 0; rest /= 10)
            {
                digitCount++;
            }

            int signCount = value < 0 ? 1 : 0;
            if (_length + signCount + digitCount > _buffer.Length)
            {
                return;
            }

            if (signCount != 0)
            {
                Append('-');
            }

            for (int index = _length + digitCount - 1; index >= _length; index--)
            {
                _buffer[index] = (char)('0' + (int)(magnitude % 10));
                magnitude /= 10;
            }

            _length += digitCount;
        }

        internal void AppendHex(uint value)
        {
            const int DigitCount = 8;
            if (_length + DigitCount > _buffer.Length)
            {
                return;
            }

            for (int shift = (DigitCount - 1) * 4; shift >= 0; shift -= 4)
            {
                int digit = (int)((value >> shift) & 0xF);
                _buffer[_length] = (char)(digit < 10 ? '0' + digit : 'A' + (digit - 10));
                _length++;
            }
        }
    }
}
