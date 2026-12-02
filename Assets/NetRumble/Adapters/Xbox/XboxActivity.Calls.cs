// Each GDK call of the activity: its start, its callback and its answer.
// Ported from Godot NetRumble activity_service.gd, platform_session.gd, social_service.gd and nr_friend_list.gd, and
// from MonoGame NetRumble GameCoreSocialService.cs and GameCoreActivityService.cs.
#nullable enable

using NetRumble.Platform;
using NetRumble.Platform.Social;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    public sealed partial class XboxActivity
    {
        /// <summary>
        /// One request: its work from the first update to its answer. The GDK calls a callback on
        /// the main thread, in the host's dispatch, or inside the call when the call cannot start.
        /// A callback returns into native code, so it only keeps the result and ends the records, last.
        /// </summary>
        private abstract class Call
        {
            private GdkCall? _record;
            private XboxServicesHost? _services;
            private bool _answerTaken;

            protected Call(RequestId request) => Request = request;

            public RequestId Request { get; }

            /// <summary>
            /// True when nothing of the request is left: it was answered or dropped, and no callback is still to come.
            /// </summary>
            public bool IsDone => (_answerTaken || IsDropped) && !IsWaiting;

            protected bool HasStarted { get; private set; }

            protected bool HasAnswer { get; private set; }

            protected bool IsDropped { get; private set; }

            // True from the start of a GDK call until its callback has run.
            protected bool IsWaiting { get; private set; }

            /// <summary>
            /// Starts the work at the first update, and the next step once a step's callback has run.
            /// </summary>
            public void Step(XboxActivity owner)
            {
                if (HasAnswer || IsDropped || IsWaiting)
                {
                    return;
                }

                if (!HasStarted)
                {
                    HasStarted = true;
                    Start(owner);
                    return;
                }

                Continue(owner);
            }

            /// <summary>True once, when the answer is there to go out.</summary>
            public bool TakeAnswer()
            {
                if (!HasAnswer || _answerTaken || IsDropped)
                {
                    return false;
                }

                _answerTaken = true;
                return true;
            }

            /// <summary>Raises the answer's event.</summary>
            public abstract void Raise(XboxActivity owner);

            /// <summary>The game no longer waits for the answer.</summary>
            public void Drop()
            {
                IsDropped = true;
                ReleaseHeld();
            }

            /// <summary>Records a GDK call that starts now.</summary>
            public void Begin(GdkCall record, XboxServicesHost? services)
            {
                _record = record;
                _services = services;
                services?.BeginCall();
                IsWaiting = true;
            }

            protected abstract void Start(XboxActivity owner);

            /// <summary>The next step after a callback. A call of one step has none.</summary>
            protected virtual void Continue(XboxActivity owner)
            {
            }

            /// <summary>
            /// Frees what a dropped request holds between its steps. A callback that is still to come frees its own.
            /// </summary>
            protected virtual void ReleaseHeld()
            {
            }

            protected void Answer() => HasAnswer = true;

            // Last in each callback: nothing of the call is left open that nobody owns.
            protected void EndCall()
            {
                IsWaiting = false;
                var services = _services;
                var record = _record;
                _services = null;
                _record = null;
                services?.EndCall();
                record?.End();
            }
        }

        private sealed class WriteCall : Call
        {
            private readonly ActivityContent? _content;
            private PlatformResult _result;

            public WriteCall(RequestId request, ActivityContent? content)
                : base(request)
            {
                _content = content;
            }

            public override void Raise(XboxActivity owner) => owner._writeCompleted?.Invoke(Request, _result);

            protected override void Start(XboxActivity owner)
            {
#if MICROSOFT_GDK_SUPPORT
                string? groupId = null;

                if (_content is { } content)
                {
                    groupId = GroupIdOf(content.ConnectionString);

                    if (!KeepsLimits(content, groupId))
                    {
                        Finish(
                            PlatformResult.Fail(
                                PlatformStatus.Unavailable,
                                "The activity breaks a limit of the multiplayer activity, so it was not sent."));
                        return;
                    }
                }

                var context = owner.BeginServicesCall(this, out var failure);

                if (context is null)
                {
                    Finish(failure);
                    return;
                }

                if (_content is { } written)
                {
                    var info = new Gdk.XblMultiplayerActivityInfo
                    {
                        ConnectionString = written.ConnectionString,
                        JoinRestriction = RestrictionOf(written.JoinRestriction),
                        MaxPlayers = (uint)written.MaxPlayers,
                        CurrentPlayers = (uint)written.CurrentPlayers,
                        GroupId = groupId,
                    };

                    Gdk.SDK.XBL.XblMultiplayerActivitySetActivityAsync(context, info, true, ReceiveSet);
                }
                else
                {
                    Gdk.SDK.XBL.XblMultiplayerActivityDeleteActivityAsync(context, ReceiveDelete);
                }
#else
                Finish(NotInThisBuild());
#endif
            }

            private void Finish(PlatformResult result)
            {
                _result = result;
                Answer();
            }

#if MICROSOFT_GDK_SUPPORT
            private void ReceiveSet(int hresult)
            {
                Finish(ResultOf("XblMultiplayerActivitySetActivityAsync", hresult));
                EndCall();
            }

            private void ReceiveDelete(int hresult)
            {
                Finish(ResultOf("XblMultiplayerActivityDeleteActivityAsync", hresult));
                EndCall();
            }
#endif
        }

        private sealed class LookUpCall : Call
        {
            private readonly JoinRequest _request;
            private ActivityLookupResult _result;
#if MICROSOFT_GDK_SUPPORT
            private ulong _player;
#endif

            public LookUpCall(RequestId request, JoinRequest joinRequest)
                : base(request)
            {
                _request = joinRequest;
            }

            public override void Raise(XboxActivity owner) => owner._lookUpCompleted?.Invoke(Request, _result);

            protected override void Start(XboxActivity owner)
            {
#if MICROSOFT_GDK_SUPPORT
                // Only a valid ID of another player is looked up: a request with a connection string needs no look-up.
                if (!_request.NamesFriend
                    || !TryParseXboxUserId(_request.FriendXboxUserId, out _player)
                    || owner.IsLocalPlayer(_player))
                {
                    Finish(
                        ActivityLookupResult.NoMatch(
                            PlatformResult.Fail(
                                PlatformStatus.Failed,
                                "The request names no other player, so no activity was read.")));
                    return;
                }

                var context = owner.BeginServicesCall(this, out var failure);

                if (context is null)
                {
                    Finish(ActivityLookupResult.NoMatch(failure));
                    return;
                }

                Gdk.SDK.XBL.XblMultiplayerActivityGetActivityAsync(context, new[] { _player }, Receive);
#else
                Finish(ActivityLookupResult.NoMatch(NotInThisBuild()));
#endif
            }

            private void Finish(ActivityLookupResult result)
            {
                _result = result;
                Answer();
            }

#if MICROSOFT_GDK_SUPPORT
            private void Receive(int hresult, Gdk.XblMultiplayerActivityInfo[]? activities)
            {
                var result = ResultOf("XblMultiplayerActivityGetActivityAsync", hresult);
                Finish(result.Failed ? ActivityLookupResult.NoMatch(result) : MatchOf(activities));
                EndCall();
            }

            // The player's activity in this game, if it offers a join. A full match counts: the join gives that answer.
            private ActivityLookupResult MatchOf(Gdk.XblMultiplayerActivityInfo[]? activities)
            {
                if (activities is not null)
                {
                    foreach (var activity in activities)
                    {
                        var connectionString = activity?.ConnectionString?.Trim() ?? string.Empty;

                        if (activity is not null && activity.Xuid == _player && connectionString.Length > 0)
                        {
                            return ActivityLookupResult.Match(connectionString);
                        }
                    }
                }

                return ActivityLookupResult.NoMatch(PlatformResult.Ok());
            }
#endif
        }

        private sealed class FlushCall : Call
        {
            private readonly ulong[] _players;
            private PlatformResult _result;

            public FlushCall(RequestId request, ulong[] players)
                : base(request)
            {
                _players = players;
            }

            public override void Raise(XboxActivity owner) => owner._flushCompleted?.Invoke(Request, _result);

            protected override void Start(XboxActivity owner)
            {
#if MICROSOFT_GDK_SUPPORT
                var context = owner.BeginServicesCall(this, out var failure);

                if (context is null)
                {
                    Finish(failure);
                    return;
                }

                // Every match is a free-for-all, so each meeting is an ordinary one.
                var updates = new Gdk.XblMultiplayerActivityRecentPlayerUpdate[_players.Length];

                for (var index = 0; index < _players.Length; index++)
                {
                    updates[index] = new Gdk.XblMultiplayerActivityRecentPlayerUpdate
                    {
                        Xuid = _players[index],
                        EncounterType = Gdk.XblMultiplayerActivityEncounterType.Default,
                    };
                }

                int added = Gdk.SDK.XBL.XblMultiplayerActivityUpdateRecentPlayers(context, updates);

                if (Gdk.HR.FAILED(added))
                {
                    Finish(ResultOf("XblMultiplayerActivityUpdateRecentPlayers", added));
                    EndCall();
                    return;
                }

                Gdk.SDK.XBL.XblMultiplayerActivityFlushRecentPlayersAsync(context, Receive);
#else
                Finish(NotInThisBuild());
#endif
            }

            private void Finish(PlatformResult result)
            {
                _result = result;
                Answer();
            }

#if MICROSOFT_GDK_SUPPORT
            private void Receive(int hresult)
            {
                Finish(ResultOf("XblMultiplayerActivityFlushRecentPlayersAsync", hresult));
                EndCall();
            }
#endif
        }

        private sealed class WindowCall : Call
        {
            private PlatformResult _result;
#if MICROSOFT_GDK_SUPPORT
            private Gdk.XUserHandle? _user;
#endif

            public WindowCall(RequestId request)
                : base(request)
            {
            }

            public override void Raise(XboxActivity owner) => owner._windowClosed?.Invoke(Request, _result);

            protected override void Start(XboxActivity owner)
            {
#if MICROSOFT_GDK_SUPPORT
                if (!owner._runtime.IsRunning)
                {
                    Finish(
                        PlatformResult.Fail(
                            PlatformStatus.Unavailable,
                            "The Xbox Gaming Runtime does not run, so the invitation window cannot open."));
                    return;
                }

                var user = owner._users.UserHandle;

                if (user is null)
                {
                    Finish(
                        PlatformResult.Fail(
                            PlatformStatus.NotSignedIn,
                            "No XBOX user is there, so the invitation window cannot open."));
                    return;
                }

                // The window works with its own copy of the handle,
                // so the game's user can close while the window is open.
                int duplicated = Gdk.SDK.XUserDuplicateHandle(user, out var copy);

                if (Gdk.HR.FAILED(duplicated) || copy is null)
                {
                    Finish(
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            GdkCallText.Describe("XUserDuplicateHandle", duplicated)));
                    return;
                }

                _user = copy;
                Begin(owner._runtime.BeginCall(), null);
                _ = Gdk.SDK.XGameUiShowMultiplayerActivityGameInviteAsync(copy, Receive);
#else
                Finish(NotInThisBuild());
#endif
            }

            private void Finish(PlatformResult result)
            {
                _result = result;
                Answer();
            }

#if MICROSOFT_GDK_SUPPORT
            // The player's close of the window without an invitation is E_ABORT.
            private void Receive(int hresult)
            {
                Finish(
                    hresult == Gdk.HR.E_ABORT
                        ? PlatformResult.Canceled()
                        : ResultOf("XGameUiShowMultiplayerActivityGameInviteAsync", hresult));
                var user = _user;
                _user = null;

                if (user is not null)
                {
                    Gdk.SDK.XUserCloseHandle(user);
                }

                EndCall();
            }
#endif
        }
    }
}
