// Loads the player's achievement counters from the save stats.json, and writes them back through the player's saves.
// It loads them when the main menu opens, and writes them after each finished match and at each commit.
// Ported from Godot NetRumble services.gd, and the merge of the cloud copy from XBOX-MonoGame-NetRumble
// src/NetRumble.Game/Profile/AchievementStats.cs at ff49202 (MIT).
#nullable enable

using System;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Storage;

namespace NetRumble.Game.Profile
{
    /// <summary>How the achievement counters of a player loaded.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum AchievementLoad : byte
    {
        /// <summary>The save held the player's counters.</summary>
        Loaded = 1,

        /// <summary>The player has no save of the counters yet, so every counter is 0.</summary>
        Defaults,

        /// <summary>The save has another form, so every counter is 0. The next write replaces it.</summary>
        Unreadable,

        /// <summary>
        /// The player's saves were not ready, or the save could not be read, so every counter is 0. The store then
        /// binds no player: nothing counts, and nothing is written until the next load, so the save stays as it is.
        /// </summary>
        NotRead,
    }

    /// <summary>What a commit of the achievement counters did.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum AchievementCommit : byte
    {
        /// <summary>No change waited to be written.</summary>
        NothingWaited = 1,

        /// <summary>The changed counters are in the saves now.</summary>
        Written,

        /// <summary>The write failed, so the change is not in the saves. The save that was there stays whole.</summary>
        Failed,

        /// <summary>The saves of the player are not ready, so the change could not be written.</summary>
        NotReady,
    }

    /// <summary>
    /// Loads the achievement counters of the signed-in player from the save <c>stats.json</c> into the
    /// <see cref="AchievementTracker"/>, and writes them back through that player's saves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// When the main menu opens for a player, after each sign-in and each resume, <see cref="Load"/> binds
    /// the store to the player and to the player's saves, gives the tracker the counters of the save,
    /// and announces each achievement above 0 percent again, as Godot NetRumble does when an account becomes ready.
    /// When the saves are not ready, or the save cannot be read, the store binds no player,
    /// so nothing counts and nothing overwrites a save that the game could not read.
    /// </para>
    /// <para>
    /// <see cref="TrackerFor"/> gives the tracker only for the bound player,
    /// and only while that player's saves are ready. So the counts of one player never
    /// reach the counters of another, and nothing counts while the game is suspended.
    /// </para>
    /// <para>
    /// Godot writes the counters after each finished match and commits them at a suspend,
    /// at the start of a sign-out and before the quit. <see cref="Save"/> is the write after a match,
    /// and <see cref="Commit"/> is the commit: it writes only counters that changed since the last write,
    /// such as the kills of a match that a suspend ended. A write that fails raises <see cref="WriteFailed"/>
    /// with its player, so the game can say so, and the counters stay in the tracker.
    /// </para>
    /// <para>
    /// <b>The cloud copy.</b> The counters can keep a copy in an online service (<see cref="ICloudCopiedSave"/>).
    /// Each write that works raises <see cref="Written"/> with its payload, and the copy gets that payload as it is.
    /// The counters take the copy in as MonoGame NetRumble merges its copies of the counters:
    /// each count takes the higher value and each set the bits of both, so no counter goes down.
    /// When the copy raised a counter, the tracker announces each percent that rose,
    /// so the reports of the achievements follow, and the store writes the counters to the player's saves.
    /// The development preset of the achievement counters keeps no copy, because its counters are not the player's.
    /// </para>
    /// <para>Use the store on the main thread only, as the save service's rules say.</para>
    /// </remarks>
    public sealed class AchievementStore : ICloudCopiedSave
    {
        private readonly AchievementTracker _tracker;
        private readonly Func<PlatformUser, bool> _hasReadySaves;
        private PlatformUser? _player;
        private IGameSaveService? _saves;

        /// <param name="tracker">The tracker of the counters. The store loads into it and saves it.</param>
        /// <param name="hasReadySaves">True while the saves of a player are ready,
        /// so that a write reaches that player's saves.</param>
        public AchievementStore(AchievementTracker tracker, Func<PlatformUser, bool> hasReadySaves)
        {
            _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
            _hasReadySaves = hasReadySaves ?? throw new ArgumentNullException(nameof(hasReadySaves));
        }

        /// <summary>
        /// A write of the counters to the saves of this player failed. The counters stay in the tracker.
        /// </summary>
        public event Action<PlatformUser>? WriteFailed;

        /// <inheritdoc />
        /// <remarks>The payload is the counters as the save holds them now.</remarks>
        public event Action<PlatformUser, ReadOnlyMemory<byte>>? Written;

        /// <inheritdoc />
        public SaveFile File => SaveFile.Stats;

        private bool CanSave => _player is { } player && _saves is not null && _hasReadySaves(player);

        /// <summary>
        /// The tracker, when the store is bound to <paramref name="player"/>
        /// and that player's saves are ready; otherwise null.
        /// </summary>
        public AchievementTracker? TrackerFor(PlatformUser player)
            => player is not null && ReferenceEquals(_player, player) && CanSave ? _tracker : null;

