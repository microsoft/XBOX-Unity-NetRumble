// Ported from Godot NetRumble game_save_service.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Storage
{
    /// <summary>How a save call ended, with the statuses of Godot's save service.</summary>
    /// <remarks>Zero is not a status, so an unset result never reads as Ok.</remarks>
    public enum SaveStatus : byte
    {
        /// <summary>The call worked. A read holds the payload.</summary>
        Ok = 1,

        /// <summary>A read found no save. The game uses the default values.</summary>
        Missing = 2,

        /// <summary>
        /// The call failed. The game offers Retry and Back, and never play without saves.
        /// </summary>
        Failed = 3,

        /// <summary>
        /// The saves are no longer bound to the player: a sign-out, a user change or a resume
        /// released them. The game drops the result.
        /// </summary>
        Stale = 4,
    }

    /// <summary>The result of a save call: its status, a reason, and the payload of a read.</summary>
    public readonly struct SaveResult
    {
        private const string NoLongerReadyText = "The save account is no longer ready.";

        private const string AbandonedText = "Save preparation was abandoned.";

        private readonly string? _reason;
        private readonly string? _diagnostics;
        private readonly byte[]? _payload;

        private SaveResult(SaveStatus status, string? reason, string? diagnostics, byte[]? payload)
        {
            Status = status;
            _reason = reason;
            _diagnostics = diagnostics;
            _payload = payload;
        }

        public SaveStatus Status { get; }

        /// <summary>The text that tells the player what failed. Empty for Ok and Missing.</summary>
        public string Reason => _reason ?? string.Empty;

        /// <summary>Detail for logs only. Never branch on it, and never show it to a player.</summary>
        public string Diagnostics => _diagnostics ?? string.Empty;

        /// <summary>The bytes of an Ok read, which the result owns. Empty otherwise.</summary>
        public ReadOnlyMemory<byte> Payload => _payload;

        /// <summary>A write or a preparation that worked.</summary>
        public static SaveResult Ok() => new SaveResult(SaveStatus.Ok, null, null, null);

        /// <summary>A read that worked. The result keeps its own copy of the bytes.</summary>
        public static SaveResult Loaded(ReadOnlySpan<byte> payload)
            => new SaveResult(SaveStatus.Ok, null, null, payload.ToArray());

        /// <summary>A read that found no save.</summary>
        public static SaveResult Missing() => new SaveResult(SaveStatus.Missing, null, null, null);

        /// <summary>A call that failed.</summary>
        /// <exception cref="ArgumentException">The reason is empty.</exception>
        public static SaveResult Failed(string reason, string? diagnostics = null)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException("A failed save call tells the player why.", nameof(reason));
            }

            return new SaveResult(SaveStatus.Failed, reason, diagnostics, null);
        }

        /// <summary>A read or a write when the saves are not prepared for a player.</summary>
        public static SaveResult NoLongerReady() => new SaveResult(SaveStatus.Stale, NoLongerReadyText, null, null);

        /// <summary>A preparation that a release or another preparation replaced.</summary>
        public static SaveResult PreparationAbandoned() => new SaveResult(SaveStatus.Stale, AbandonedText, null, null);
    }
}
