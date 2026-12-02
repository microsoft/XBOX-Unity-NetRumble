// The game's adapter of XBOX activities, friends, recent players and the invite window, through Unity's GDK package.
// Ported from Godot NetRumble activity_service.gd, platform_session.gd, social_service.gd and nr_friend_list.gd, and
// from MonoGame NetRumble GameCoreSocialService.cs and GameCoreActivityService.cs.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NetRumble.Platform;
using NetRumble.Platform.Social;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// NetRumble's adapter of XBOX multiplayer activity, through Unity's GDK package and the services context of
    /// <see cref="XboxServicesHost"/>: the player's activity (<see cref="IActivityWriter"/>), one player's activity
    /// (<see cref="IActivityLookup"/>), the friends and their activities (<see cref="IFriendActivities"/>), the recent
    /// players (<see cref="IRecentPlayers"/>) and the system's invitation window (<see cref="IInviteWindow"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Requests.</b> Each call returns a <see cref="RequestId"/> at once, and <see cref="Update"/> starts its work.
    /// Each request gets exactly one answer, from <see cref="Update"/>, on the main thread. XBOX services limit each of
    /// their calls (30 seconds for each HTTP attempt and a 20-second retry window, the defaults in the GDK headers),
    /// so no request has a deadline here, and no failed call is tried again here: the game decides what comes next.
    /// </para>
    /// <para>
    /// <b>The activity.</b> A write sends the connection string, the restriction (followers,
    /// or invited players only), the two numbers of players, cross-platform join on, and a group ID:
    /// the first 32 hexadecimal characters of the SHA-256 of the connection string's UTF-8 bytes,
    /// so every member of a session sends the same value, and the value changes only with the lobby. Before each write,
    /// the adapter checks the limits of the multiplayer activity: a connection string under 512 characters,
    /// a group ID under 128, at most 100 players, and at least 2 as the most players. It sends no write that
    /// breaks one, and answers it with <see cref="PlatformStatus.Unavailable"/>, because no retry can fix it.
    /// </para>
    /// <para>
    /// <b>The friends.</b> One read serves the list of friends to join and the friends' profile cards. It reads every
    /// person whom the player follows, page by page, and their activities in this game, 30 players for each call.
    /// Then it reads, with one call, the profiles of the people whom a list shows: each friend whose relationship with
    /// the player goes both ways, and each person with a match that the player can join now, once. With nobody to read,
    /// it makes no more call. Each person and each activity holds the Xbox user ID that XBOX services gave,
    /// for the profile card and the gamer picture. It keeps nothing after its answer, and it gives every person
    /// whom a profile names, and every activity of those people: the game decides which match it can join.
    /// </para>
    /// <para>
    /// <b>One player's activity.</b> A look-up reads the activity of the player that a request names, with no filter
    /// for a full match. A request that names no valid player, or names the local player, gets "none" with no read.
    /// </para>
    /// <para>
    /// <b>The recent players.</b> <see cref="IRecentPlayers.Add"/> keeps a confirmed Xbox user ID in a batch,
    /// once, as an ordinary meeting; <see cref="IRecentPlayers.Flush"/> hands the batch to XBOX services and
    /// sends it with one call. <see cref="ForgetAccount"/> drops the batch at a sign-out or a change of account.
    /// </para>
    /// <para>
    /// <b>Records.</b> The host of the Gaming Runtime and <see cref="XboxServicesHost"/>
    /// each keep a record of a call until its callback has run, so neither the runtime nor
    /// XBOX services stop under it. The window works with its own copy of the user's handle.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK calls. In every other build,
    /// and while the Gaming Runtime does not run, each request ends with <see cref="PlatformStatus.Unavailable"/>.
    /// A connection string, a group ID, an Xbox user ID and a gamertag never go into a line, a <c>ToString</c> or a
    /// result's diagnostics: a failure names the GDK call and its code only. Use the adapter on the main thread only.
    /// </para>
    /// </remarks>
    public sealed partial class XboxActivity
        : IActivityWriter, IActivityLookup, IFriendActivities, IRecentPlayers, IInviteWindow
    {
        /// <summary>
        /// The longest connection string that the multiplayer activity takes: it must be under 512 characters.
        /// </summary>
        internal const int MaxConnectionStringChars = 511;

        /// <summary>
        /// The longest group ID that the multiplayer activity takes: it must be under 128 characters.
        /// </summary>
        internal const int MaxGroupIdChars = 127;

        /// <summary>The characters of the group ID: the first half of the SHA-256, in hexadecimal.</summary>
        internal const int GroupIdChars = 32;

        // The numbers of players that the multiplayer activity takes, when the activity gives them.
        private const int LeastMostPlayers = 2;
        private const int MostPlayers = 100;

        // The size of a page of the people whom the player follows:
        // zero asks for all of them, and a next page brings any rest.
        private const uint EveryPerson = 0;

        /// <summary>
        /// The players of one read of activities, and of one read of the profiles of the gamer pictures.
        /// </summary>
        /// <remarks>The friends read asks for all of its profiles with one call.</remarks>
        internal const int PlayersPerCall = 30;

        private readonly GamingRuntimeHost _runtime;
        private readonly XboxServicesHost _services;
        private readonly XboxUsers _users;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly List<Call> _calls = new List<Call>();
        private readonly List<Call> _answered = new List<Call>();
        private readonly List<ulong> _recentPlayers = new List<ulong>();
        private Action<RequestId, PlatformResult>? _writeCompleted;
        private Action<RequestId, ActivityLookupResult>? _lookUpCompleted;
        private Action<RequestId, FriendActivitiesResult>? _friendsCompleted;
        private Action<RequestId, PlatformResult>? _flushCompleted;
        private Action<RequestId, PlatformResult>? _windowClosed;
        private long _lastRequest;
        private bool _disposed;

        /// <param name="runtime">The host of the Gaming Runtime, whose queue runs the callbacks of the calls.</param>
        /// <param name="services">The game's XBOX services, which give the services context.</param>
        /// <param name="users">The XBOX user of the game, whose handle opens the invitation window.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxActivity(GamingRuntimeHost runtime, XboxServicesHost services, XboxUsers users)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _users = users ?? throw new ArgumentNullException(nameof(users));
        }

        event Action<RequestId, PlatformResult>? IActivityWriter.Completed
        {
            add => _writeCompleted += value;
            remove => _writeCompleted -= value;
        }

        event Action<RequestId, ActivityLookupResult>? IActivityLookup.Completed
        {
            add => _lookUpCompleted += value;
            remove => _lookUpCompleted -= value;
        }

        event Action<RequestId, FriendActivitiesResult>? IFriendActivities.Completed
        {
            add => _friendsCompleted += value;
            remove => _friendsCompleted -= value;
        }

        event Action<RequestId, PlatformResult>? IRecentPlayers.FlushCompleted
        {
            add => _flushCompleted += value;
            remove => _flushCompleted -= value;
        }

        event Action<RequestId, PlatformResult>? IInviteWindow.Closed
        {
            add => _windowClosed += value;
            remove => _windowClosed -= value;
        }

        RequestId IActivityWriter.Publish(in ActivityContent content) => Add(new WriteCall(NextRequest(), content));

        RequestId IActivityWriter.Clear() => Add(new WriteCall(NextRequest(), null));

        RequestId IActivityLookup.ReadActivity(JoinRequest request) => Add(new LookUpCall(NextRequest(), request));

        RequestId IFriendActivities.ReadActivities() => Add(new FriendsCall(NextRequest()));

        void IRecentPlayers.Add(string confirmedXboxUserId)
        {
            _thread.Verify();

            if (TryParseXboxUserId(confirmedXboxUserId, out var xboxUserId) && !_recentPlayers.Contains(xboxUserId))
            {
                _recentPlayers.Add(xboxUserId);
            }
        }

        RequestId IRecentPlayers.Flush()
        {
            _thread.Verify();

            if (_recentPlayers.Count == 0)
            {
                return RequestId.None;
            }

            var batch = _recentPlayers.ToArray();
            _recentPlayers.Clear();
            return Add(new FlushCall(NextRequest(), batch));
        }

        RequestId IInviteWindow.Show() => Add(new WindowCall(NextRequest()));

        /// <summary>
        /// The group ID of an activity: the first <see cref="GroupIdChars"/> hexadecimal characters
        /// of the SHA-256 of the connection string's UTF-8 bytes. Never write it anywhere.
        /// </summary>
        internal static string GroupIdOf(string connectionString)
        {
            byte[] hash;

            using (var sha = SHA256.Create())
            {
                hash = sha.ComputeHash(Encoding.UTF8.GetBytes(connectionString));
            }

            var text = new StringBuilder(GroupIdChars);

            for (var index = 0; index < GroupIdChars / 2; index++)
            {
                text.Append(hash[index].ToString("x2", CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        /// <summary>True when a write of the activity keeps every limit of the multiplayer activity.</summary>
        internal static bool KeepsLimits(in ActivityContent content, string groupId)
            => content.ConnectionString.Length <= MaxConnectionStringChars
                && groupId.Length <= MaxGroupIdChars
                && content.MaxPlayers >= LeastMostPlayers
                && content.MaxPlayers <= MostPlayers
                && content.CurrentPlayers <= MostPlayers;

        /// <summary>
        /// A sign-out or a change of account: drops the batch of recent players,
        /// which the earlier account met. A call that runs still ends, and the game ignores its answer.
        /// </summary>
        public void ForgetAccount()
        {
            _thread.Verify();
            _recentPlayers.Clear();
        }

        /// <summary>
        /// Starts the work of each new request, and the next step of a request
        /// whose step has ended, and answers each request whose work has ended.
        /// Call it once a frame, after the host of the Gaming Runtime has run the GDK callbacks.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            for (var index = 0; index < _calls.Count; index++)
            {
                var call = _calls[index];

                if (!_disposed)
                {
                    call.Step(this);
                }

                if (call.TakeAnswer())
                {
                    _answered.Add(call);
                }

                if (call.IsDone)
                {
                    _calls.RemoveAt(index);
                    index--;
                }
            }

            // The answers go out after the list is settled, so a handler may make another request at once.
            // A handler that ends the adapter drops the answers that are left.
            for (var index = 0; index < _answered.Count && !_disposed; index++)
            {
                _answered[index].Raise(this);
            }

            _answered.Clear();
        }

        /// <summary>
        /// The end of the game: starts no more work, and drops every answer.
        /// A call that runs stays XBOX services' own, and its callback still ends its records.
        /// Call it before the host of the Gaming Runtime stops. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _recentPlayers.Clear();

            for (var index = _calls.Count - 1; index >= 0; index--)
            {
                _calls[index].Drop();

                if (_calls[index].IsDone)
                {
                    _calls.RemoveAt(index);
                }
            }
        }

        private RequestId NextRequest()
        {
            _thread.Verify();

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(XboxActivity));
            }

            _lastRequest++;
            return new RequestId(_lastRequest);
        }

        private RequestId Add(Call call)
        {
            _calls.Add(call);
            return call.Request;
        }

        private static bool TryParseXboxUserId(string? text, out ulong xboxUserId)
        {
            xboxUserId = 0;
            return JoinRequest.IsXboxUserId(text)
                && ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out xboxUserId)
                && xboxUserId != 0;
        }

        private bool IsLocalPlayer(ulong xboxUserId)
            => TryParseXboxUserId(_users.CurrentUser?.XboxUserId, out var local) && local == xboxUserId;

        private static PlatformResult NotInThisBuild()
            => PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");

