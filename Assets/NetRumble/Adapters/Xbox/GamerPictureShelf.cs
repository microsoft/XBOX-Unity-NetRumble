// The gamer pictures that the XBOX adapter keeps, by Xbox ID: a bound on their number, and when each one is read again.
// Ported from MonoGame NetRumble GamerPictureCache.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform.Social;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The gamer pictures that <see cref="XboxGamerPictures"/> keeps, by Xbox ID, with their rules:
    /// at most a fixed number of players, the rows that hold each picture, the players whose read waits, and when
    /// a kept answer is read again. It does no I/O and reads no clock: the adapter gives it the time of each step.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The lifetime</b> follows MonoGame NetRumble's picture cache. A picture,
    /// and the answer that a player has none, stays until the account changes (<see cref="ForgetAll"/>).
    /// A read that gave no picture is not tried again at once, so a row never starts a stream of requests.
    /// A kept answer is read again only when a row holds the player after the refresh time, MonoGame's lifetime of a
    /// picture address, so a new gamer picture shows within that time, as MonoGame's comment on that lifetime says.
    /// Until the new read ends, the old picture shows, and a new read that gives no picture keeps it.
    /// </para>
    /// <para>
    /// <b>The bound</b> is NetRumble for Unity's own: MonoGame keeps every picture until the account changes.
    /// When a new player needs room, the player whom no row holds, whose read does not run,
    /// and whom a row released longest ago goes. A player whom a row holds never goes,
    /// so a hold that finds no such player keeps nothing, and its row shows no picture.
    /// </para>
    /// <para>Use it on the main thread only, through its adapter.</para>
    /// </remarks>
    internal sealed class GamerPictureShelf
    {
        private readonly int _capacity;
        private readonly long _refreshAfter;
        private readonly Dictionary<ulong, Entry> _entries = new Dictionary<ulong, Entry>();

        // The players whose read waits, oldest first.
        private readonly List<ulong> _waiting = new List<ulong>();

        // The players that ForgetAll drops. Reused, so it allocates only when the shelf grows.
        private readonly List<ulong> _dropped = new List<ulong>();
        private int _lastStamp;

        /// <param name="capacity">The most players that the shelf keeps.</param>
        /// <param name="refreshAfterMilliseconds">The age of a kept
        /// answer after which a new hold reads the player again.</param>
        /// <exception cref="ArgumentOutOfRangeException">A value is less than 1.</exception>
        public GamerPictureShelf(int capacity, long refreshAfterMilliseconds)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(capacity),
                    capacity,
                    "The shelf keeps at least one player.");
            }

            if (refreshAfterMilliseconds < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(refreshAfterMilliseconds),
                    refreshAfterMilliseconds,
                    "The refresh time is at least 1 ms.");
            }

            _capacity = capacity;
            _refreshAfter = refreshAfterMilliseconds;
        }

        private enum Step
        {
            /// <summary>The player's read waits for the adapter.</summary>
            Waiting,

            /// <summary>The adapter reads the player.</summary>
            Reading,

            /// <summary>No read waits or runs.</summary>
            Idle,
        }

        /// <summary>A number that changes each time a picture arrives, changes or goes.</summary>
        public int Version { get; private set; }

        /// <summary>The pictures that the shelf keeps now.</summary>
        public int PictureCount { get; private set; }

        /// <summary>
        /// True while the read of a player other than <paramref name="except"/> waits. Allocates nothing.
        /// </summary>
        public bool HasWaitingOtherThan(ulong except)
        {
            foreach (var xboxUserId in _waiting)
            {
                if (xboxUserId != except)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A row holds the picture of a player from now on. A new player waits for a read; a kept answer older than the
        /// refresh time waits for a read again. Nothing happens for a new player when the shelf has no room.
        /// </summary>
        public void Hold(ulong xboxUserId, long now)
        {
            if (_entries.TryGetValue(xboxUserId, out var entry))
            {
                entry.Holds++;

                if (entry.Step == Step.Idle && now - entry.AnsweredAt >= _refreshAfter)
                {
                    Wait(xboxUserId, entry);
                }

                return;
            }

            if (_entries.Count >= _capacity && !DropLongestReleased())
            {
                return;
            }

            entry = new Entry { Holds = 1 };
            _entries.Add(xboxUserId, entry);
            Wait(xboxUserId, entry);
        }

        /// <summary>
        /// A row no longer holds the picture of a player. A read that no row waits for any more does not start:
        /// a player with no answer goes, and a kept answer stays as it was.
        /// </summary>
        public void Release(ulong xboxUserId, long now)
        {
            if (!_entries.TryGetValue(xboxUserId, out var entry) || entry.Holds == 0)
            {
                return;
            }

            entry.Holds--;

            if (entry.Holds > 0)
            {
                return;
            }

            entry.ReleasedAt = now;

            if (entry.Step != Step.Waiting)
            {
                return;
            }

            _waiting.Remove(xboxUserId);

            if (entry.HasAnswer)
            {
                entry.Step = Step.Idle;
            }
            else
            {
                _entries.Remove(xboxUserId);
            }
        }

        /// <summary>Gets the kept picture of a player. Allocates nothing.</summary>
        public bool TryGetPicture(ulong xboxUserId, out PlayerPicture picture)
        {
            if (_entries.TryGetValue(xboxUserId, out var entry) && entry.Image is { } image)
            {
                picture = new PlayerPicture(entry.Stamp, image);
                return true;
            }

            picture = default;
            return false;
        }

        /// <summary>
        /// The adapter takes the waiting read of one player. False when that player's read does not wait.
        /// </summary>
        public bool TryTake(ulong xboxUserId)
        {
            if (!_entries.TryGetValue(xboxUserId, out var entry) || entry.Step != Step.Waiting)
            {
                return false;
            }

            _waiting.Remove(xboxUserId);
            entry.Step = Step.Reading;
            return true;
        }

        /// <summary>
        /// The adapter takes the waiting reads of at most <paramref name="most"/> players in all, oldest first, into
        /// <paramref name="into"/>, but not the read of <paramref name="except"/>, which goes another way.
        /// </summary>
        public void TakeWaiting(List<ulong> into, int most, ulong except)
        {
            if (into is null)
            {
                throw new ArgumentNullException(nameof(into));
            }

            var index = 0;

            while (index < _waiting.Count && into.Count < most)
            {
                var xboxUserId = _waiting[index];

                if (xboxUserId == except)
                {
                    index++;
                    continue;
                }

                _waiting.RemoveAt(index);
                _entries[xboxUserId].Step = Step.Reading;
                into.Add(xboxUserId);
            }
        }

        /// <summary>
        /// The read of a player gave a picture: the encoded image, whose bytes nobody changes from now on. Nothing
        /// happens for a player whose read the shelf no longer waits for, such as after <see cref="ForgetAll"/>.
        /// </summary>
        public void Keep(ulong xboxUserId, byte[] image, long now)
        {
            if (image is null)
            {
                throw new ArgumentNullException(nameof(image));
            }

            if (!_entries.TryGetValue(xboxUserId, out var entry) || entry.Step != Step.Reading)
            {
                return;
            }

            if (entry.Image is null)
            {
                PictureCount++;
            }

            entry.Image = image;
            entry.Stamp = NextStamp();
            Answer(entry, now);
            Version++;
        }

        /// <summary>
        /// The read of a player gave no picture. "No picture" is an answer too, so no row asks
        /// again before the refresh time. A picture that the shelf kept from an earlier read stays.
        /// Nothing happens for a player whose read the shelf no longer waits for.
        /// </summary>
        public void KeepNone(ulong xboxUserId, long now)
        {
            if (_entries.TryGetValue(xboxUserId, out var entry) && entry.Step == Step.Reading)
            {
                Answer(entry, now);
            }
        }

        /// <summary>
        /// Forgets every answer, because the account changed and its answers are not the next account's.
        /// A player whom a row still holds waits for a new read; every other player goes.
        /// Reads that run no longer count: their answers change nothing.
        /// </summary>
        public void ForgetAll()
        {
            var hadPictures = PictureCount > 0;
            _waiting.Clear();

            foreach (var pair in _entries)
            {
                if (pair.Value.Holds == 0)
                {
                    _dropped.Add(pair.Key);
                }
            }

            foreach (var xboxUserId in _dropped)
            {
                _entries.Remove(xboxUserId);
            }

            _dropped.Clear();

            foreach (var pair in _entries)
            {
                var entry = pair.Value;
                entry.Image = null;
                entry.HasAnswer = false;
                Wait(pair.Key, entry);
            }

            PictureCount = 0;

            if (hadPictures)
            {
                Version++;
            }
        }

        private static void Answer(Entry entry, long now)
        {
            entry.HasAnswer = true;
            entry.AnsweredAt = now;
            entry.Step = Step.Idle;
        }

        private void Wait(ulong xboxUserId, Entry entry)
        {
            entry.Step = Step.Waiting;
            _waiting.Add(xboxUserId);
        }

        // Makes room for a new player: the player whom no row holds, whose read does not run, and whom a row released
        // longest ago goes. False when every player is held or read.
        private bool DropLongestReleased()
        {
            var found = false;
            var oldest = 0UL;
            var oldestRelease = long.MaxValue;

            foreach (var pair in _entries)
            {
                var entry = pair.Value;

                if (entry.Holds == 0 && entry.Step == Step.Idle && entry.ReleasedAt < oldestRelease)
                {
                    found = true;
                    oldest = pair.Key;
                    oldestRelease = entry.ReleasedAt;
                }
            }

            if (!found)
            {
                return false;
            }

            if (_entries[oldest].Image is not null)
            {
                PictureCount--;
                Version++;
            }

            _entries.Remove(oldest);
            return true;
        }

        // A number for each new picture, never 0, so a row that has shown no picture yet sees a new one.
        private int NextStamp()
        {
            _lastStamp = _lastStamp == int.MaxValue ? 1 : _lastStamp + 1;
            return _lastStamp;
        }

        /// <summary>One player: the rows that hold the picture, the step of its read, and the last answer.</summary>
        private sealed class Entry
        {
            public int Holds;
            public long ReleasedAt;
            public Step Step;
            public bool HasAnswer;
            public long AnsweredAt;
            public byte[]? Image;
            public int Stamp;
        }
    }
}
