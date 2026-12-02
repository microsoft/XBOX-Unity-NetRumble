// NetRumble's seam for the cloud copy of the player's saves: a copy in an online service, besides the XBOX saves.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Storage/IGameSaveService.cs
// at ff49202 (MIT): its cloud tier.
#nullable enable

using System;

namespace NetRumble.Platform.Storage
{
    /// <summary>The answer to one request of the cloud copy: how it ended, and the bytes that a read found.</summary>
    public readonly struct CloudSaveResult
    {
        private readonly byte[]? _payload;

        private CloudSaveResult(PlatformStatus status, byte[]? payload)
        {
            Status = status;
            _payload = payload;
        }

        /// <summary>
        /// Ok when the request worked, also for a read that found no copy; the status of the failure otherwise.
        /// </summary>
        public PlatformStatus Status { get; }

        /// <summary>True when the request worked.</summary>
        public bool Succeeded => Status == PlatformStatus.Ok;

        /// <summary>
        /// The bytes that a read found, which the result owns.
        /// Empty for a write, for a failure, and for a read that found no copy.
        /// </summary>
        public ReadOnlyMemory<byte> Payload => _payload;

        /// <summary>A write that worked, or a read that found no copy.</summary>
        public static CloudSaveResult Ok() => new CloudSaveResult(PlatformStatus.Ok, null);

        /// <summary>A read that found a copy. The result keeps its own copy of the bytes.</summary>
        public static CloudSaveResult Found(ReadOnlySpan<byte> payload)
            => new CloudSaveResult(PlatformStatus.Ok, payload.ToArray());

        /// <summary>A request that failed. An Ok status becomes Failed, because a failure is never Ok.</summary>
        public static CloudSaveResult Failed(PlatformStatus status)
            => new CloudSaveResult(status == PlatformStatus.Ok ? PlatformStatus.Failed : status, null);
    }

    /// <summary>
    /// NetRumble's seam for the cloud copy of the player's saves:
    /// one copy of a <see cref="SaveFile"/> in an online service.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. The PlayFab adapter implements it over the
    /// signed-in player's PlayFab user data, as MonoGame NetRumble's cloud tier does.
    /// The player's saves, <see cref="IGameSaveService"/>, stay the only saves of the game:
    /// the game reads and writes them, and its own rules decide what a copy holds and when the saves take it in.
    /// </para>
    /// <para>
    /// A copy belongs to the player who is signed in to the online service when its request comes.
    /// A request needs that sign-in, and it never starts one: a copy is not a choice of the player. A request whose
    /// player has changed before its work starts ends with Canceled, so a copy never reaches another player's data.
    /// </para>
    /// <para>
    /// <see cref="Read"/> and <see cref="Write"/> return a number at once, and start no work of the
    /// service in the call. The service runs one request at a time, in the order of the requests,
    /// and it answers each one exactly once, with <see cref="Completed"/>, from its own update.
    /// </para>
    /// <para>Call it on the game's main thread.</para>
    /// </remarks>
    public interface ICloudSaves
    {
        /// <summary>
        /// The most bytes that one copy holds. A write of more bytes
        /// ends with Failed, and nothing of it reaches the service.
        /// </summary>
        int MaxPayloadBytes { get; }

        /// <summary>A request ended: its number, and its answer.</summary>
        event Action<RequestId, CloudSaveResult>? Completed;

        /// <summary>
        /// Reads the copy of <paramref name="file"/>.
        /// The answer holds its bytes, or none when the player has no copy of it.
        /// </summary>
        RequestId Read(SaveFile file);

        /// <summary>
        /// Replaces the copy of <paramref name="file"/> with <paramref name="payload"/>.
        /// The service keeps its own copy of the bytes.
        /// </summary>
        RequestId Write(SaveFile file, ReadOnlySpan<byte> payload);
    }
}
