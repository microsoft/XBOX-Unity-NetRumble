using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    /// <summary>
    /// A buffer that the game owns, for the rows of one leaderboard read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Make each page once, at start-up, and give it to <see cref="PlayerLeaderboards.ReadTop"/> or
    /// <see cref="PlayerLeaderboards.ReadAroundPlayer"/> again and again. The page makes its arrays when you make it,
    /// and a read allocates nothing in it.
    /// </para>
    /// <para>
    /// A read empties the page when it starts. The page gets the rows of the read during the pump,
    /// just before the read ends with success. After a failure, a cancel or a time-out, the page stays empty.
    /// Read the result of the operation to tell an empty leaderboard from a failure.
    /// </para>
    /// <para>
    /// After a successful read, an empty page has two meanings. "No rows returned": PlayFab returned no rows,
    /// and <see cref="SkippedCount"/> is 0. Then the leaderboard has no rows there. "No usable rows":
    /// PlayFab returned rows, but the page could use none of them, and <see cref="SkippedCount"/> is more than 0.
    /// So check <see cref="SkippedCount"/> before you treat an empty page as an empty leaderboard.
    /// </para>
    /// <para>
    /// One read at a time can fill a page. The page keeps the rows until the next read into it starts.
    /// Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class LeaderboardPage
    {
        /// <summary>
        /// The largest capacity of a page: PlayFab returns at most 100 rows for each read (<c>pageSize</c> of
        /// <c>PFLeaderboardsGetEntityLeaderboardRequest</c> in the GDK header <c>PFLeaderboardsTypes.h</c>).
        /// </summary>
        public const int MaxCapacity = 100;

        /// <summary>
        /// The largest number of characters of a display name that the page keeps for a row.
        /// </summary>
        /// <remarks>
        /// PlayFab allows title display names of 3 to 25 characters (the PlayFab REST reference of
        /// <c>UpdateUserTitleDisplayName</c>). The page cuts a longer name after this many characters,
        /// and it never cuts between the two halves of a surrogate pair.
        /// </remarks>
        public const int MaxDisplayNameLength = 25;

        private readonly LeaderboardEntry[] _entries;
        private readonly char[] _names;
        private int _count;
        private int _skippedCount;
        private long _totalEntryCount;
        private long _version;

        // The operation of the read that may fill the page. A page with a pending reader is busy.
        private OperationHandle _reader;

        /// <summary>
        /// Makes an empty page.
        /// </summary>
        /// <param name="capacity">The largest number of rows that the page holds,
        /// from 1 to <see cref="MaxCapacity"/>.</param>
        /// <remarks>
        /// The page allocates its arrays here, so make it at start-up.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is outside the range.</exception>
        public LeaderboardPage(int capacity)
        {
            if (capacity < 1 || capacity > MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(capacity),
                    capacity,
                    "The capacity must be from 1 to LeaderboardPage.MaxCapacity.");
            }

            _entries = new LeaderboardEntry[capacity];
            _names = new char[capacity * MaxDisplayNameLength];
        }

        /// <summary>
        /// Gets the largest number of rows that the page holds.
        /// </summary>
        public int Capacity
        {
            [HotPath]
            get => _entries.Length;
        }

        /// <summary>
        /// Gets the number of rows that the page holds, in the order of PlayFab's answer, which sorts them by rank.
        /// </summary>
        /// <remarks>
        /// It can be 0 although PlayFab returned rows.
        /// Check <see cref="SkippedCount"/> before you treat an empty page as an empty leaderboard.
        /// </remarks>
        public int Count
        {
            [HotPath]
            get => _count;
        }

        /// <summary>
        /// Gets the number of rows of PlayFab's answer that the page does not hold.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The page leaves out a row without a score, and a row whose first score is not a whole number
        /// in the range of a <see cref="long"/>. It also leaves out the rows after its capacity is full.
        /// </para>
        /// <para>
        /// After a successful read, <see cref="Count"/> plus this number is the number of rows that PlayFab returned.
        /// So a <see cref="Count"/> of 0 with a <see cref="SkippedCount"/> of 0 means "no rows returned",
        /// and a <see cref="Count"/> of 0 with a <see cref="SkippedCount"/> above 0 means "no usable rows".
        /// </para>
        /// </remarks>
        public int SkippedCount
        {
            [HotPath]
            get => _skippedCount;
        }

        /// <summary>
        /// Gets the number of rows on the whole leaderboard, as PlayFab reported it in the last read.
        /// </summary>
        public long TotalEntryCount
        {
            [HotPath]
            get => _totalEntryCount;
        }

        /// <summary>
        /// Gets the version of the leaderboard that the last read returned.
        /// The PlayFab adapter always reads the current version.
        /// </summary>
        public long Version
        {
            [HotPath]
            get => _version;
        }

        /// <summary>
        /// Gets a value that is true while a read runs into the page.
        /// </summary>
        /// <remarks>
        /// A busy page refuses another read. It becomes free when its read ends,
        /// also by a cancel, a time-out or the release of the handle.
        /// </remarks>
        public bool IsReading
        {
            [HotPath]
            get => _reader.Status == OperationStatus.Pending;
        }

        /// <summary>
        /// Gets a row.
        /// </summary>
        /// <param name="index">The index of the row, from 0 to <see cref="Count"/> minus 1.</param>
        /// <param name="entry">The row, or the default value when the index is outside that range.</param>
        /// <returns>True when the page holds a row at the index.</returns>
        [HotPath]
        public bool TryGetEntry(int index, out LeaderboardEntry entry)
        {
            if (index < 0 || index >= _count)
            {
                entry = default;
                return false;
            }

            entry = _entries[index];
            return true;
        }

        /// <summary>
        /// Finds the row of an entity, for example the row of the signed-in
        /// player after <see cref="PlayerLeaderboards.ReadAroundPlayer"/>.
        /// </summary>
        /// <param name="entityId">The ID of the entity, for example <c>PlayerSignIn.EntityId</c>.</param>
        /// <returns>
        /// The index of the first row with this entity ID, or -1 when the page has none. An empty ID never matches.
        /// </returns>
        [HotPath]
        public int IndexOf(EntityId entityId)
        {
            if (entityId.IsEmpty)
            {
                return -1;
            }

            for (int index = 0; index < _count; index++)
            {
                if (_entries[index].EntityId == entityId)
                {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>
        /// Copies the display name of a row into a buffer that the caller owns.
        /// </summary>
        /// <param name="index">The index of the row, from 0 to <see cref="Count"/> minus 1.</param>
        /// <param name="destination">The buffer. It needs room for
        /// <see cref="LeaderboardEntry.DisplayNameLength"/> characters.</param>
        /// <param name="charsWritten">The number of characters copied. It is 0 for a row without a name.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for an index outside the range, or
        /// <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small. After a failure, nothing is copied.
        /// </returns>
        /// <remarks>
        /// The name is text from a player. The PlayFab adapter copies it as it came, and it does not check it.
        /// Check it with your game's text check before you show it, and clean it before you log it.
        /// </remarks>
        [HotPath]
        public KitResult CopyDisplayName(int index, Span<char> destination, out int charsWritten)
        {
            if (index < 0 || index >= _count)
            {
                charsWritten = 0;
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            var name = new ReadOnlySpan<char>(_names, index * MaxDisplayNameLength, _entries[index].DisplayNameLength);
            return PlayerText.CopyTo(name, destination, out charsWritten);
        }

        // Starts a read into the page: the page empties, and only this operation may fill it.
        [HotPath]
        internal void BeginRead(OperationHandle reader)
        {
            _reader = reader;
            Clear();
        }

        // True when this operation is the read that may fill the page.
        [HotPath]
        internal bool IsReadBy(OperationHandle operation) => _reader == operation;

        [HotPath]
        internal void Clear()
        {
            _count = 0;
            _skippedCount = 0;
            _totalEntryCount = 0;
            _version = 0;
        }

        [HotPath]
        internal void SetBoard(long totalEntryCount, long version)
        {
            _totalEntryCount = totalEntryCount;
            _version = version;
        }

        // Adds a row, and copies its display name into the page. A full page counts the row as skipped.
        [HotPath]
        internal void Add(in LeaderboardEntry row, string displayName)
        {
            if (_count == _entries.Length)
            {
                _skippedCount++;
                return;
            }

            int nameLength = StoreName(_count, displayName);
            _entries[_count] = row.WithDisplayNameLength(nameLength);
            _count++;
        }

        // Counts a row of PlayFab's answer that the page cannot hold.
        [HotPath]
        internal void Skip()
        {
            _skippedCount++;
        }

        // Copies at most MaxDisplayNameLength characters of the name
        // into the slot of the row, and returns the number copied.
        [HotPath]
        private int StoreName(int row, string displayName)
        {
            if (displayName is null)
            {
                return 0;
            }

            int length = Math.Min(displayName.Length, MaxDisplayNameLength);
            if (length < displayName.Length && char.IsHighSurrogate(displayName[length - 1]))
            {
                length--;
            }

            int offset = row * MaxDisplayNameLength;
            for (int index = 0; index < length; index++)
            {
                _names[offset + index] = displayName[index];
            }

            return length;
        }
    }
}
