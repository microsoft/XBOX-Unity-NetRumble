// Reads a confirmed Xbox user ID from its decimal text, for the GDK calls that take the number.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>Reads a confirmed Xbox user ID from its decimal text, for the GDK calls that take the number.</summary>
    /// <remarks>
    /// The seams of NetRumble carry a confirmed ID as text, so the adapters read the number at their edge.
    /// </remarks>
    internal static class XboxUserIdText
    {
        /// <summary>
        /// The number of <paramref name="text"/>: digits only, not 0, and at most the largest unsigned 64-bit number.
        /// </summary>
        /// <param name="text">The decimal text of the ID.</param>
        /// <param name="parameterName">The name of the caller's parameter, for the exception.</param>
        /// <exception cref="ArgumentException">The text is not such a number.
        /// The message holds no part of the text.</exception>
        public static ulong Parse(string text, string parameterName)
        {
            if (text is null)
            {
                throw new ArgumentNullException(parameterName);
            }

            // Digits only: no sign, no space and no group separator.
            if (!ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var xboxUserId)
                || xboxUserId == 0)
            {
                throw new ArgumentException(
                    "An Xbox user ID is a decimal number from 1 to 18446744073709551615.",
                    parameterName);
            }

            return xboxUserId;
        }
    }
}