#if MICROSOFT_GDK_SUPPORT
        // The context of the signed-in player, with the host's record of a call that starts now. Null with the failure
        // when no call can start: the runtime does not run, XBOX services do not run, or no player is signed in.
        private Gdk.XblContextHandle? BeginServicesCall(Call call, out PlatformResult failure)
        {
            if (!_runtime.IsRunning)
            {
                failure = PlatformResult.Fail(PlatformStatus.Unavailable, "The Xbox Gaming Runtime does not run.");
                return null;
            }

            var context = _services.TryGetContext(out var handle);

            if (context.Failed || handle is null)
            {
                failure = context.Failed
                    ? context
                    : PlatformResult.Fail(PlatformStatus.Failed, "XBOX services gave no context.");
                return null;
            }

            call.Begin(_runtime.BeginCall(), _services);
            failure = PlatformResult.Ok();
            return handle;
        }

        // The result of a GDK call: Ok, or a failure that names the call and its code only.
        private static PlatformResult ResultOf(string gdkCall, int hresult)
            => Gdk.HR.SUCCEEDED(hresult)
                ? PlatformResult.Ok()
                : PlatformResult.Fail(PlatformStatus.Failed, GdkCallText.Describe(gdkCall, hresult));

        private static Gdk.XblMultiplayerActivityJoinRestriction RestrictionOf(ActivityJoinRestriction restriction)
            => restriction == ActivityJoinRestriction.InvitedOnly
                ? Gdk.XblMultiplayerActivityJoinRestriction.InviteOnly
                : Gdk.XblMultiplayerActivityJoinRestriction.Followed;
#endif
    }
}
