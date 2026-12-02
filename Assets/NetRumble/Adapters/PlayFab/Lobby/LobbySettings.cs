using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The settings of <see cref="PlayerLobbies"/>: its sizes, its time limit and its search keys.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Start with the default values, and change a value with its <c>With</c> method, for example
    /// <c>new LobbySettings().WithMaxMembers(4)</c>. Each <c>With</c> method checks its value and returns new settings.
    /// So every object of this type is valid, and it never changes.
    /// </para>
    /// <para>
    /// The limits that come from PlayFab use the values of the PlayFab SDK, so they stay in one place.
    /// Make the settings at start-up, because each <c>With</c> method allocates.
    /// </para>
    /// </remarks>
    public sealed class LobbySettings
    {
        /// <summary>
        /// The default value of <see cref="MaxLobbies"/>. Two lobbies let a
        /// matchmaking group join its match lobby before it leaves its group lobby.
        /// </summary>
        public const int DefaultMaxLobbies = 2;

        /// <summary>
        /// The largest value of <see cref="MaxLobbies"/>. It is the PlayFab adapter's own limit.
        /// </summary>
        public const int MaxLobbiesLimit = 8;

        /// <summary>
        /// The default value of <see cref="MaxMembers"/>.
        /// </summary>
        public const int DefaultMaxMembers = 16;

        /// <summary>
        /// The smallest number of members that PlayFab allows in a lobby.
        /// </summary>
        public const int MinMembersLimit = (int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxMemberCountLowerLimit;

        /// <summary>
        /// The largest number of members that PlayFab allows in a lobby.
        /// </summary>
        public const int MaxMembersLimit = (int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxMemberCountUpperLimit;

        /// <summary>
        /// The default value of <see cref="MaxSearchResults"/>.
        /// </summary>
        public const int DefaultMaxSearchResults = 10;

        /// <summary>
        /// The largest number of search results that PlayFab gives to a player.
        /// </summary>
        public const int MaxSearchResultsLimit =
            (int)PFMultiplayer.PlayFabMultiplayer.LobbyClientRequestedSearchResultCountUpperLimit;

        /// <summary>
        /// The default value of <see cref="MaxOperations"/>.
        /// </summary>
        public const int DefaultMaxOperations = 16;

        /// <summary>
        /// The default value of <see cref="MaxListeners"/>.
        /// </summary>
        public const int DefaultMaxListeners = 4;

        /// <summary>
        /// The default value of <see cref="OperationTimeout"/>, in seconds.
        /// </summary>
        public const int DefaultOperationTimeoutSeconds = 30;

        /// <summary>
        /// The default value of <see cref="JoinCodeKey"/>. Godot NetRumble keeps its join code in this search key.
        /// </summary>
        public const string DefaultJoinCodeKey = "string_key1";

        /// <summary>
        /// Makes the settings with the default values. Lobby names are off.
        /// </summary>
        public LobbySettings()
        {
            MaxLobbies = DefaultMaxLobbies;
            MaxMembers = DefaultMaxMembers;
            MaxSearchResults = DefaultMaxSearchResults;
            MaxOperations = DefaultMaxOperations;
            MaxListeners = DefaultMaxListeners;
            OperationTimeout = TimeSpan.FromSeconds(DefaultOperationTimeoutSeconds);
            JoinCodeKey = DefaultJoinCodeKey;
        }

        private LobbySettings(LobbySettings source)
        {
            MaxLobbies = source.MaxLobbies;
            MaxMembers = source.MaxMembers;
            MaxSearchResults = source.MaxSearchResults;
            MaxOperations = source.MaxOperations;
            MaxListeners = source.MaxListeners;
            OperationTimeout = source.OperationTimeout;
            JoinCodeKey = source.JoinCodeKey;
            NameKey = source.NameKey;
        }

        /// <summary>
        /// Gets the largest number of lobbies that the local player can be in at once,
        /// also lobbies that the PlayFab adapter creates, joins or leaves.
        /// </summary>
        public int MaxLobbies { get; private set; }

        /// <summary>
        /// Gets the largest number of members that the PlayFab adapter tracks in each lobby.
        /// </summary>
        /// <remarks>
        /// A new lobby can have at most this many members. The PlayFab adapter leaves a joined lobby that allows more
        /// members, and the join ends with <see cref="Runtime.KitErrorCode.PoolFull"/>.
        /// </remarks>
        public int MaxMembers { get; private set; }

        /// <summary>
        /// Gets the largest number of lobbies that a search keeps.
        /// </summary>
        public int MaxSearchResults { get; private set; }

        /// <summary>
        /// Gets the largest number of live lobby operations: the running ones,
        /// and the ended ones whose handles the game has not released.
        /// </summary>
        /// <remarks>
        /// When no place is free, a new command returns <see cref="Runtime.KitErrorCode.PoolFull"/>.
        /// </remarks>
        public int MaxOperations { get; private set; }

        /// <summary>
        /// Gets the largest number of listeners in <see cref="PlayerLobbies.Listeners"/>.
        /// </summary>
        public int MaxListeners { get; private set; }

        /// <summary>
        /// Gets the time limit of each lobby operation.
        /// </summary>
        public TimeSpan OperationTimeout { get; private set; }

        /// <summary>
        /// Gets the search key that holds the join code of a lobby.
        /// </summary>
        /// <remarks>
        /// Every player can read search properties, so other players can find a lobby by its code.
        /// </remarks>
        public string JoinCodeKey { get; private set; }

        /// <summary>
        /// Gets the search key that holds the name of a lobby, or null when lobbies have no names.
        /// </summary>
        /// <remarks>
        /// A name is text from a player. The PlayFab adapter sends it and shows it
        /// only after the game's <see cref="ILobbyNameCheck"/> allows it.
        /// </remarks>
        public string NameKey { get; private set; }

        /// <summary>
        /// Returns new settings with another <see cref="MaxLobbies"/>.
        /// </summary>
        /// <param name="maxLobbies">From 1 to <see cref="MaxLobbiesLimit"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLobbies"/>
        /// is outside the range.</exception>
        public LobbySettings WithMaxLobbies(int maxLobbies)
        {
            CheckRange(
                maxLobbies,
                1,
                MaxLobbiesLimit,
                nameof(maxLobbies),
                "The number must be from 1 to LobbySettings.MaxLobbiesLimit.");
            return new LobbySettings(this) { MaxLobbies = maxLobbies };
        }

        /// <summary>
        /// Returns new settings with another <see cref="MaxMembers"/>.
        /// </summary>
        /// <param name="maxMembers">From <see cref="MinMembersLimit"/> to <see cref="MaxMembersLimit"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxMembers"/>
        /// is outside the range.</exception>
        public LobbySettings WithMaxMembers(int maxMembers)
        {
            CheckRange(
                maxMembers,
                MinMembersLimit,
                MaxMembersLimit,
                nameof(maxMembers),
                "The number must be from LobbySettings.MinMembersLimit to LobbySettings.MaxMembersLimit.");
            return new LobbySettings(this) { MaxMembers = maxMembers };
        }

        /// <summary>
        /// Returns new settings with another <see cref="MaxSearchResults"/>.
        /// </summary>
        /// <param name="maxSearchResults">From 1 to <see cref="MaxSearchResultsLimit"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxSearchResults"/>
        /// is outside the range.</exception>
        public LobbySettings WithMaxSearchResults(int maxSearchResults)
        {
            CheckRange(
                maxSearchResults,
                1,
                MaxSearchResultsLimit,
                nameof(maxSearchResults),
                "The number must be from 1 to LobbySettings.MaxSearchResultsLimit.");
            return new LobbySettings(this) { MaxSearchResults = maxSearchResults };
        }

        /// <summary>
        /// Returns new settings with another <see cref="MaxOperations"/>.
        /// </summary>
        /// <param name="maxOperations">From 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxOperations"/>
        /// is outside the range.</exception>
        public LobbySettings WithMaxOperations(int maxOperations)
        {
            CheckRange(
                maxOperations,
                1,
                SlotAllocator.MaxCapacity,
                nameof(maxOperations),
                "The number must be from 1 to SlotAllocator.MaxCapacity.");
            return new LobbySettings(this) { MaxOperations = maxOperations };
        }

        /// <summary>
        /// Returns new settings with another <see cref="MaxListeners"/>.
        /// </summary>
        /// <param name="maxListeners">From 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxListeners"/>
        /// is outside the range.</exception>
        public LobbySettings WithMaxListeners(int maxListeners)
        {
            CheckRange(
                maxListeners,
                1,
                SlotAllocator.MaxCapacity,
                nameof(maxListeners),
                "The number must be from 1 to SlotAllocator.MaxCapacity.");
            return new LobbySettings(this) { MaxListeners = maxListeners };
        }

        /// <summary>
        /// Returns new settings with another <see cref="OperationTimeout"/>.
        /// </summary>
        /// <param name="operationTimeout">The time limit. It must be more than zero.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationTimeout"/>
        /// is not more than zero.</exception>
        public LobbySettings WithOperationTimeout(TimeSpan operationTimeout)
        {
            if (operationTimeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(operationTimeout),
                    operationTimeout,
                    "The time limit must be more than zero.");
            }

            return new LobbySettings(this) { OperationTimeout = operationTimeout };
        }

        /// <summary>
        /// Returns new settings with another <see cref="JoinCodeKey"/>.
        /// </summary>
        /// <param name="joinCodeKey">A string search key,
        /// such as <c>string_key1</c>, that is not <see cref="NameKey"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentException"><paramref name="joinCodeKey"/>
        /// is not a string search key, or it is the name key.</exception>
        public LobbySettings WithJoinCodeKey(string joinCodeKey)
        {
            if (!LobbySearchKeys.IsStringKey(joinCodeKey) || string.Equals(joinCodeKey, NameKey))
            {
                throw new ArgumentException(
                    "The join code key must be a string search key, such as string_key1, that is not the name key.",
                    nameof(joinCodeKey));
            }

            return new LobbySettings(this) { JoinCodeKey = joinCodeKey };
        }

        /// <summary>
        /// Returns new settings with another <see cref="NameKey"/>.
        /// </summary>
        /// <param name="nameKey">Null for lobbies without names,
        /// or a string search key that is not <see cref="JoinCodeKey"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentException"><paramref name="nameKey"/> is
        /// not a string search key, or it is the join code key.</exception>
        public LobbySettings WithNameKey(string nameKey)
        {
            if (nameKey != null && (!LobbySearchKeys.IsStringKey(nameKey) || string.Equals(nameKey, JoinCodeKey)))
            {
                throw new ArgumentException(
                    "The name key must be null, or a string search key that is not the join code key.",
                    nameof(nameKey));
            }

            return new LobbySettings(this) { NameKey = nameKey };
        }

        private static void CheckRange(int value, int smallest, int largest, string parameterName, string message)
        {
            if (value < smallest || value > largest)
            {
                throw new ArgumentOutOfRangeException(parameterName, value, message);
            }
        }
    }
}
