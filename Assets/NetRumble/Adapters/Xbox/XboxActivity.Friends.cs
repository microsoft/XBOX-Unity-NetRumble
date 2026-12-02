// The friends call: it reads the activities of the player's friends, page by page.
// Ported from Godot NetRumble activity_service.gd, platform_session.gd, social_service.gd and nr_friend_list.gd, and
// from MonoGame NetRumble GameCoreSocialService.cs and GameCoreActivityService.cs.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using NetRumble.Platform;
using NetRumble.Platform.Social;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    public sealed partial class XboxActivity
    {
        private sealed class FriendsCall : Call
        {
            private readonly List<Friend> _named = new List<Friend>();
            private readonly List<FriendActivity> _found = new List<FriendActivity>();
            private PlatformResult _result;
#if MICROSOFT_GDK_SUPPORT
            private readonly HashSet<ulong> _people = new HashSet<ulong>();
            private readonly List<ulong> _followed = new List<ulong>();
            private readonly HashSet<ulong> _friends = new HashSet<ulong>();
            private readonly List<Gdk.XblMultiplayerActivityInfo> _activities =
                new List<Gdk.XblMultiplayerActivityInfo>();
            private readonly List<ulong> _shown = new List<ulong>();
            private readonly Dictionary<ulong, string> _names = new Dictionary<ulong, string>();
            private Gdk.XblSocialRelationshipResult? _page;
            private FriendsStep _step;
            private int _next;
#endif

            public FriendsCall(RequestId request)
                : base(request)
            {
            }

#if MICROSOFT_GDK_SUPPORT
            private enum FriendsStep : byte
            {
                Relationships = 0,
                Activities = 1,
                Names = 2,
            }
#endif

            public override void Raise(XboxActivity owner)
                => owner._friendsCompleted?.Invoke(
                    Request,
                    new FriendActivitiesResult(_result, _named.ToArray(), _found.ToArray()));

            protected override void Start(XboxActivity owner)
            {
#if MICROSOFT_GDK_SUPPORT
                if (!TryParseXboxUserId(owner._users.CurrentUser?.XboxUserId, out var local))
                {
                    Finish(
                        PlatformResult.Fail(
                            PlatformStatus.NotSignedIn,
                            "No XBOX user is there, so no friend can be read."));
                    return;
                }

                var context = owner.BeginServicesCall(this, out var failure);

                if (context is null)
                {
                    Finish(failure);
                    return;
                }

                _step = FriendsStep.Relationships;
                Gdk.SDK.XBL.XblSocialGetSocialRelationshipsAsync(
                    context,
                    local,
                    Gdk.XblSocialRelationshipFilter.All,
                    0,
                    EveryPerson,
                    ReceiveRelationships);
#else
                Finish(NotInThisBuild());
#endif
            }

#if MICROSOFT_GDK_SUPPORT
            // After each page of the people, the next page while one is due; then their activities,
            // 30 at a time; then, with one call, the profiles of the people whom a list shows.
            protected override void Continue(XboxActivity owner)
            {
                if (_page is { } page)
                {
                    ReadNextPage(owner, page);
                    return;
                }

                if (_step == FriendsStep.Relationships)
                {
                    _next = 0;
                    _step = FriendsStep.Activities;
                }

                if (_step == FriendsStep.Activities)
                {
                    if (_next < _followed.Count)
                    {
                        ReadActivities(owner);
                        return;
                    }

                    _step = FriendsStep.Names;
                    ChooseShown();

                    // With nobody to show, the read asks for no profile: a call of profiles needs at least one player.
                    if (_shown.Count > 0)
                    {
                        ReadNames(owner);
                        return;
                    }
                }

                Collect();
                Finish(PlatformResult.Ok());
            }

            // A dropped read between two pages closes the page that it kept.
            // During a page's call, the callback closes it.
            protected override void ReleaseHeld()
            {
                if (!IsWaiting)
                {
                    ClosePage();
                }
            }

            private void ReadNextPage(XboxActivity owner, Gdk.XblSocialRelationshipResult page)
            {
                var context = owner.BeginServicesCall(this, out var failure);

                if (context is null)
                {
                    Finish(failure);
                    return;
                }

                Gdk.SDK.XBL.XblSocialRelationshipResultGetNextAsync(context, page, EveryPerson, ReceiveNextPage);
            }

            // The profiles of the people whom a list shows, with one call, for their names.
            private void ReadNames(XboxActivity owner)
            {
                var context = owner.BeginServicesCall(this, out var failure);

                if (context is null)
                {
                    Finish(failure);
                    return;
                }

                Gdk.SDK.XBL.XblProfileGetUserProfilesAsync(context, _shown.ToArray(), ReceiveNames);
            }

            // The activities of the next 30 people.
            private void ReadActivities(XboxActivity owner)
            {
                var count = Math.Min(PlayersPerCall, _followed.Count - _next);
                var batch = new ulong[count];
                _followed.CopyTo(_next, batch, 0, count);
                _next += count;

                var context = owner.BeginServicesCall(this, out var failure);

                if (context is null)
                {
                    Finish(failure);
                    return;
                }

                Gdk.SDK.XBL.XblMultiplayerActivityGetActivityAsync(context, batch, ReceiveActivities);
            }

            private void ReceiveRelationships(int hresult, Gdk.XblSocialRelationshipResult? page)
            {
                ReadPage("XblSocialGetSocialRelationshipsAsync", hresult, page);
                EndCall();
            }

            // The earlier page stays open until its next page has come, because the call of the next page reads it.
            private void ReceiveNextPage(int hresult, Gdk.XblSocialRelationshipResult? page)
            {
                ClosePage();
                ReadPage("XblSocialRelationshipResultGetNextAsync", hresult, page);
                EndCall();
            }

            // Adds the people of one page, and keeps the page only while a next page is due.
            private void ReadPage(string gdkCall, int hresult, Gdk.XblSocialRelationshipResult? page)
            {
                if (Gdk.HR.FAILED(hresult) || page is null)
                {
                    Finish(ResultOf(gdkCall, Gdk.HR.FAILED(hresult) ? hresult : Gdk.HR.E_FAIL));
                    return;
                }

                var known = _people.Count;
                var read = AddPeople(page, out var hasNext);

                // A page that adds nobody ends the pages, so a wrong "next" cannot make the read go on without an end.
                if (read.Failed || !hasNext || _people.Count == known || IsDropped)
                {
                    Gdk.SDK.XBL.XblSocialRelationshipResultCloseHandle(page);
                }
                else
                {
                    _page = page;
                }

                if (read.Failed)
                {
                    Finish(read);
                }
            }

            // Adds each person of the page once, marks the friends among them, and tells whether a next page is due.
            private PlatformResult AddPeople(Gdk.XblSocialRelationshipResult page, out bool hasNext)
            {
                hasNext = false;
                int read = Gdk.SDK.XBL.XblSocialRelationshipResultGetRelationships(page, out var people);

                if (Gdk.HR.FAILED(read))
                {
                    return ResultOf("XblSocialRelationshipResultGetRelationships", read);
                }

                if (people is not null)
                {
                    foreach (var person in people)
                    {
                        if (person is null || person.XboxUserId == 0 || !_people.Add(person.XboxUserId))
                        {
                            continue;
                        }

                        _followed.Add(person.XboxUserId);

                        // A friend, whose relationship goes both ways,
                        // shows in the friends' profiles also with no match.
                        if (person.IsFriend)
                        {
                            _friends.Add(person.XboxUserId);
                        }
                    }
                }

                return ResultOf(
                    "XblSocialRelationshipResultHasNext",
                    Gdk.SDK.XBL.XblSocialRelationshipResultHasNext(page, out hasNext));
            }

            private void ClosePage()
            {
                var page = _page;
                _page = null;

                if (page is not null)
                {
                    Gdk.SDK.XBL.XblSocialRelationshipResultCloseHandle(page);
                }
            }

            private void ReceiveActivities(int hresult, Gdk.XblMultiplayerActivityInfo[]? activities)
            {
                if (Gdk.HR.FAILED(hresult))
                {
                    Finish(ResultOf("XblMultiplayerActivityGetActivityAsync", hresult));
                }
                else if (activities is not null)
                {
                    foreach (var activity in activities)
                    {
                        if (activity is not null && activity.Xuid != 0)
                        {
                            _activities.Add(activity);
                        }
                    }
                }

                EndCall();
            }

            private void ReceiveNames(int hresult, Gdk.XblUserProfile[]? profiles)
            {
                if (Gdk.HR.FAILED(hresult))
                {
                    Finish(ResultOf("XblProfileGetUserProfilesAsync", hresult));
                }
                else if (profiles is not null)
                {
                    foreach (var profile in profiles)
                    {
                        if (profile is null)
                        {
                            continue;
                        }

                        // The gamertag, else the display name for games, as the list shows it. Never an ID.
                        var name = profile.Gamertag?.Trim() ?? string.Empty;
                        name = name.Length > 0 ? name : profile.GameDisplayName?.Trim() ?? string.Empty;

                        if (name.Length > 0 && !_names.ContainsKey(profile.XboxUserId))
                        {
                            _names.Add(profile.XboxUserId, name);
                        }
                    }
                }

                EndCall();
            }

            // The people whom a list shows, each once, in the order of the pages:
            // every friend, for the friends' profile cards, and each person with a
            // match that the player can join now, for the list of friends to join.
            private void ChooseShown()
            {
                var joinable = new HashSet<ulong>();

                foreach (var activity in _activities)
                {
                    if (FriendActivity.CanJoin(
                        ConnectionStringOf(activity),
                        PlayersOf(activity.CurrentPlayers),
                        PlayersOf(activity.MaxPlayers)))
                    {
                        joinable.Add(activity.Xuid);
                    }
                }

                foreach (var person in _followed)
                {
                    if (_friends.Contains(person) || joinable.Contains(person))
                    {
                        _shown.Add(person);
                    }
                }
            }

            // Each person shown whose name came, with the Xbox user ID from XBOX services,
            // and each activity of those people. A person with no name cannot show in a list.
            private void Collect()
            {
                var named = new Dictionary<ulong, Friend>(_names.Count);

                foreach (var xboxUserId in _shown)
                {
                    if (_names.TryGetValue(xboxUserId, out var name))
                    {
                        var friend = new Friend(name, xboxUserId.ToString(CultureInfo.InvariantCulture));
                        named.Add(xboxUserId, friend);
                        _named.Add(friend);
                    }
                }

                foreach (var activity in _activities)
                {
                    if (!named.TryGetValue(activity.Xuid, out var friend))
                    {
                        continue;
                    }

                    _found.Add(new FriendActivity(
                        friend.Gamertag,
                        friend.XboxUserId,
                        ConnectionStringOf(activity),
                        PlayersOf(activity.CurrentPlayers),
                        PlayersOf(activity.MaxPlayers)));
                }
            }

            private static string ConnectionStringOf(Gdk.XblMultiplayerActivityInfo activity)
                => activity.ConnectionString?.Trim() ?? string.Empty;

            private static int PlayersOf(uint players) => (int)Math.Min(players, int.MaxValue);
#endif

            private void Finish(PlatformResult result)
            {
#if MICROSOFT_GDK_SUPPORT
                ClosePage();
#endif
                _result = result;

                // A failed read gives no friend and no activity.
                if (result.Failed)
                {
                    _named.Clear();
                    _found.Clear();
                }

                Answer();
            }
        }
    }
}
