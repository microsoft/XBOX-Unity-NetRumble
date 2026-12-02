// The frame of each message in the PlayFab adapter's Party network: one byte in front says what the message holds.
// The PlayFab adapter sends messages of its own in the same network as the game, such as the claim of the local
// player's Xbox user ID. The game never sees the frame: it sends and receives only its own bytes.

using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Networking
{
    internal static class NetworkMessageFrame
    {
        // The size of the frame in front of each message.
        internal const int HeaderBytes = 1;

        // A message of the game. The game's bytes follow the header.
        internal const byte GameMessage = 1;

        // The claim of the sender's Xbox user ID.
        // Another player trusts it only after the Party owner checked it with PlayFab.
        internal const byte XboxIdClaim = 2;

        // A claim holds the header and the 64 bits of the Xbox user ID, in little-endian order.
        internal const int XboxIdClaimBytes = HeaderBytes + XboxIdBytes;

        private const int XboxIdBytes = 8;
        private const int BitsPerByte = 8;

        // Writes a claim of an Xbox user ID at the start of a buffer with room for XboxIdClaimBytes.
        [HotPath]
        internal static void WriteXboxIdClaim(byte[] buffer, XboxUserId xboxUserId)
        {
            buffer[0] = XboxIdClaim;
            ulong value = xboxUserId.Value;
            for (int index = 0; index < XboxIdBytes; index++)
            {
                buffer[HeaderBytes + index] = (byte)(value >> (BitsPerByte * index));
            }
        }

        // Reads a claim that a remote player sent. False for a message of another length, and for the empty ID 0.
        [HotPath]
        internal static bool TryReadXboxIdClaim(byte[] buffer, int length, out XboxUserId xboxUserId)
        {
            xboxUserId = default;
            if (length != XboxIdClaimBytes)
            {
                return false;
            }

            ulong value = 0;
            for (int index = XboxIdBytes - 1; index >= 0; index--)
            {
                value = (value << BitsPerByte) | buffer[HeaderBytes + index];
            }

            return XboxUserId.FromValue(value, out xboxUserId).Succeeded;
        }
    }
}