        /// <summary>
        /// Loads the counters of <paramref name="player"/> from the player's ready <paramref name="saves"/>,
        /// binds the store to both, and announces each achievement above 0 percent again.
        /// The counters start from 0, so nothing of an earlier player stays.
        /// </summary>
        /// <param name="saves">The player's saves, or null when they are not ready.</param>
        public AchievementLoad Load(PlatformUser player, IGameSaveService? saves)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            _player = null;
            _saves = null;
            _tracker.Clear();

            if (saves is null)
            {
                return AchievementLoad.NotRead;
            }

            var read = saves.Read(SaveFile.Stats);

            if (read.Status != SaveStatus.Ok && read.Status != SaveStatus.Missing)
            {
                return AchievementLoad.NotRead;
            }

            _player = player;
            _saves = saves;

            if (read.Status == SaveStatus.Missing)
            {
                return AchievementLoad.Defaults;
            }

            if (StatsPayload.Read(read.Payload.Span) is not { } counters)
            {
                return AchievementLoad.Unreadable;
            }

            _tracker.Load(counters);
            _tracker.Resync();
            return AchievementLoad.Loaded;
        }

        /// <summary>Writes the counters now, also when they did not change.</summary>
        /// <returns>Ok; Failed; or Stale when the store is bound to no player whose saves are ready.</returns>
        public SaveStatus Save()
        {
            if (!CanSave || _saves is null || _player is not { } player)
            {
                return SaveStatus.Stale;
            }

            var payload = StatsPayload.Write(_tracker.Counters);
            var status = _saves.Write(SaveFile.Stats, payload).Status;

            if (status == SaveStatus.Ok)
            {
                _tracker.MarkSaved();
                Written?.Invoke(player, payload);
            }
            else if (status == SaveStatus.Failed)
            {
                WriteFailed?.Invoke(player);
            }

            return status;
        }

        /// <summary>Writes the counters when they changed since the last write.</summary>
        public AchievementCommit Commit()
        {
            if (!_tracker.HasUnsavedChanges)
            {
                return AchievementCommit.NothingWaited;
            }

            return Save() switch
            {
                SaveStatus.Ok => AchievementCommit.Written,
                SaveStatus.Stale => AchievementCommit.NotReady,
                _ => AchievementCommit.Failed,
            };
        }

        /// <inheritdoc />
        /// <remarks>
        /// True while the store is bound to <paramref name="player"/>,
        /// whose saves are ready, and the tracker holds the player's own counters.
        /// </remarks>
        public bool IsReadyFor(PlatformUser player) => TrackerFor(player) is { HoldsPlayerCounters: true };

        /// <inheritdoc />
        /// <remarks>The copy keeps the counters as they are: their payload is far smaller than a copy holds.</remarks>
        public byte[] CloudCopyOf(ReadOnlySpan<byte> payload, int maxBytes) => payload.ToArray();

        /// <inheritdoc />
        /// <remarks>
        /// The counters take the copy in by the merge of <see cref="AchievementTracker.MergeFrom"/>.
        /// When the copy raised a counter, the store writes the counters to the player's saves
        /// (<see cref="CloudCopyOutcome.Merged"/>). The upload is the counters of the player,
        /// when the copy does not hold exactly them, so the copy never holds less than the player's saves. A copy that
        /// is not a save of the counters gives <see cref="CloudCopyOutcome.Unreadable"/>, and the upload replaces it.
        /// </remarks>
        public CloudCopyAnswer TakeCloudCopy(PlatformUser player, ReadOnlySpan<byte> cloudPayload, int maxBytes)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (!IsReadyFor(player))
            {
                return CloudCopyAnswer.Of(CloudCopyOutcome.NotReady);
            }

            var outcome = CloudCopyOutcome.Same;

            if (!cloudPayload.IsEmpty)
            {
                if (StatsPayload.Read(cloudPayload) is not { } copy)
                {
                    outcome = CloudCopyOutcome.Unreadable;
                }
                else if (_tracker.MergeFrom(copy))
                {
                    var written = Save();

                    if (written != SaveStatus.Ok)
                    {
                        return CloudCopyAnswer.Of(
                            written == SaveStatus.Stale ? CloudCopyOutcome.NotReady : CloudCopyOutcome.WriteFailed);
                    }

                    outcome = CloudCopyOutcome.Merged;
                }
            }

            var counters = _tracker.Counters;
            var upload = StatsPayload.Write(counters);

            // The copy holds the player's counters already, or neither the player nor the copy holds a count.
            if (upload.AsSpan().SequenceEqual(cloudPayload) || (cloudPayload.IsEmpty && counters.IsZero))
            {
                return CloudCopyAnswer.Of(outcome);
            }

            return CloudCopyAnswer.Of(outcome == CloudCopyOutcome.Same ? CloudCopyOutcome.Kept : outcome, upload);
        }
    }
}
