// The property keys that NetRumble's lobby adapter reads into each view of a lobby.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The property keys that <see cref="PlayFabLobbies"/> reads into each <see cref="LobbyView"/>:
    /// the search keys, the lobby keys and the member keys of NetRumble's lobbies.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The PlayFab adapter reads a lobby's properties one key at a time, and it has no list of the keys
    /// that a lobby holds. So the start-up names the keys of NetRumble's rules once, here.
    /// The adapter also reads each key that this device writes, and the key of the Party descriptor
    /// (<see cref="PartyDescriptor"/>). A property that no key names never shows in a view.
    /// </para>
    /// <para>
    /// The keys are tokens (<see cref="LobbyProperty.IsToken"/>).
    /// The object keeps its own copies, and it never changes.
    /// </para>
    /// </remarks>
    public sealed class LobbyKeys
    {
        /// <summary>
        /// The lobby property that holds the Party network's descriptor, as in Godot NetRumble.
        /// The Party adapter writes it, and only the lobby's members can read it.
        /// </summary>
        public const string PartyDescriptor = "party_descriptor";

        /// <param name="searchKeys">The search keys, such as <c>string_key4</c>.</param>
        /// <param name="lobbyKeys">The keys of the lobby properties.</param>
        /// <param name="memberKeys">The keys of the members' own properties.</param>
        /// <param name="joinCodeKey">
        /// The search key in which the PlayFab adapter keeps a lobby's join code (<c>LobbySettings.JoinCodeKey</c>).
        /// The adapter writes a search property of this key as the join code,
        /// because the PlayFab adapter takes the code only that way.
        /// </param>
        /// <exception cref="ArgumentNullException">A list or the join code key is null.</exception>
        /// <exception cref="ArgumentException">A key is not a token.</exception>
        public LobbyKeys(
            IReadOnlyList<string> searchKeys,
            IReadOnlyList<string> lobbyKeys,
            IReadOnlyList<string> memberKeys,
            string joinCodeKey)
        {
            if (!LobbyProperty.IsToken(joinCodeKey))
            {
                throw new ArgumentException("The join code key is a token.", nameof(joinCodeKey));
            }

            JoinCodeKey = joinCodeKey;
            Search = Copy(searchKeys, nameof(searchKeys));
            Lobby = Copy(lobbyKeys, nameof(lobbyKeys));
            Member = Copy(memberKeys, nameof(memberKeys));
        }

        /// <summary>The search key in which the PlayFab adapter keeps a lobby's join code.</summary>
        public string JoinCodeKey { get; }

        internal string[] Search { get; }

        internal string[] Lobby { get; }

        internal string[] Member { get; }

        private static string[] Copy(IReadOnlyList<string> keys, string parameterName)
        {
            if (keys is null)
            {
                throw new ArgumentNullException(parameterName);
            }

            var copy = new string[keys.Count];

            for (var index = 0; index < copy.Length; index++)
            {
                if (!LobbyProperty.IsToken(keys[index]))
                {
                    throw new ArgumentException("Each key is a token.", parameterName);
                }

                copy[index] = keys[index];
            }

            return copy;
        }
    }
}
