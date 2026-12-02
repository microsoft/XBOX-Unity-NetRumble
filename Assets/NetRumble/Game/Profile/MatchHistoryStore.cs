// The signed-in player's match history in the saves: a screen reads it, and each match that ends goes to its top.
// Ported from Godot NetRumble services.gd and game_save_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Storage;

namespace NetRumble.Game.Profile
{
    /// <summary>How a read of the match history ended.</summary>
    /// <remarks>Zero is not a status, so an unset value never reads as one.</remarks>
    public enum MatchHistoryReadStatus : byte
    {
        /// <summary>The read worked. A history that has no save yet has no match.</summary>
        Read = 1,

        /// <summary>The player's saves are not ready, for example after a sign-out, so nothing was read.</summary>
        SavesNotReady = 2,

        /// <summary>The history save could not be read.</summary>
        Failed = 3,
    }

    /// <summary>The answer to one read of the match history: how it ended, and the matches, newest first.</summary>
    public readonly struct MatchHistoryRead
    {
        private readonly IReadOnlyList<MatchRecord>? _matches;

        private MatchHistoryRead(MatchHistoryReadStatus status, IReadOnlyList<MatchRecord>? matches)
        {
            Status = status;
            _matches = matches;
        }

        /// <summary>How the read ended.</summary>
        public MatchHistoryReadStatus Status { get; }

        /// <summary>The matches, newest first. Empty when the read did not work.</summary>
        public IReadOnlyList<MatchRecord> Matches => _matches ?? Array.Empty<MatchRecord>();

        internal static MatchHistoryRead Of(MatchHistory history)
            => new MatchHistoryRead(MatchHistoryReadStatus.Read, history.Matches);

        internal static MatchHistoryRead Not(MatchHistoryReadStatus status) => new MatchHistoryRead(status, null);
    }

    /// <summary>How the record of a match that ended went.</summary>
    /// <remarks>Zero is not a result, so an unset value never reads as one.</remarks>
    public enum MatchRecordResult : byte
    {
        /// <summary>The match is at the top of the history, and the save holds it.</summary>
        Recorded = 1,

        /// <summary>The results give the local player no place, so the history has nothing to keep.</summary>
        NotInResults = 2,

        /// <summary>
        /// The player's saves are not ready, for example after a sign-out, so nothing was read or written.
        /// </summary>
        SavesNotReady = 3,

        /// <summary>The history save could not be read, so it was not written either, and it stays as it was.</summary>
        ReadFailed = 4,

        /// <summary>The write failed, so the save keeps the history from before the match.</summary>
        WriteFailed = 5,
    }

    /// <summary>
    /// The signed-in player's match history in the player's saves. The match history screen reads it, and the play flow
    /// adds each match that ends, Practice too, as Godot NetRumble does.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each call reads the history save again, so the store keeps no player's matches between calls.
    /// So the next read after a resume, which can bring a history that another device wrote,
    /// sees that history, and a sign-out leaves nothing of the player behind. A record reads the save,
    /// puts the match at the top, and writes the save at once, as Godot NetRumble does after each match.
    /// So nothing of the history waits to be committed at a suspend, a sign-out or the quit.
    /// </para>
    /// <para>
    /// A write that fails raises <see cref="WriteFailed"/> with its player, so the game can say so.
    /// </para>
    /// <para>
    /// <b>The cloud copy.</b> The history can keep a copy in an online service (<see cref="ICloudCopiedSave"/>).
    /// The copy holds the newest matches that fit its size, in the format of the save, so it holds fewer matches than
    /// the save. Each write that works raises <see cref="Written"/>, and the copy gets the newest matches of it.
    /// The history takes the copy in by adding each match of the copy that it lacks,
    /// in the order of the dates, so the save loses no match of the copy, within its limit of the newest 50.
    /// MonoGame NetRumble keeps its history on the device only, because the whole history is larger than a copy holds.
    /// </para>
    /// <para>
    /// The store reads and writes only the saves of a player whose saves are ready. A save that does not exist
    /// yet is a history with no match. A payload that is not a history reads as a history with no match,
    /// and the next record starts a new history.
    /// The XBOX saves check each payload before a read gives it to the game.
    /// </para>
    /// <para>Call it on the main thread, as the saves ask.</para>
    /// </remarks>
    public sealed class MatchHistoryStore : ICloudCopiedSave
    {
        private readonly Func<PlatformUser, IGameSaveService?> _readySavesOf;
        private readonly Func<DateTime> _localNow;

        /// <param name="readySavesOf">Gives the saves of a player whose saves are ready,
        /// or null for a player whose saves are not.</param>
        /// <param name="localNow">Gives the local date and time, for the date of each match.</param>
        public MatchHistoryStore(Func<PlatformUser, IGameSaveService?> readySavesOf, Func<DateTime> localNow)
        {
            _readySavesOf = readySavesOf ?? throw new ArgumentNullException(nameof(readySavesOf));
            _localNow = localNow ?? throw new ArgumentNullException(nameof(localNow));
        }

        /// <summary>
        /// A write of the history to the saves of this player failed. The save keeps the history from before the match.
        /// </summary>
        public event Action<PlatformUser>? WriteFailed;

        /// <inheritdoc />
        /// <remarks>The payload is the whole history, as the save holds it now.</remarks>
        public event Action<PlatformUser, ReadOnlyMemory<byte>>? Written;

        /// <inheritdoc />
        public SaveFile File => SaveFile.History;

        /// <summary>Reads the match history of <paramref name="player"/>.</summary>
        public MatchHistoryRead Read(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_readySavesOf(player) is not { } saves)
            {
                return MatchHistoryRead.Not(MatchHistoryReadStatus.SavesNotReady);
            }

