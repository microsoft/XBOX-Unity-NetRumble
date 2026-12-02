// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/PlatformResult.cs at ff49202 (MIT).
#nullable enable

using System;

namespace NetRumble.Platform
{
    /// <summary>
    /// Outcome of a platform call.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Deliberately <i>not</i> an HRESULT. Native error codes are provider-specific, so
    /// exposing them would leak the GDK ABI into game code. Game code branches on
    /// <see cref="Status"/>; <see cref="Diagnostics"/> carries the raw detail for logs
    /// only.
    /// </para>
    /// <para>
    /// A result carries no text for the player. The screens word each status from the game's
    /// string table, so that all the words are in one place and can be translated.
    /// </para>
    /// <para>
    /// This mirrors the Godot port's policy (<c>scripts/autoload/services.gd</c>): only
    /// multiplayer failures are fatal to the operation the player asked for. Everything
    /// else degrades to an empty result and a warning.
    /// </para>
    /// </remarks>
    public readonly struct PlatformResult : IEquatable<PlatformResult>
    {
        private PlatformResult(PlatformStatus status, string? diagnostics)
        {
            Status = status;
            Diagnostics = diagnostics;
        }

        public PlatformStatus Status { get; }

        /// <summary>
        /// Provider-specific detail (an HRESULT string, an SDK error name). For logging
        /// and the debug overlay only - never branch on this and never show it to players.
        /// </summary>
        public string? Diagnostics { get; }

        public bool Succeeded => Status == PlatformStatus.Ok;

        public bool Failed => Status != PlatformStatus.Ok;

        /// <summary>True when the user cancelled, which the UI must not treat as an error.</summary>
        public bool WasCanceled => Status == PlatformStatus.Canceled;

        public static PlatformResult Ok() => new PlatformResult(PlatformStatus.Ok, null);

        public static PlatformResult Canceled() => new PlatformResult(PlatformStatus.Canceled, null);

        public static PlatformResult Unavailable() => new PlatformResult(PlatformStatus.Unavailable, null);

        /// <summary>A failed call. An Ok status becomes Failed, because a failure is never Ok.</summary>
        public static PlatformResult Fail(PlatformStatus status, string? diagnostics = null)
            => new PlatformResult(status == PlatformStatus.Ok ? PlatformStatus.Failed : status, diagnostics);

        public static bool operator ==(PlatformResult left, PlatformResult right) => left.Equals(right);

        public static bool operator !=(PlatformResult left, PlatformResult right) => !left.Equals(right);

        public bool Equals(PlatformResult other)
            => Status == other.Status
                && string.Equals(Diagnostics, other.Diagnostics, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is PlatformResult other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Status, Diagnostics);

        /// <summary>
        /// The result as one log line: the status, then the raw detail. The detail can hold text
        /// from a service, so its control characters become spaces before it reaches the log.
        /// </summary>
        public override string ToString()
            => Diagnostics is null ? Status.ToString() : $"{Status} [{LogText.WithoutControlCharacters(Diagnostics)}]";
    }

    public enum PlatformStatus
    {
        Ok = 0,

        /// <summary>The user dismissed a platform UI. Not an error; do not show a dialog.</summary>
        Canceled,

        /// <summary>The provider does not implement this capability at all.</summary>
        Unavailable,

        /// <summary>The call needs a signed-in user and there isn't one.</summary>
        NotSignedIn,

        /// <summary>The account lacks the required privilege.</summary>
        NoPrivilege,

        /// <summary>Network unreachable or the service is down.</summary>
        NetworkFailure,

        /// <summary>The operation ran out of time.</summary>
        TimedOut,

        /// <summary>
        /// The platform has no identity for the game's title, so it cannot sign a player in. On
        /// PC, the identity comes from the MicrosoftGame.config file in the game's folder. Its
        /// identity, title ID and MSA app ID must match the title's product. Registration only
        /// adds the game's icons to Start and the desktop.
        /// </summary>
        NoPackageIdentity,

        /// <summary>The device is not in the sandbox of the game's title.</summary>
        WrongSandbox,

        /// <summary>Anything else.</summary>
        Failed,
    }
}
