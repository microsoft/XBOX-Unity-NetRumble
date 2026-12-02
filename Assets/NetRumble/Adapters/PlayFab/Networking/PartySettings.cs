using System;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The settings of the <see cref="PartyOwner"/>.
    /// </summary>
    /// <remarks>
    /// The settings asset gives these values.
    /// The constructor checks each value, so every object of this type is valid.
    /// </remarks>
    public sealed class PartySettings
    {
        /// <summary>
        /// The default value of <see cref="MaxRemoteChatPlayers"/>.
        /// </summary>
        public const int DefaultMaxRemoteChatPlayers = 15;

        /// <summary>
        /// The largest value of <see cref="MaxRemoteChatPlayers"/>.
        /// </summary>
        public const int MaxRemoteChatPlayersLimit = 63;

        /// <summary>
        /// The default value of <see cref="OperationTimeout"/>, in seconds.
        /// </summary>
        public const int DefaultOperationTimeoutSeconds = 30;

        /// <summary>
        /// Makes the settings.
        /// </summary>
        /// <param name="maxRemoteChatPlayers">The value of <see cref="MaxRemoteChatPlayers"/>,
        /// from 1 to <see cref="MaxRemoteChatPlayersLimit"/>.</param>
        /// <param name="operationTimeout">The value of <see cref="OperationTimeout"/>.
        /// It must be more than zero.</param>
        /// <exception cref="ArgumentOutOfRangeException">A value is outside its range.</exception>
        public PartySettings(int maxRemoteChatPlayers, TimeSpan operationTimeout)
        {
            if (maxRemoteChatPlayers < 1 || maxRemoteChatPlayers > MaxRemoteChatPlayersLimit)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxRemoteChatPlayers),
                    maxRemoteChatPlayers,
                    "The number must be from 1 to PartySettings.MaxRemoteChatPlayersLimit.");
            }

            if (operationTimeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(operationTimeout),
                    operationTimeout,
                    "The time limit must be more than zero.");
            }

            MaxRemoteChatPlayers = maxRemoteChatPlayers;
            OperationTimeout = operationTimeout;
        }

        /// <summary>
        /// Gets the largest number of remote chat players that the PlayFab adapter tracks at once.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter sets chat permissions only for the players that it tracks.
        /// Chat with a player who joins when all places are in use stays off, because Party allows no chat by default.
        /// </remarks>
        public int MaxRemoteChatPlayers { get; }

        /// <summary>
        /// Gets the time limit of each Party owner operation, and of each Xbox ID check and privacy check.
        /// </summary>
        public TimeSpan OperationTimeout { get; }
    }
}
