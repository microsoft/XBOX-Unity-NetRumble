using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The PlayFab adapter features that a game turns on in its settings.
    /// </summary>
    /// <remarks>
    /// Each feature reads its own flag when the game starts the feature. Turn on only the features that your game uses.
    /// </remarks>
    [Flags]
    public enum KitFeatures
    {
        /// <summary>
        /// No feature.
        /// </summary>
        None = 0,

        /// <summary>
        /// Sign-in to PlayFab with an Xbox user.
        /// </summary>
        XboxSignIn = 1 << 0,

        /// <summary>
        /// Lobbies.
        /// </summary>
        Lobby = 1 << 2,

        /// <summary>
        /// Matchmaking.
        /// </summary>
        Matchmaking = 1 << 3,

        /// <summary>
        /// PlayFab Party networking.
        /// </summary>
        PartyNetwork = 1 << 4,

        /// <summary>
        /// PlayFab Party voice and text chat.
        /// </summary>
        PartyChat = 1 << 5,

        /// <summary>
        /// PlayFab Party captions and text-to-speech.
        /// </summary>
        PartyAccessibility = 1 << 6,

        /// <summary>
        /// Leaderboards and statistics.
        /// </summary>
        Leaderboards = 1 << 7,

        /// <summary>
        /// PlayFab Game Save.
        /// </summary>
        GameSave = 1 << 8,

        /// <summary>
        /// The signed-in player's PlayFab user data: read and write a value under a key.
        /// </summary>
        PlayerData = 1 << 9,
    }
}
