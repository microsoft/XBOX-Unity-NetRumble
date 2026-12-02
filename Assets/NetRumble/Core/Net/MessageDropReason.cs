#nullable enable

namespace NetRumble.Core.Net
{
    /// <summary>Why a received message did not reach the game rules.</summary>
    public enum MessageDropReason : byte
    {
        /// <summary>The message is shorter than the header.</summary>
        TooShort = 1,

        /// <summary>The magic bytes are wrong, so another program sent the message.</summary>
        NotNetRumble = 2,

        /// <summary>The length in the header differs from the bytes that arrived.</summary>
        LengthMismatch = 3,

        /// <summary>The type byte names no message.</summary>
        UnknownType = 4,

        /// <summary>The sender speaks another protocol version.</summary>
        WrongVersion = 5,

        /// <summary>The message type may not come from this sender.</summary>
        WrongSender = 6,

        /// <summary>The sender is not on the roster, and only an identity may come first.</summary>
        NotAdmitted = 7,

        /// <summary>The payload is shorter or longer than the type allows.</summary>
        WrongLength = 8,

        /// <summary>A field failed its check, or bytes were left over.</summary>
        Malformed = 9,

        /// <summary>A world message arrived while no world was listening.</summary>
        NoWorld = 10,
    }
}
