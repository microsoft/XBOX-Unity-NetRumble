// A save of the player that keeps a cloud copy, and its answer to that copy: what it took, and what the copy holds now.
#nullable enable

using System;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Storage;

namespace NetRumble.Game.Profile
{
    /// <summary>What a save did with its cloud copy, or why the copy of the save stopped.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum CloudCopyOutcome : byte
    {
        /// <summary>The save took the copy, because the player had none of the save's own on this device.</summary>
        Taken = 1,

        /// <summary>The save added what the copy held and the save did not.</summary>
        Merged = 2,

        /// <summary>The save kept its own content, and the copy gets it.</summary>
        Kept = 3,

        /// <summary>The save and the copy hold the same, or neither holds anything to share.</summary>
        Same = 4,

        /// <summary>
        /// The copy has another form, so the save took nothing from it. A later write of the save replaces it.
        /// </summary>
        Unreadable = 5,

        /// <summary>
        /// The player's saves were not ready, so the save took nothing. The copy is read again once they are.
        /// </summary>
        NotReady = 6,

        /// <summary>
        /// The player's save could not be read, so it took nothing, and the game sends nothing of it in this sign-in.
        /// </summary>
        ReadFailed = 7,

        /// <summary>
        /// The write of the save failed, so it stays as it was, and the game sends nothing of it in this sign-in.
        /// </summary>
        WriteFailed = 8,

        /// <summary>
        /// The read of the copy did not work, so the game sends nothing of the
        /// save in this sign-in: it never replaces a copy that it could not see.
        /// </summary>
        NotRead = 9,
    }

    /// <summary>
    /// The answer of a save to its cloud copy: what it did, and the payload that the copy should hold now.
    /// </summary>
    public readonly struct CloudCopyAnswer
    {
        private readonly byte[]? _upload;

        private CloudCopyAnswer(CloudCopyOutcome outcome, byte[]? upload)
        {
            Outcome = outcome;
            _upload = upload;
        }

        /// <summary>What the save did.</summary>
        public CloudCopyOutcome Outcome { get; }

        /// <summary>
        /// The payload that the copy should hold now, which the answer owns. Empty when the copy needs no write.
        /// </summary>
        public ReadOnlyMemory<byte> Upload => _upload;

        /// <summary>An answer that needs no write of the copy.</summary>
        public static CloudCopyAnswer Of(CloudCopyOutcome outcome) => new CloudCopyAnswer(outcome, null);

        /// <summary>
        /// An answer whose copy should hold <paramref name="upload"/> now.
        /// The answer keeps the array, so give it one of its own.
        /// </summary>
        public static CloudCopyAnswer Of(CloudCopyOutcome outcome, byte[] upload)
            => new CloudCopyAnswer(outcome, upload ?? throw new ArgumentNullException(nameof(upload)));
    }

    /// <summary>
    /// A save of the player that keeps a cloud copy, such as the settings, the match history or the achievement
    /// counters. The save owns the rules of its copy: when it takes the copy in, and what the copy holds of it.
    /// </summary>
    /// <remarks>
    /// The player's saves stay the only saves of the game. A save takes its copy in only through its own writes,
    /// with the checks of the saves. Call every member on the game's main thread.
    /// </remarks>
    public interface ICloudCopiedSave
    {
        /// <summary>The save whose copy this is.</summary>
        SaveFile File { get; }

        /// <summary>
        /// A write of the save to the saves of this player worked: the player, and the payload that the save holds now.
        /// </summary>
        event Action<PlatformUser, ReadOnlyMemory<byte>>? Written;

        /// <summary>
        /// True when the saves of <paramref name="player"/> are ready for this save, so that it can take its copy in.
        /// </summary>
        bool IsReadyFor(PlatformUser player);

        /// <summary>
        /// The payload that the copy keeps of <paramref name="payload"/>, a payload of the save,
        /// in at most <paramref name="maxBytes"/> bytes when the save can make it fit.
        /// A new array; empty when the copy keeps nothing of it.
        /// </summary>
        byte[] CloudCopyOf(ReadOnlySpan<byte> payload, int maxBytes);

        /// <summary>
        /// Takes the copy of the save of <paramref name="player"/> in,
        /// by the save's rules, and says what the copy should hold now.
        /// </summary>
        /// <param name="player">The signed-in player, whose saves keep the save.</param>
        /// <param name="cloudPayload">The payload of the copy, or empty when the player has no copy.</param>
        /// <param name="maxBytes">The most bytes that the copy holds.</param>
        CloudCopyAnswer TakeCloudCopy(PlatformUser player, ReadOnlySpan<byte> cloudPayload, int maxBytes);
    }
}
