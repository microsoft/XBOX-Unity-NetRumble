using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The ID of an Xbox user (an XUID), as a fixed-size value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An XUID is a number from 1 up. The default value is 0 and stands for no user.
    /// Another player's XUID is a claim, not proof, until the PlayFab adapter confirms it.
    /// </para>
    /// <para>
    /// A copy allocates nothing. Only <see cref="CopyToString"/> allocates.
    /// </para>
    /// </remarks>
    public readonly struct XboxUserId : IEquatable<XboxUserId>
    {
        /// <summary>
        /// The largest number of decimal digits of an XUID.
        /// </summary>
        public const int MaxDigits = 20;

        private const int DecimalBase = 10;

        private readonly ulong _value;

        private XboxUserId(ulong value)
        {
            _value = value;
        }

        /// <summary>
        /// Gets the number. It is 0 for the default value.
        /// </summary>
        public ulong Value
        {
            [HotPath]
            get => _value;
        }

        /// <summary>
        /// Gets a value that is true for the default value, which stands for no user.
        /// </summary>
        public bool IsEmpty
        {
            [HotPath]
            get => _value == 0;
        }

        /// <summary>
        /// Makes an Xbox user ID from its number, for example from the number that Unity's GDK package gave.
        /// </summary>
        /// <param name="value">The XUID, from 1 up.</param>
        /// <param name="id">The ID, or the default value when the number is 0.</param>
        /// <returns>Success, or <see cref="KitErrorCode.InvalidArgument"/> when the number is 0.</returns>
        [HotPath]
        public static KitResult FromValue(ulong value, out XboxUserId id)
        {
            if (value == 0)
            {
                id = default;
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            id = new XboxUserId(value);
            return KitResult.Success;
        }

        /// <summary>
        /// Makes an Xbox user ID from its decimal text, for example from the text that <see cref="CopyToString"/> made.
        /// </summary>
        /// <param name="text">
        /// 1 to <see cref="MaxDigits"/> ASCII digits, with no sign and no leading zero,
        /// for a number from 1 up to <see cref="ulong.MaxValue"/>.
        /// </param>
        /// <param name="id">The ID, or the default value when the text is not valid.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.TextTooLong"/> when the text has more than
        /// <see cref="MaxDigits"/> characters, or <see cref="KitErrorCode.InvalidText"/> when it is empty,
        /// has another character, starts with a zero, or names a number above <see cref="ulong.MaxValue"/>.
        /// </returns>
        [HotPath]
        public static KitResult FromText(ReadOnlySpan<char> text, out XboxUserId id)
        {
            id = default;
            if (text.Length > MaxDigits)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            // Only the form that CopyToString writes is valid, so one XUID has one text.
            if (text.IsEmpty || text[0] == '0')
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            ulong value = 0;
            for (int index = 0; index < text.Length; index++)
            {
                int digit = text[index] - '0';
                if (digit < 0 || digit >= DecimalBase || value > (ulong.MaxValue - (ulong)digit) / DecimalBase)
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }

                value = (value * DecimalBase) + (ulong)digit;
            }

            id = new XboxUserId(value);
            return KitResult.Success;
        }

        /// <summary>
        /// Tells whether two IDs are equal.
        /// </summary>
        /// <param name="left">The first ID.</param>
        /// <param name="right">The second ID.</param>
        /// <returns>True when the IDs have the same number.</returns>
        [HotPath]
        public static bool operator ==(XboxUserId left, XboxUserId right) => left._value == right._value;

        /// <summary>
        /// Tells whether two IDs differ.
        /// </summary>
        /// <param name="left">The first ID.</param>
        /// <param name="right">The second ID.</param>
        /// <returns>True when the IDs have different numbers.</returns>
        [HotPath]
        public static bool operator !=(XboxUserId left, XboxUserId right) => left._value != right._value;

        /// <summary>
        /// Creates a new string with the decimal digits, for an SDK call that needs a string.
        /// </summary>
        /// <returns>A new string. It is empty for the default value.</returns>
        /// <remarks>
        /// This method allocates a new string, as its name says.
        /// Do not call it on a hot path without an allow-list rule.
        /// </remarks>
        public string CopyToString()
        {
            if (_value == 0)
            {
                return string.Empty;
            }

            Span<char> digits = stackalloc char[MaxDigits];
            int start = MaxDigits;
            ulong remaining = _value;
            do
            {
                start--;
                digits[start] = (char)('0' + (int)(remaining % DecimalBase));
                remaining /= DecimalBase;
            }
            while (remaining != 0);

            return new string(digits.Slice(start));
        }

        /// <summary>
        /// Tells whether this ID equals another ID.
        /// </summary>
        /// <param name="other">The other ID.</param>
        /// <returns>True when the IDs have the same number.</returns>
        [HotPath]
        public bool Equals(XboxUserId other) => _value == other._value;

        /// <summary>
        /// Tells whether this ID equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal ID.</returns>
        [HotPath]
        public override bool Equals(object obj) => obj is XboxUserId other && _value == other._value;

        /// <summary>
        /// Gets a hash code for the ID.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override int GetHashCode() => unchecked((int)_value ^ (int)(_value >> 32));
    }
}
