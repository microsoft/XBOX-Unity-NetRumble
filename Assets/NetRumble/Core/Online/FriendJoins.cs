// The game's list of friends to join: one read at a time, at most one each 30 s, with only matches the player can join.
// Ported from Godot NetRumble activity_service.gd, social_service.gd and nr_friend_list.gd, and from MonoGame
// NetRumble FriendList.cs, ProfileList.cs and GameCoreSocialService.cs.
#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Social;

namespace NetRumble.Core.Online
{
    /// <summary>Where the game's list of friends to join is.</summary>
    public enum FriendJoinsState : byte
    {
        /// <summary>The list does not show.</summary>
        Closed = 0,

        /// <summary>
        /// The list shows, and a read of the friends' activities runs. The screen says that it looks for friends.
        /// </summary>
        Reading = 1,

        /// <summary>The list shows the friends whom the player can join now. It may be empty.</summary>
        Ready = 2,

        /// <summary>The read failed. The list shows no friend, and the player can read again.</summary>
        Failed = 3,
    }

    /// <summary>
    /// The game's list of friends to join. It reads the player's friends and their activities in this game,
    /// keeps only the matches that the player can join now, and gives the request to join the
    /// friend whom the player chooses, and the people whose profile card the player can open.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only joinable matches.</b> A match with no connection string has no way in, and a match whose
    /// players fill it has no room, so the list leaves both out (<see cref="FriendActivity.IsJoinable"/>).
    /// The friends come sorted by gamertag. The screens show each gamertag only through the one
    /// function that makes every player name on screen, which masks it when a run masks identities.
    /// </para>
    /// <para>
    /// <b>One read each 30 s.</b> One read serves this list and the friends' profile cards. It asks XBOX services for
    /// every person whom the player follows, page by page, then for their activities, 30 players for each query, and
    /// then, with one call, for the profiles of the people whom a list shows. With nobody to ask about, it asks nothing
    /// more. The certification fails a title at 200 queries of activities, or 300 social reads or 300 profile reads,
    /// of one player within 300 s (XR-132). So a read starts at most once in <see cref="ReadWait"/>, which allows at
    /// most 11 reads within 300 s: at most 11 profile reads, and at most 198 queries of activities for a player who
    /// follows up to 540 people. The list keeps the answer of its last read. Within the wait from the start of that
    /// read, an open of the list and a Refresh show that answer again and start no read (<see cref="AnswerKept"/>);
    /// after the wait, they read at once. <see cref="CanReadAgain"/> tells the screen when its Refresh may read again.
    /// </para>
    /// <para>
    /// <b>Kept for the same account only.</b> The friend list belongs to the platform, so the list keeps only the
    /// answer of its last read, and it shows that answer only while the list shows. A change of the signed-in player
    /// forgets it, and the answer of a read that runs at that change is not kept (<see cref="AccountChanged"/>).
    /// </para>
    /// <para>
    /// <b>The entry decides.</b> The list asks the platform nothing about the player's privileges. A choice becomes a
    /// request to join, and the join of that request passes the one online entry check, with the platform's window for
    /// a privilege that the window can fix.
    /// </para>
    /// <para>
    /// <b>The profile cards.</b> As MonoGame NetRumble's list does, the answer also
    /// gives the people whose profile card the player can open (<see cref="Profiles"/>):
    /// every friend whose relationship with the player goes both ways, with an activity in this game or not,
    /// and each person whom this list shows, so each name of the list has a card, once.
    /// </para>
    /// <para>
    /// <b>One read at a time.</b> XBOX services limit each of their calls. The counts of the reads that
    /// began and that ended, and an event when each one begins and ends, show a read that never ends.
    /// A read that answers after the list closed gives the answer that a reopen within the wait shows.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class FriendJoins
    {
        /// <summary>
        /// The least time from the start of one read to the start of the next: at most 11 reads within any 300 s,
        /// so a player who follows up to 540 people stays below the certification's limit of 200 queries of activities.
        /// </summary>
        public static readonly TimeSpan ReadWait = TimeSpan.FromSeconds(30);

        // One comparison for each kind of entry, so a sort allocates no delegate.
        private static readonly Comparison<FriendActivity> ByGamertag
            = (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Gamertag, right.Gamertag);

        private static readonly Comparison<Friend> FriendsByGamertag
            = (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Gamertag, right.Gamertag);

        private static readonly IReadOnlyList<FriendActivity> NoFriends = Array.Empty<FriendActivity>();
        private static readonly IReadOnlyList<Friend> NoProfiles = Array.Empty<Friend>();

        private readonly IFriendActivities _friends;
        private readonly IMonotonicClock _clock;
        private readonly List<FriendActivity> _joinable = new List<FriendActivity>();
        private readonly ReadOnlyCollection<FriendActivity> _joinableView;
        private readonly List<Friend> _profiles = new List<Friend>();
        private readonly ReadOnlyCollection<Friend> _profilesView;
        private RequestId _read;
        private FriendJoinsState _state;
        private PlatformResult _lastOutcome;
        private int _lastActivityCount;
        private int _readsBegun;
        private int _readsEnded;

        // The state that the answer of the last read gives:
        // Ready or Failed, or Closed while there is no answer to show.
        private FriendJoinsState _answer;

        // The moment from which a read may start again:
        // the start of the last read and the wait. The default has passed.
        private Deadline _readsAgain;

        // False when the signed-in player changed while the read ran, so its answer is not kept.
        private bool _keepsRunningAnswer = true;
        private string? _accountId;

        /// <param name="friends">The friends and their activities.</param>
        /// <param name="clock">The game's monotonic clock, for the wait between two reads.</param>
        /// <exception cref="ArgumentNullException"><paramref name="friends"/>
        /// or <paramref name="clock"/> is null.</exception>
        public FriendJoins(IFriendActivities friends, IMonotonicClock clock)
        {
            _friends = friends ?? throw new ArgumentNullException(nameof(friends));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _joinableView = _joinable.AsReadOnly();
            _profilesView = _profiles.AsReadOnly();
            _friends.Completed += OnReadCompleted;
        }

        /// <summary>Something that the list shows changed: the state or the friends. Read them again.</summary>
        public event Action? Changed;

        /// <summary>A read of the friends' activities began. Raised once for each read.</summary>
        public event Action? ReadBegun;

        /// <summary>
        /// A read of the friends' activities ended: how it ended, and how many of its matches the player can join now
        /// (none after a failed read). Raised once for each read, also for a read that answered after the list closed.
        /// </summary>
        public event Action<PlatformResult, int>? ReadEnded;

        /// <summary>
        /// The list opened, or the player chose Refresh, within the wait, so the list shows the answer of its last
        /// read again and starts no read: how that read ended, and how many of its matches the player can join.
        /// </summary>
        public event Action<PlatformResult, int>? AnswerKept;

        /// <summary>Where the list is.</summary>
        public FriendJoinsState State => _state;

        /// <summary>
        /// The friends whom the player can join now, sorted by gamertag.
        /// Empty unless the state is <see cref="FriendJoinsState.Ready"/>.
        /// </summary>
        public IReadOnlyList<FriendActivity> Friends => _state == FriendJoinsState.Ready ? _joinableView : NoFriends;

        /// <summary>
        /// The people of the last read whose profile card the player can open: every friend,
        /// with an activity in this game or not, and each person whom the list shows, once,
        /// sorted by gamertag. Empty unless the state is <see cref="FriendJoinsState.Ready"/>.
        /// </summary>
        public IReadOnlyList<Friend> Profiles => _state == FriendJoinsState.Ready ? _profilesView : NoProfiles;

        /// <summary>How the last read ended.</summary>
        public PlatformResult LastOutcome => _lastOutcome;

        /// <summary>
        /// The activities that the last read gave, before the list left out the matches that the player cannot join.
        /// </summary>
        public int LastActivityCount => _lastActivityCount;

        /// <summary>
        /// The reads that began. With <see cref="ReadsEnded"/>, the log shows a read that never ends.
        /// </summary>
        public int ReadsBegun => _readsBegun;

        /// <summary>The reads that ended.</summary>
        public int ReadsEnded => _readsEnded;

        /// <summary>
        /// True once <see cref="ReadWait"/> has passed since the start
        /// of the last read, so an open or a Refresh reads again.
        /// </summary>
        public bool CanReadAgain => _readsAgain.HasPassed(_clock);

        /// <summary>
        /// The list opened, or the player chose Refresh. While an earlier read still runs, the list waits for that
        /// read instead of starting a second one. Within the wait from the start of the last read, the list shows
        /// that read's answer again and starts no read; after the wait, it reads the friends' activities again.
        /// </summary>
        public void Refresh()
        {
            if (!_read.IsNone)
            {
                _state = FriendJoinsState.Reading;
            }
            else if (_answer != FriendJoinsState.Closed && !CanReadAgain)
            {
                _state = _answer;
                AnswerKept?.Invoke(_lastOutcome, _joinable.Count);
            }
            else
            {
                StartRead();
            }

            Changed?.Invoke();
        }

        /// <summary>
        /// The list closed. It keeps the answer of its last read for
        /// a reopen within the wait, and a read that runs still ends.
        /// </summary>
        public void Close()
        {
            _state = FriendJoinsState.Closed;
            Changed?.Invoke();
        }

        /// <summary>
        /// The signed-in player changed. A sign-out or another account forgets the answer of the last read, which is
        /// out of the new account's reach, and the answer of a read that runs is not kept. The next open reads at once.
        /// </summary>
        /// <param name="player">The player who is signed in now, or null after a sign-out.</param>
        public void AccountChanged(PlatformUser? player)
        {
            var account = player?.LocalId;

            if (string.Equals(_accountId, account, StringComparison.Ordinal))
            {
                return;
            }

            _accountId = account;
            ForgetAnswer();
            _keepsRunningAnswer = _read.IsNone;
            _readsAgain = default;

            if (_state != FriendJoinsState.Closed)
            {
                _state = FriendJoinsState.Failed;
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// The player chose a friend in the list: gives the request to join that friend's match. False, with the empty
        /// request, unless the list is ready and <paramref name="index"/> names one of its friends.
        /// </summary>
        public bool TryChoose(int index, out JoinRequest request)
        {
            if (_state != FriendJoinsState.Ready || index < 0 || index >= _joinable.Count)
            {
                request = default;
                return false;
            }

            request = JoinRequest.WithConnectionString(JoinRequestKind.FriendList, _joinable[index].ConnectionString);
            return true;
        }

        private void StartRead()
        {
            ForgetAnswer();
            _state = FriendJoinsState.Reading;
            _keepsRunningAnswer = true;
            _readsBegun++;
            _readsAgain = Deadline.After(_clock, ReadWait);
            _read = _friends.ReadActivities();
            ReadBegun?.Invoke();
        }

        private void ForgetAnswer()
        {
            _joinable.Clear();
            _profiles.Clear();
            _answer = FriendJoinsState.Closed;
        }

        private void OnReadCompleted(RequestId request, FriendActivitiesResult result)
        {
            if (request.IsNone || request != _read)
            {
                return;
            }

            _read = RequestId.None;
            _readsEnded++;
            ReadEnded?.Invoke(result.Outcome, CountJoinable(result));

            if (!_keepsRunningAnswer)
            {
                // The answer belonged to the earlier account. A list that waits for it reads again for the new account.
                _keepsRunningAnswer = true;
                if (_state == FriendJoinsState.Reading)
                {
                    StartRead();
                    Changed?.Invoke();
                }

                return;
            }

            _lastOutcome = result.Outcome;
            _lastActivityCount = result.Activities.Count;
            KeepAnswer(result);

            if (_state == FriendJoinsState.Reading)
            {
                _state = _answer;
                Changed?.Invoke();
            }
        }

        // Keeps the joinable matches of an answer and the people of the profile cards,
        // sorted by gamertag, or none after a failed read.
        private void KeepAnswer(in FriendActivitiesResult result)
        {
            _joinable.Clear();
            _profiles.Clear();

            if (result.Outcome.Failed)
            {
                _answer = FriendJoinsState.Failed;
                return;
            }

            // Loops instead of LINQ, so the read allocates no iterator.
            var activities = result.Activities;
            for (var i = 0; i < activities.Count; i++)
            {
                if (activities[i].IsJoinable)
                {
                    _joinable.Add(activities[i]);
                }
            }

            var friends = result.Friends;
            for (var i = 0; i < friends.Count; i++)
            {
                if (!HasProfile(friends[i]))
                {
                    _profiles.Add(friends[i]);
                }
            }

            _joinable.Sort(ByGamertag);
            _profiles.Sort(FriendsByGamertag);
            _answer = FriendJoinsState.Ready;
        }

        // True when the friends of the profile cards hold the friend already, as MonoGame keeps each friend once.
        private bool HasProfile(in Friend friend)
        {
            for (var i = 0; i < _profiles.Count; i++)
            {
                if (string.Equals(_profiles[i].XboxUserId, friend.XboxUserId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // How many matches of an answer the player can join now:
        // none after a failed read. A loop, so it allocates nothing.
        private static int CountJoinable(in FriendActivitiesResult result)
        {
            if (result.Outcome.Failed)
            {
                return 0;
            }

            var count = 0;
            var activities = result.Activities;
            for (var i = 0; i < activities.Count; i++)
            {
                if (activities[i].IsJoinable)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
