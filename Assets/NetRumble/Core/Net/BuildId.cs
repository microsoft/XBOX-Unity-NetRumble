#nullable enable

using System;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The build of the game, as the handshake and the lobby's search properties carry it.
    /// A player who is refused for a version mismatch can report it.
    /// </summary>
    /// <remarks>
    /// The Unity layer reads the build from the player build and creates this value once.
    /// The game rules never read it from the engine. Only the protocol version decides
    /// whether two builds can play together; the build ID only tells people which build it
    /// was.
    /// </remarks>
    public readonly struct BuildId : IEquatable<BuildId>
    {
        /// <summary>The longest build ID, in characters.</summary>
        public const int MaxLength = 32;

        private readonly string? _value;

        private BuildId(string value) => _value = value;

        /// <summary>The build ID text, or an empty string for a missing build ID.</summary>
        public string Value => _value ?? string.Empty;

        /// <summary>True for a missing build ID.</summary>
        public bool IsEmpty => string.IsNullOrEmpty(_value);

        public static bool operator ==(BuildId left, BuildId right) => left.Equals(right);

        public static bool operator !=(BuildId left, BuildId right) => !left.Equals(right);

        /// <summary>
        /// Creates a build ID from 1 to <see cref="MaxLength"/> characters. Letters, digits,
        /// and the characters <c>. _ + -</c> are allowed, so the value is safe in a lobby
        /// property and in a log line (<see cref="LobbyProperty.IsToken"/>).
        /// </summary>
        public static bool TryCreate(string? text, out BuildId buildId)
        {
            buildId = default;

            if (!LobbyProperty.IsToken(text) || text!.Length > MaxLength)
            {
                return false;
            }

            buildId = new BuildId(text);
            return true;
        }

        public bool Equals(BuildId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is BuildId other && Equals(other);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

        public override string ToString() => Value;
    }
}
