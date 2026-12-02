// Reads the address of an accepted invitation or of a protocol activation once, into a request to join.
// Ported from Godot NetRumble activity_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using NetRumble.Platform.Social;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>Why an address gave no request to join. The value names no part of the address.</summary>
    /// <remarks>Zero is not a problem, so an unset value never reads as one.</remarks>
    public enum JoinAddressProblem : byte
    {
        /// <summary>The address has no connection string and names no player: it asks for no join.</summary>
        NoJoin = 1,

        /// <summary>
        /// The address names a player by a value that is not an Xbox user ID of 1 to 20 decimal digits.
        /// </summary>
        NotAPlayerId = 2,
    }

    /// <summary>
    /// Reads the address of an accepted invitation or of a protocol activation once, into a request to join:
    /// the connection string of the match when the address carries one, else the player whose match the address names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The query.</b> The keys are read without case, because the platform spells them in camel case, and the first
    /// one of a key counts. A value is all that follows the key's first <c>=</c>, so the padding of a base64 key stays.
    /// </para>
    /// <para>
    /// <b>One decode.</b> Each value is percent-decoded once, on its UTF-8 bytes. A <c>+</c> stays a <c>+</c>, the hex
    /// digits count in either case, and a <c>%</c> that starts no valid escape stays as it is written. A lobby's
    /// connection string needs every byte, so nothing decodes it a second time.
    /// </para>
    /// <para>
    /// <b>The player.</b> Only the keys of the player whose match the address points at count. The keys that name the
    /// local player are never read, so the game never looks up the session that the player wants to leave.
    /// </para>
    /// <para>
    /// <b>Privacy.</b> The address holds a way into a match and IDs that name players. Nothing here writes or keeps it,
    /// and a problem names no part of it.
    /// </para>
    /// </remarks>
    public static class JoinAddress
    {
        private static readonly string[] ConnectionStringKeys = { "connectionstring", "connection_string" };

        // The player whose match the address points at: the sender of an invitation, or the player whom a join follows.
        private static readonly string[] PlayerKeys =
            { "sender", "senderxuid", "sender_xuid", "joineexuid", "joinee_xuid" };

        /// <summary>
        /// Reads one address. True, with the request, when the address carries a connection string or names a player by
        /// a valid Xbox user ID; else false, with the problem.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a kind of request.</exception>
        public static bool TryRead(
            JoinRequestKind kind,
            string? address,
            out JoinRequest request,
            out JoinAddressProblem problem)
        {
            if (kind < JoinRequestKind.AcceptedInvitation || kind > JoinRequestKind.FriendList)
            {
                throw new ArgumentOutOfRangeException(nameof(kind), "Not a kind of request to join.");
            }

            request = default;
            problem = JoinAddressProblem.NoJoin;
            var fields = QueryFields(address);

            foreach (var key in ConnectionStringKeys)
            {
                if (fields.TryGetValue(key, out var connectionString) && connectionString.Length > 0)
                {
                    request = JoinRequest.WithConnectionString(kind, connectionString);
                    problem = default;
                    return true;
                }
            }

            foreach (var key in PlayerKeys)
            {
                if (!fields.TryGetValue(key, out var player) || player.Length == 0)
                {
                    continue;
                }

                if (JoinRequest.IsXboxUserId(player))
                {
                    request = JoinRequest.ForFriend(kind, player);
                    problem = default;
                    return true;
                }

                problem = JoinAddressProblem.NotAPlayerId;
            }

            return false;
        }

        // The query of the address, with each key in lower case and
        // each value decoded once. The first one of a key counts.
        private static Dictionary<string, string> QueryFields(string? address)
        {
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            var queryStart = address?.IndexOf('?') ?? -1;

            if (address is null || queryStart < 0)
            {
                return fields;
            }

            foreach (var pair in address.Substring(queryStart + 1).Split('&'))
            {
                var equals = pair.IndexOf('=');

                if (equals <= 0)
                {
                    continue;
                }

                var key = pair.Substring(0, equals).Trim().ToLowerInvariant();

                if (!fields.ContainsKey(key))
                {
                    fields.Add(key, PercentDecode(pair.Substring(equals + 1)).Trim());
                }
            }

            return fields;
        }

        // One pass of percent decoding on the UTF-8 bytes, so a multi-byte escape comes back as one character.
        private static string PercentDecode(string value)
        {
            if (value.IndexOf('%') < 0)
            {
                return value;
            }

            var source = Encoding.UTF8.GetBytes(value);
            var decoded = new byte[source.Length];
            var count = 0;

            for (var index = 0; index < source.Length; index++)
            {
                var current = source[index];

                if (current == (byte)'%' && index + 2 < source.Length)
                {
                    var high = HexValue(source[index + 1]);
                    var low = HexValue(source[index + 2]);

                    if (high >= 0 && low >= 0)
                    {
                        decoded[count++] = (byte)((high * 16) + low);
                        index += 2;
                        continue;
                    }
                }

                decoded[count++] = current;
            }

            return Encoding.UTF8.GetString(decoded, 0, count);
        }

        private static int HexValue(byte digit)
        {
            if (digit >= (byte)'0' && digit <= (byte)'9')
            {
                return digit - '0';
            }

            if (digit >= (byte)'A' && digit <= (byte)'F')
            {
                return digit - 'A' + 10;
            }

            if (digit >= (byte)'a' && digit <= (byte)'f')
            {
                return digit - 'a' + 10;
            }

            return -1;
        }
    }
}
