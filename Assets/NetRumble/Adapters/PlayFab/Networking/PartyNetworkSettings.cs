// The settings of the PlayFab adapter's Party network: network and message sizes, the time limits and the pools.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The settings of the <see cref="PartyNetwork"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Start with the default values, and change a value with its <c>With</c> method,
    /// for example <c>new PartyNetworkSettings().WithMaxPlayers(4)</c>. Each <c>With</c> method checks
    /// its value and returns new settings. So every object of this type is valid, and it never changes.
    /// </para>
    /// <para>
    /// Give every player of a game the same settings.
    /// Make the settings at start-up, because each <c>With</c> method allocates.
    /// </para>
    /// </remarks>
    public sealed class PartyNetworkSettings
    {
        /// <summary>
        /// The default value of <see cref="MaxPlayers"/>. NetRumble's matches have 4 players.
        /// </summary>
        public const int DefaultMaxPlayers = 4;

        /// <summary>
        /// The largest value of <see cref="MaxPlayers"/>: Party's largest number
        /// of devices in a network, <c>c_maxNetworkConfigurationMaxDeviceCount</c>
        /// in the GDK header <c>Party.h</c>, as the PlayFab SDK gives it.
        /// </summary>
        public const int MaxPlayersLimit = PartyConstants.c_maxNetworkConfigurationMaxDeviceCount;

        /// <summary>
        /// The default value of <see cref="MaxMessageBytes"/>. NetRumble's largest message has this size.
        /// </summary>
        public const int DefaultMaxMessageBytes = 16384;

        /// <summary>
        /// The largest value of <see cref="MaxMessageBytes"/>. It is the PlayFab adapter's own limit.
        /// Party cuts a large message into parts and joins them again.
        /// </summary>
        public const int MaxMessageBytesLimit = 65536;

        /// <summary>
        /// The default value of <see cref="OperationTimeout"/>, in seconds.
        /// </summary>
        public const int DefaultOperationTimeoutSeconds = 30;

        /// <summary>
        /// The default value of <see cref="OfflineGracePeriod"/>, in seconds.
        /// Godot NetRumble and MonoGame NetRumble wait 8 seconds.
        /// </summary>
        public const int DefaultOfflineGracePeriodSeconds = 8;

        /// <summary>
        /// The default value of <see cref="MaxOperations"/>.
        /// </summary>
        public const int DefaultMaxOperations = 4;

        /// <summary>
        /// The default value of <see cref="MaxListeners"/>.
        /// </summary>
        public const int DefaultMaxListeners = 4;

        /// <summary>
        /// Makes the settings with the default values.
        /// </summary>
        public PartyNetworkSettings()
        {
            MaxPlayers = DefaultMaxPlayers;
            MaxMessageBytes = DefaultMaxMessageBytes;
            OperationTimeout = TimeSpan.FromSeconds(DefaultOperationTimeoutSeconds);
            OfflineGracePeriod = TimeSpan.FromSeconds(DefaultOfflineGracePeriodSeconds);
            MaxOperations = DefaultMaxOperations;
            MaxListeners = DefaultMaxListeners;
        }

        private PartyNetworkSettings(PartyNetworkSettings source)
        {
            MaxPlayers = source.MaxPlayers;
            MaxMessageBytes = source.MaxMessageBytes;
            OperationTimeout = source.OperationTimeout;
            OfflineGracePeriod = source.OfflineGracePeriod;
            MaxOperations = source.MaxOperations;
            MaxListeners = source.MaxListeners;
        }

        /// <summary>
        /// Gets the largest number of players in a network, the local player included.
        /// </summary>
        /// <remarks>
        /// A network that the local player creates allows this many players, each on one device. The PlayFab adapter
        /// tracks this many players minus one, the remote players, in a table of a fixed size. When a network that
        /// another player created allows more players, the PlayFab adapter does not track the players that do not fit,
        /// and a reliable message from such a player ends the network with
        /// <see cref="NetworkEndReason.ReliableMessageRefused"/>.
        /// </remarks>
        public int MaxPlayers { get; private set; }

        /// <summary>
        /// Gets the largest size of one message, in bytes, in both directions.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter makes one send buffer and one receive buffer of about this size.
        /// A longer message is refused when it is sent. A longer message that arrives is
        /// dropped when it is best effort, and it ends the network when it is reliable.
        /// </remarks>
        public int MaxMessageBytes { get; private set; }

        /// <summary>
        /// Gets the time limit of each create, join and leave.
        /// </summary>
        public TimeSpan OperationTimeout { get; private set; }

        /// <summary>
        /// Gets how long the platform's connectivity hint may say "offline" before the PlayFab adapter leaves the
        /// network.
        /// </summary>
        /// <remarks>
        /// A short drop does not end a match that Party would carry through.
        /// The PlayFab adapter reads the hint once a second while it is in a network, and it reads it once
        /// more before it leaves. NetRumble uses the default of 8 seconds.
        /// </remarks>
        public TimeSpan OfflineGracePeriod { get; private set; }

        /// <summary>
        /// Gets the largest number of live operations: the running ones,
        /// and the ended ones whose handles the game has not released.
        /// </summary>
        /// <remarks>
        /// When no place is free, a new create, join or leave returns <see cref="Runtime.KitErrorCode.PoolFull"/>.
        /// </remarks>
        public int MaxOperations { get; private set; }

        /// <summary>
        /// Gets the largest number of listeners in <see cref="PartyNetwork.Listeners"/>.
        /// </summary>
        public int MaxListeners { get; private set; }

        /// <summary>
        /// Returns new settings with another <see cref="MaxPlayers"/>.
        /// </summary>
        /// <param name="maxPlayers">From 2 to <see cref="MaxPlayersLimit"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPlayers"/>
        /// is outside the range.</exception>
        public PartyNetworkSettings WithMaxPlayers(int maxPlayers)
        {
            CheckRange(
                maxPlayers,
                2,
                MaxPlayersLimit,
                nameof(maxPlayers),
                "The number must be from 2 to PartyNetworkSettings.MaxPlayersLimit.");
            return new PartyNetworkSettings(this) { MaxPlayers = maxPlayers };
        }

        /// <summary>
        /// Returns new settings with another <see cref="MaxMessageBytes"/>.
        /// </summary>
        /// <param name="maxMessageBytes">From 1 to <see cref="MaxMessageBytesLimit"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxMessageBytes"/>
        /// is outside the range.</exception>
        public PartyNetworkSettings WithMaxMessageBytes(int maxMessageBytes)
        {
            CheckRange(
                maxMessageBytes,
                1,
                MaxMessageBytesLimit,
                nameof(maxMessageBytes),
                "The size must be from 1 to PartyNetworkSettings.MaxMessageBytesLimit.");
            return new PartyNetworkSettings(this) { MaxMessageBytes = maxMessageBytes };
        }

        /// <summary>
        /// Returns new settings with another <see cref="OperationTimeout"/>.
        /// </summary>
        /// <param name="operationTimeout">The time limit. It must be more than zero.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationTimeout"/>
        /// is not more than zero.</exception>
        public PartyNetworkSettings WithOperationTimeout(TimeSpan operationTimeout)
        {
            CheckPositive(operationTimeout, nameof(operationTimeout));
            return new PartyNetworkSettings(this) { OperationTimeout = operationTimeout };
        }

        /// <summary>
        /// Returns new settings with another <see cref="OfflineGracePeriod"/>.
        /// </summary>
        /// <param name="offlineGracePeriod">The grace period. It must be more than zero.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="offlineGracePeriod"/>
        /// is not more than zero.</exception>
        public PartyNetworkSettings WithOfflineGracePeriod(TimeSpan offlineGracePeriod)
        {
            CheckPositive(offlineGracePeriod, nameof(offlineGracePeriod));
            return new PartyNetworkSettings(this) { OfflineGracePeriod = offlineGracePeriod };
        }

        /// <summary>
        /// Returns new settings with another <see cref="MaxOperations"/>.
        /// </summary>
        /// <param name="maxOperations">From 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxOperations"/>
        /// is outside the range.</exception>
        public PartyNetworkSettings WithMaxOperations(int maxOperations)
        {
            CheckRange(
                maxOperations,
                1,
                SlotAllocator.MaxCapacity,
                nameof(maxOperations),
                "The number must be from 1 to SlotAllocator.MaxCapacity.");
            return new PartyNetworkSettings(this) { MaxOperations = maxOperations };
        }

        /// <summary>
        /// Returns new settings with another <see cref="MaxListeners"/>.
        /// </summary>
        /// <param name="maxListeners">From 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <returns>The new settings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxListeners"/>
        /// is outside the range.</exception>
        public PartyNetworkSettings WithMaxListeners(int maxListeners)
        {
            CheckRange(
                maxListeners,
                1,
                SlotAllocator.MaxCapacity,
                nameof(maxListeners),
                "The number must be from 1 to SlotAllocator.MaxCapacity.");
            return new PartyNetworkSettings(this) { MaxListeners = maxListeners };
        }

        private static void CheckRange(int value, int smallest, int largest, string parameterName, string message)
        {
            if (value < smallest || value > largest)
            {
                throw new ArgumentOutOfRangeException(parameterName, value, message);
            }
        }

        private static void CheckPositive(TimeSpan value, string parameterName)
        {
            if (value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(parameterName, value, "The time must be more than zero.");
            }
        }
    }
}