            var loaded = Load(saves, out var history);
            return loaded == MatchHistoryReadStatus.Read ? MatchHistoryRead.Of(history) : MatchHistoryRead.Not(loaded);
        }

        /// <summary>
        /// Puts the local player's result of a match that just ended at the top of the
        /// history of <paramref name="player"/>, dated now, and writes the history save.
        /// </summary>
        /// <param name="player">The signed-in player, whose saves keep the history.</param>
        /// <param name="result">The results of the match.</param>
        /// <param name="localPeerId">The peer of the local player in the match.</param>
        public MatchRecordResult Record(PlatformUser player, MatchResult result, int localPeerId)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (MatchRecord.Of(result, localPeerId, _localNow()) is not { } match)
            {
                return MatchRecordResult.NotInResults;
            }

            if (_readySavesOf(player) is not { } saves)
            {
                return MatchRecordResult.SavesNotReady;
            }

            var loaded = Load(saves, out var history);

            if (loaded != MatchHistoryReadStatus.Read)
            {
                return loaded == MatchHistoryReadStatus.SavesNotReady
                    ? MatchRecordResult.SavesNotReady
                    : MatchRecordResult.ReadFailed;
            }

            history.AddNewest(match);

            return Write(player, saves, history) switch
            {
                SaveStatus.Ok => MatchRecordResult.Recorded,
                SaveStatus.Stale => MatchRecordResult.SavesNotReady,
                _ => MatchRecordResult.WriteFailed,
            };
        }

        /// <inheritdoc />
        public bool IsReadyFor(PlatformUser player) => player is not null && _readySavesOf(player) is not null;

        /// <inheritdoc />
        /// <remarks>
        /// The copy keeps the newest matches of the payload that fit. A payload that is not a history gives nothing.
        /// </remarks>
        public byte[] CloudCopyOf(ReadOnlySpan<byte> payload, int maxBytes)
            => MatchHistory.TryRead(payload, out var history) ? history.NewestPayload(maxBytes) : Array.Empty<byte>();

        /// <inheritdoc />
        /// <remarks>
        /// The history adds each match of the copy that it lacks,
        /// and writes the save when it changed (<see cref="CloudCopyOutcome.Merged"/>).
        /// The upload is the newest matches of the history that fit, when the copy does not hold exactly them.
        /// A copy that is not a history gives <see cref="CloudCopyOutcome.Unreadable"/>, and the upload replaces it.
        /// </remarks>
        public CloudCopyAnswer TakeCloudCopy(PlatformUser player, ReadOnlySpan<byte> cloudPayload, int maxBytes)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_readySavesOf(player) is not { } saves)
            {
                return CloudCopyAnswer.Of(CloudCopyOutcome.NotReady);
            }

            var loaded = Load(saves, out var history);

            if (loaded != MatchHistoryReadStatus.Read)
            {
                return CloudCopyAnswer.Of(
                    loaded == MatchHistoryReadStatus.SavesNotReady
                        ? CloudCopyOutcome.NotReady
                        : CloudCopyOutcome.ReadFailed);
            }

            var outcome = CloudCopyOutcome.Same;

            if (!cloudPayload.IsEmpty)
            {
                if (!MatchHistory.TryRead(cloudPayload, out var copy))
                {
                    outcome = CloudCopyOutcome.Unreadable;
                }
                else if (history.MergeFrom(copy))
                {
                    var written = Write(player, saves, history);

                    if (written != SaveStatus.Ok)
                    {
                        return CloudCopyAnswer.Of(
                            written == SaveStatus.Stale ? CloudCopyOutcome.NotReady : CloudCopyOutcome.WriteFailed);
                    }

                    outcome = CloudCopyOutcome.Merged;
                }
            }

            var upload = history.NewestPayload(maxBytes);

            // The copy holds the newest matches that fit already, or neither the history nor the copy holds a match.
            if (upload.AsSpan().SequenceEqual(cloudPayload) || (cloudPayload.IsEmpty && history.Matches.Count == 0))
            {
                return CloudCopyAnswer.Of(outcome);
            }

            return CloudCopyAnswer.Of(outcome == CloudCopyOutcome.Same ? CloudCopyOutcome.Kept : outcome, upload);
        }

        /// <summary>
        /// Writes the history save. A write that works raises <see cref="Written"/>
        /// with the payload, and one that fails raises <see cref="WriteFailed"/>.
        /// </summary>
        private SaveStatus Write(PlatformUser player, IGameSaveService saves, MatchHistory history)
        {
            var payload = history.ToPayload();
            var status = saves.Write(SaveFile.History, payload).Status;

            if (status == SaveStatus.Ok)
            {
                Written?.Invoke(player, payload);
            }
            else if (status != SaveStatus.Stale)
            {
                WriteFailed?.Invoke(player);
            }

            return status;
        }

        /// <summary>
        /// Reads the history save. A save that does not exist yet,
        /// or a payload that is not a history, gives an empty history.
        /// </summary>
        private static MatchHistoryReadStatus Load(IGameSaveService saves, out MatchHistory history)
        {
            var read = saves.Read(SaveFile.History);
            history = MatchHistory.Empty();

            switch (read.Status)
            {
                case SaveStatus.Ok:
                    if (MatchHistory.TryRead(read.Payload.Span, out var saved))
                    {
                        history = saved;
                    }

                    return MatchHistoryReadStatus.Read;
                case SaveStatus.Missing:
                    return MatchHistoryReadStatus.Read;
                case SaveStatus.Stale:
                    return MatchHistoryReadStatus.SavesNotReady;
                default:
                    return MatchHistoryReadStatus.Failed;
            }
        }
    }
}
