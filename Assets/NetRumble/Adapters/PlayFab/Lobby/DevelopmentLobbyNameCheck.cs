#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// DEVELOPMENT ONLY. A simple lobby name check for development runs. It is not a text check for players.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It allows a name of 1 to <see cref="MaxNameLength"/> printable ASCII characters,
    /// from the space to the tilde, and it refuses every other name. It does not check words.
    /// A game uses its own check, for example the text verification of Xbox services.
    /// </para>
    /// <para>
    /// It exists only in the Editor and in development builds. It keeps no state, and it allocates nothing.
    /// </para>
    /// </remarks>
    public sealed class DevelopmentLobbyNameCheck : ILobbyNameCheck
    {
        /// <summary>
        /// DEVELOPMENT ONLY. The longest name that this check allows.
        /// It is the limit of this check only, not a limit of PlayFab.
        /// </summary>
        public const int MaxNameLength = 32;

        private const char FirstAllowed = ' ';
        private const char LastAllowed = '~';

        /// <inheritdoc/>
        [HotPath]
        public LobbyNameVerdict Check(ReadOnlySpan<char> name)
        {
            if (name.Length == 0 || name.Length > MaxNameLength)
            {
                return LobbyNameVerdict.Refused;
            }

            for (int index = 0; index < name.Length; index++)
            {
                char character = name[index];
                if (character < FirstAllowed || character > LastAllowed)
                {
                    return LobbyNameVerdict.Refused;
                }
            }

            return LobbyNameVerdict.Allowed;
        }
    }
}
#endif
