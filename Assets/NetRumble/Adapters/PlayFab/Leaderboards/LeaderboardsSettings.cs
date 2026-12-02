using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    /// <summary>
    /// The settings of the <see cref="PlayerLeaderboards"/>:
    /// the sizes of their tables, and the time limit of their operations.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game makes the settings and gives them to <see cref="PlayerLeaderboards.Create"/>.
    /// The settings asset of the PlayFab adapter does not hold these values.
    /// The constructor checks each value, so every object of this type is valid.
    /// </para>
    /// <para>
    /// The leaderboards make their tables with these sizes when the game creates them, and a full table never grows.
    /// </para>
    /// </remarks>
    public sealed class LeaderboardsSettings
    {
        /// <summary>
        /// The default value of <see cref="OperationCapacity"/>.
        /// </summary>
        public const int DefaultOperationCapacity = 8;

        /// <summary>
        /// The default value of <see cref="CallCapacity"/>.
        /// </summary>
        public const int DefaultCallCapacity = 4;

        /// <summary>
        /// The default value of <see cref="OperationTimeout"/>, in seconds.
        /// </summary>
        public const int DefaultOperationTimeoutSeconds = 30;

        /// <summary>
        /// Makes the settings.
        /// </summary>
        /// <param name="operationCapacity">The value of <see cref="OperationCapacity"/>,
        /// from 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <param name="callCapacity">The value of <see cref="CallCapacity"/>,
        /// from 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <param name="operationTimeout">The value of <see cref="OperationTimeout"/>.
        /// It must be more than zero.</param>
        /// <exception cref="ArgumentOutOfRangeException">A value is outside its range.</exception>
        public LeaderboardsSettings(int operationCapacity, int callCapacity, TimeSpan operationTimeout)
        {
            if (operationCapacity < 1 || operationCapacity > SlotAllocator.MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(operationCapacity),
                    operationCapacity,
                    "The capacity must be from 1 to SlotAllocator.MaxCapacity.");
            }

            if (callCapacity < 1 || callCapacity > SlotAllocator.MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(callCapacity),
                    callCapacity,
                    "The capacity must be from 1 to SlotAllocator.MaxCapacity.");
            }

            if (operationTimeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(operationTimeout),
                    operationTimeout,
                    "The time limit must be more than zero.");
            }

            OperationCapacity = operationCapacity;
            CallCapacity = callCapacity;
            OperationTimeout = operationTimeout;
        }

        /// <summary>
        /// Gets the largest number of live operations of the leaderboards:
        /// submits and reads whose handles the game has not released.
        /// </summary>
        /// <remarks>
        /// When the table is full, a new submit or read returns <see cref="Runtime.KitErrorCode.PoolFull"/>.
        /// </remarks>
        public int OperationCapacity { get; }

        /// <summary>
        /// Gets the largest number of PlayFab calls of each kind, submits and reads, that can run at once.
        /// </summary>
        /// <remarks>
        /// The PlayFab SDK cannot cancel a call. So a call keeps its place after its operation ends,
        /// for example by a cancel, until PlayFab answers. When all places of a kind are taken,
        /// a new command of that kind returns <see cref="Runtime.KitErrorCode.PoolFull"/>.
        /// </remarks>
        public int CallCapacity { get; }

        /// <summary>
        /// Gets the time limit of each submit and each read.
        /// </summary>
        public TimeSpan OperationTimeout { get; }
    }
}
