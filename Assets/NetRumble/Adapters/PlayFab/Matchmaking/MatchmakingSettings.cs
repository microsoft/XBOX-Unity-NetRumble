using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    /// <summary>
    /// The settings of <see cref="PlayerMatchmaking"/>: the number of its operation handles,
    /// and the time limit of the clean-up of a stopped ticket.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Start with the default values, and change a value with its <c>With</c> method, for example <c>new
    /// MatchmakingSettings().WithCleanupTimeLimit(TimeSpan.FromSeconds(10))</c>. Each <c>With</c> method
    /// checks its value and returns new settings. So every object of this type is valid, and it never changes.
    /// </para>
    /// <para>
    /// The time limit of a search is not here: each ticket has its own,
    /// in <see cref="MatchTicketOptions.TimeoutSeconds"/>.
    /// Make the settings at start-up, because each <c>With</c> method allocates.
    /// </para>
    /// </remarks>
    public sealed class MatchmakingSettings
    {
        /// <summary>
        /// The default value of <see cref="MaxOperations"/>.
        /// </summary>
        public const int DefaultMaxOperations = 4;

        /// <summary>
        /// The default value of <see cref="CleanupTimeLimit"/>, in seconds.
        /// Godot NetRumble waits 5 seconds for the answer to a cancel.
        /// </summary>
        public const int DefaultCleanupTimeLimitSeconds = 5;

        /// <summary>
        /// Makes the settings with the default values.
        /// </summary>
        public MatchmakingSettings()
        {
            MaxOperations = DefaultMaxOperations;
            CleanupTimeLimit = TimeSpan.FromSeconds(DefaultCleanupTimeLimitSeconds);
        }

        private MatchmakingSettings(MatchmakingSettings source)
        {
            MaxOperations = source.MaxOperations;
            CleanupTimeLimit = source.CleanupTimeLimit;
        }

        /// <summary>
        /// Gets the largest number of live matchmaking operations:
        /// the running search, and the ended ones whose handles the game has not released.
        /// </summary>
        /// <remarks>
        /// When no place is free, a new ticket returns <see cref="Runtime.KitErrorCode.PoolFull"/>.
        /// The join of a match lobby is an operation of <see cref="Lobby.PlayerLobbies"/>,
        /// so <see cref="Lobby.LobbySettings.MaxOperations"/> counts it.
        /// </remarks>
        public int MaxOperations { get; private set; }

        /// <summary>
        /// Gets the time that PlayFab gets to end a ticket whose search stopped.
        /// </summary>
        /// <remarks>
        /// After this time, the ticket's state becomes
        /// <see cref="MatchTicketState.CleanupOverdue"/>, and the PlayFab adapter logs a warning.
        /// </remarks>
        public TimeSpan CleanupTimeLimit { get; private set; }

        /// <summary>
        /// Returns new settings with another <see cref="MaxOperations"/>.
        /// </summary>
        /// <param name="maxOperations">From 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxOperations"/>
        /// is outside the range.</exception>
        public MatchmakingSettings WithMaxOperations(int maxOperations)
        {
            if (maxOperations < 1 || maxOperations > SlotAllocator.MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxOperations),
                    maxOperations,
                    "The number must be from 1 to SlotAllocator.MaxCapacity.");
            }

            return new MatchmakingSettings(this) { MaxOperations = maxOperations };
        }

        /// <summary>
        /// Returns new settings with another <see cref="CleanupTimeLimit"/>.
        /// </summary>
        /// <param name="cleanupTimeLimit">The time limit. It must be more than zero.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="cleanupTimeLimit"/>
        /// is not more than zero.</exception>
        public MatchmakingSettings WithCleanupTimeLimit(TimeSpan cleanupTimeLimit)
        {
            if (cleanupTimeLimit <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cleanupTimeLimit),
                    cleanupTimeLimit,
                    "The time limit must be more than zero.");
            }

            return new MatchmakingSettings(this) { CleanupTimeLimit = cleanupTimeLimit };
        }
    }
}
