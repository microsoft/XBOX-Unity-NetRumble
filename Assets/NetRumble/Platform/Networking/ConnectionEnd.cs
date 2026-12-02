// Why a match connection ended or could not start, as a value that the game words for the player.
// Ported from Godot NetRumble net_manager.gd and main.gd:
// the ends after a lost connection and after a suspend.
#nullable enable

namespace NetRumble.Platform.Networking
{
    /// <summary>Why a match connection ended, or why it could not start.</summary>
    /// <remarks>
    /// The game shows the player one message for each reason, from its string table, so a
    /// transport passes this value and no text. Zero is not a reason, so an unset value never
    /// reads as one.
    /// </remarks>
    public enum ConnectionEndReason : byte
    {
        /// <summary>The host left the match.</summary>
        HostLeft = 1,

        /// <summary>This device could not connect to the host.</summary>
        CouldNotConnect = 2,

        /// <summary>
        /// The connection was lost: the host went quiet, the host removed this player, or the
        /// connection broke a rule of the transport.
        /// </summary>
        Lost = 3,

        /// <summary>The network under the match failed.</summary>
        Failed = 4,

        /// <summary>This device could not open a network port for the match.</summary>
        NoPort = 5,

        /// <summary>
        /// The device stayed surely offline for longer than the grace of an established session, so
        /// the network under the match ended.
        /// </summary>
        ConnectivityLost = 6,

        /// <summary>
        /// The game was suspended, and the network under the match ended with it. The game shows
        /// its own notice after the resume, so this end has no message of its own.
        /// </summary>
        Suspended = 7,
    }

    /// <summary>
    /// The end of a match connection, or the reason that it could not start: a reason that the
    /// game words for the player, and raw detail for the log.
    /// </summary>
    public readonly struct ConnectionEnd
    {
        private readonly string? _diagnostics;

        /// <param name="reason">Why the connection ended.</param>
        /// <param name="diagnostics">Raw detail for the log, such as the transport's own reason.</param>
        public ConnectionEnd(ConnectionEndReason reason, string diagnostics)
            : this(reason, diagnostics, false, 0, false)
        {
        }

        public ConnectionEnd(
            ConnectionEndReason reason,
            string diagnostics,
            bool hasFailureCode,
            uint failureCode,
            bool failureWasDisconnected)
        {
            Reason = reason;
            _diagnostics = diagnostics;
            HasFailureCode = hasFailureCode;
            FailureCode = hasFailureCode ? failureCode : 0;
            FailureWasDisconnected = hasFailureCode && failureWasDisconnected;
        }

        /// <summary>Why the connection ended. The game words it for the player.</summary>
        public ConnectionEndReason Reason { get; }

        public bool HasFailureCode { get; }

        public uint FailureCode { get; }

        public bool FailureWasDisconnected { get; }

        /// <summary>Raw detail for the log only. Never branch on it, and never show it to a player.</summary>
        public string Diagnostics => _diagnostics ?? string.Empty;

        /// <summary>
        /// The end as one log line: the reason, then the raw detail, which loses its control
        /// characters first.
        /// </summary>
        public override string ToString() => $"{Reason} [{LogText.WithoutControlCharacters(Diagnostics)}]";
    }
}
