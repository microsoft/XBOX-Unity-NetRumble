// NetRumble's lobby service over the PlayFab adapter's lobbies: make, change, lock, leave and read lobbies, and owed
// cleanup. Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Adapters.PlayFab.Lobby;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;
using KitLobbyAccess = NetRumble.Adapters.PlayFab.Lobby.LobbyAccess;
using KitLobbyHandle = NetRumble.Adapters.PlayFab.Lobby.LobbyHandle;
using LobbyAccess = NetRumble.Platform.Networking.LobbyAccess;
using LobbyHandle = NetRumble.Platform.Networking.LobbyHandle;
using LobbyView = NetRumble.Platform.Networking.LobbyView;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>A lobby request that the PlayFab adapter failed, for the outcome log.</summary>
    public readonly struct LobbyCallFailure
    {
        internal LobbyCallFailure(string request, string kitError, int code)
        {
            Request = request;
            KitError = kitError;
            Code = code;
        }

        /// <summary>The kind of the request.</summary>
        public string Request { get; }

        /// <summary>The adapter's error code.</summary>
        public string KitError { get; }

        /// <summary>The HRESULT of the failure.</summary>
        public int Code { get; }
    }

    /// <summary>
    /// NetRumble's lobby service (<see cref="ILobbies"/>) over the PlayFab adapter's lobbies (<see
    /// cref="PlayerLobbies"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Requests.</b> Each call that waits returns a <see cref="RequestId"/> at once, and <see cref="Update()"/>
    /// starts its work in the PlayFab adapter. Each request gets exactly one answer, from <see cref="Update()"/>,
    /// unless the caller abandoned it. At its deadline, a request ends with <see cref="PlatformStatus.TimedOut"/>.
    /// </para>
    /// <para>
    /// <b>The lobbies that it makes.</b> Every lobby gets automatic owner migration.
    /// A create that its caller abandoned, or that timed out, ends early:
    /// the PlayFab adapter then leaves the lobby when PlayFab made it, and when PlayFab made it before the end,
    /// the adapter leaves it, once. The request stays unsettled until that lobby has ended.
    /// </para>
    /// <para>
    /// <b>Checked updates.</b> The PlayFab adapter runs one update of each lobby at a time,
    /// so the adapter runs the updates, the locks and the unlocks of each lobby in the order of their calls.
    /// An update answers Ok only when the PlayFab adapter's copy of the lobby shows every value that it wrote,
    /// and when <see cref="TryRead"/> shows the view with it. PlayFab cannot cancel an update,
    /// so an update that its caller gave back, or that timed out, stays unsettled until the PlayFab adapter ends its
    /// operation.
    /// </para>
    /// <para>
    /// <b>Leaves.</b> A leave answers Ok when the PlayFab adapter has ended the lobby, so the lobby is settled.
    /// A leave that timed out or failed stays owed until the PlayFab adapter ends the lobby; The PlayFab adapter
    /// retries a refused leave by itself. The start of a leave gives back every open request of the same lobby.
    /// </para>
    /// <para>
    /// <b>Views.</b> The PlayFab adapter reads a lobby's properties one key at a time, so the view holds the
    /// keys of <see cref="LobbyKeys"/>, each key that this device wrote, and the Party descriptor.
    /// Every member reads as connected (<see cref="LobbyMember.IsConnected"/>); a member that dropped leaves the lobby
    /// when PlayFab removes it. Each member also carries its connection to the lobby's notifications
    /// (<see cref="LobbyMember.Notifications"/>), which the PlayFab adapter reads from PlayFab, for the diagnostics of
    /// development builds only. An empty text deletes the property in PlayFab, and a view shows no property for it.
    /// A join code goes to the PlayFab adapter's own join code (<see cref="LobbyKeys.JoinCodeKey"/>).
    /// </para>
    /// <para>
    /// <b>The arranged join.</b> <see cref="JoinArranged"/> starts the PlayFab adapter's join of the match's lobby
    /// through the matched ticket that the reference names (<see cref="ArrangedTickets"/>, which the ticket adapter
    /// fills). A reference that names no matched ticket that the caller holds ends with
    /// <see cref="PlatformStatus.Failed"/> at once; when the PlayFab adapter's matchmaking did not start, every
    /// arranged join ends with
    /// <see cref="PlatformStatus.Unavailable"/>. The rest is a join like the others: the first player of the match
    /// makes the lobby, private and with automatic owner migration; the join carries no member properties; and the
    /// late lobby of a join that its caller gave back, or that timed out, is left once. Its failed answer has no kind.
    /// </para>
    /// <para>
    /// <b>The joins.</b> <see cref="JoinWithCode"/> lets the PlayFab adapter search once for the code and the
    /// required search properties, and join the first lobby that it found; The PlayFab adapter does not join a
    /// lobby that had no room at the time of the search. <see cref="JoinWithConnectionString"/> joins the
    /// lobby that a connection string names. A join ends as a create does: an Ok answer names the lobby,
    /// and its view already shows the lobby's search properties; a join that its caller gave back, or that timed out,
    /// ends early in the PlayFab adapter, and the adapter leaves its late lobby once. A failed answer, other than
    /// <see cref="PlatformStatus.TimedOut"/>, gives the kind of the failure (<see cref="LobbyResult.JoinFailure"/>,
    /// <see cref="LobbyJoinFailures"/>). No answer holds the code or the connection string.
    /// </para>
    /// <para>
    /// <b>Connection strings.</b> <see cref="TryCopy"/> copies the connection string of a lobby
    /// that the player is in, from the PlayFab adapter's copy of the lobby, into the caller's buffer,
    /// with no allocation, for the player's activity and for the check of an invitation to the same lobby.
    /// A connection string lets its holder join the lobby, so nothing here writes it to a log or keeps it.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one with the lobbies of the PlayFab adapter,
    /// and calls <see cref="Update()"/> once a frame, after the PlayFab adapter's pump.
    /// Use it on the main thread only. It writes no log line, and no result names a lobby or a player.
    /// </para>
    /// </remarks>
    public sealed partial class PlayFabLobbies : ILobbies, IKitLobbyLookup, ILobbyConnectionStrings
    {
        // The first size of the buffer that takes one property's value.
        // It doubles when a value is longer, up to the largest.
        private const int FirstValueChars = 256;
        private const int LargestValueChars = 65536;

        private readonly PlayerLobbies _kit;
        private readonly PlayerSignIn _signIn;
        private readonly IMonotonicClock _clock;
        private readonly LobbyKeys _keys;
        private readonly ArrangedTickets? _arranged;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly LobbyCreateOptions _createOptions = new LobbyCreateOptions();
        private readonly LobbyUpdateOptions _updateOptions = new LobbyUpdateOptions();
        private readonly LobbyPropertySet _memberUpdate = new LobbyPropertySet();
        private readonly LobbyPropertySet _codeSearch = new LobbyPropertySet();
        private readonly KnownKeys _searchKeys;
        private readonly KnownKeys _lobbyKeys;
        private readonly KnownKeys _memberKeys;
        private readonly Dictionary<long, Lobby> _lobbies = new Dictionary<long, Lobby>();
        // The pump's listener finds a lobby here by its handle in the PlayFab adapter. A short list needs no hash
        // table.
        private readonly List<Lobby> _byKit = new List<Lobby>();
        private readonly List<Request> _requests = new List<Request>();
        private readonly List<Lobby> _ended = new List<Lobby>();
        private readonly List<Lobby> _closingLeaves = new List<Lobby>();
        private readonly List<LobbyHandle> _changed = new List<LobbyHandle>();
        private readonly List<LobbyHandle> _lost = new List<LobbyHandle>();
        private readonly List<(RequestId Request, LobbyResult Result, LobbyCallFailure? Failure)> _answers =
            new List<(RequestId, LobbyResult, LobbyCallFailure?)>();
        private readonly Predicate<Request> _isDone;
        private char[] _value = new char[FirstValueChars];
        private long _lastRequest;
        private long _lastLobby;

        /// <param name="kit">The PlayFab adapter's lobbies of the signed-in player.</param>
        /// <param name="signIn">The PlayFab adapter's sign-in, whose entity is the local member of each lobby.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="keys">The property keys that each view holds.</param>
        /// <param name="arranged">The matched tickets of the arranged joins,
        /// or null when the PlayFab adapter's matchmaking did not start.</param>
        /// <exception cref="ArgumentNullException">An argument other
        /// than <paramref name="arranged"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The PlayFab adapter refused the adapter's listener.</exception>
        internal PlayFabLobbies(
            PlayerLobbies kit,
            PlayerSignIn signIn,
            IMonotonicClock clock,
            LobbyKeys keys,
            ArrangedTickets? arranged)
        {
            _kit = kit ?? throw new ArgumentNullException(nameof(kit));
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _keys = keys ?? throw new ArgumentNullException(nameof(keys));
            _arranged = arranged;
            _searchKeys = new KnownKeys(keys.Search);
            _lobbyKeys = new KnownKeys(keys.Lobby);
            _lobbyKeys.Add(LobbyKeys.PartyDescriptor);
            _memberKeys = new KnownKeys(keys.Member);
            _isDone = IsDone;

            var added = _kit.Listeners.Add(new Listener(this));

            if (added.Failed)
            {
                throw new InvalidOperationException(KitCallText.Describe("PlayerLobbies.Listeners.Add", added));
            }
        }

        private enum Kind : byte
        {
            Create = 1,
            JoinArranged,
            JoinWithCode,
            JoinWithConnectionString,
            Update,
            Lock,
            Unlock,
            Leave,
        }

        /// <inheritdoc />
        public event Action<RequestId, LobbyResult>? RequestCompleted;

        /// <inheritdoc />
        public event Action<LobbyHandle>? LobbyChanged;

        /// <inheritdoc />
        public event Action<LobbyHandle>? LobbyLost;

        /// <summary>A lobby request failed in the PlayFab adapter.</summary>
        public event Action<LobbyCallFailure>? CallFailed;

        /// <summary>
        /// True when the adapter holds no lobby and runs no request: every lobby that it made or joined has
        /// ended in the PlayFab adapter. The online exit reads it, because a lobby leave needs the player's sign-in.
        /// </summary>
        public bool IsIdle
        {
            get
            {
                _thread.Verify();
                return _lobbies.Count == 0 && _requests.Count == 0;
            }
        }

        /// <inheritdoc />
        public bool OwesCleanup
        {
            get
            {
                _thread.Verify();

                foreach (var request in _requests)
                {
                    if ((request.Abandoned || request.TimedOut) && !IsSettled(request))
                    {
                        return true;
                    }
                }

                foreach (var lobby in _lobbies.Values)
                {
                    if (lobby.LeaveOwed && !lobby.HasEnded)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">A member property has no key, or a key appears twice.</exception>
        public RequestId Create(LobbySetup setup, IReadOnlyList<LobbyEntry> memberProperties, Deadline deadline)
        {
            _thread.Verify();

            if (setup is null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            if (memberProperties is null)
            {
                throw new ArgumentNullException(nameof(memberProperties));
            }

            // A change of the local member only copies and checks the member properties, as an update does.
            var memberChange = memberProperties.Count == 0
                ? null
                : new LobbyChange(null, Array.Empty<LobbyProperty>(), Array.Empty<LobbyEntry>(), memberProperties);
            var request = NewRequest(Kind.Create, deadline, LobbyHandle.None);
            request.Setup = setup;
            request.MemberChange = memberChange;
            return request.Id;
        }

        /// <inheritdoc />
        public RequestId JoinArranged(ArrangedLobbyReference arrangedLobby, int maxMembers, Deadline deadline)
        {
            _thread.Verify();
            var request = NewRequest(Kind.JoinArranged, deadline, LobbyHandle.None);
            request.Arranged = arrangedLobby;
            request.MaxMembers = maxMembers;
            return request.Id;
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentException">A search property has no key, or a key appears twice.</exception>
        public RequestId JoinWithCode(
            string code,
            IReadOnlyList<LobbyProperty> requiredSearchProperties,
            Deadline deadline)
        {
            _thread.Verify();

            if (code is null)
            {
                throw new ArgumentNullException(nameof(code));
            }

            if (requiredSearchProperties is null)
            {
                throw new ArgumentNullException(nameof(requiredSearchProperties));
            }

            // A change of the search properties only copies and checks them, as an update does.
            var required = requiredSearchProperties.Count == 0
                ? null
                : new LobbyChange(null, requiredSearchProperties, Array.Empty<LobbyEntry>(), Array.Empty<LobbyEntry>());
            var request = NewRequest(Kind.JoinWithCode, deadline, LobbyHandle.None);
            request.JoinText = code;
            request.CodeSearch = required;
            return request.Id;
        }

        /// <inheritdoc />
        public RequestId JoinWithConnectionString(string connectionString, Deadline deadline)
        {
            _thread.Verify();

            if (connectionString is null)
            {
                throw new ArgumentNullException(nameof(connectionString));
            }

            var request = NewRequest(Kind.JoinWithConnectionString, deadline, LobbyHandle.None);
            request.JoinText = connectionString;
            return request.Id;
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        public RequestId Update(LobbyHandle lobby, LobbyChange change, Deadline deadline)
        {
            _thread.Verify();

            if (change is null)
            {
                throw new ArgumentNullException(nameof(change));
            }

            var request = NewRequest(Kind.Update, deadline, lobby);
            request.Change = change;
            return request.Id;
        }

        /// <inheritdoc />
        public RequestId Lock(LobbyHandle lobby, Deadline deadline)
        {
            _thread.Verify();
            return NewRequest(Kind.Lock, deadline, lobby).Id;
        }

        /// <inheritdoc />
        public RequestId Unlock(LobbyHandle lobby, Deadline deadline)
        {
            _thread.Verify();
            return NewRequest(Kind.Unlock, deadline, lobby).Id;
        }

        /// <inheritdoc />
        public RequestId Leave(LobbyHandle lobby, Deadline deadline)
        {
            _thread.Verify();
            var request = NewRequest(Kind.Leave, deadline, lobby);
            var target = request.Lobby;

            // From the start of its leave, the lobby gives no view, and its open requests count as given back.
            if (target is { IsHeld: true, HasEnded: false } && target.Leave is null)
            {
                target.Leave = request;
                target.IsLeaving = true;
                GiveBackOpenRequests(target, request);
            }

            return request.Id;
        }

        /// <inheritdoc />
        public bool TryRead(LobbyHandle lobby, [MaybeNullWhen(false)] out LobbyView view)
        {
            _thread.Verify();

            if (_lobbies.TryGetValue(lobby.Value, out var found)
                && found.IsHeld
                && !found.IsLeaving
                && !found.HasEnded
                && found.View is { } shown)
            {
                view = shown;
                return true;
            }

            view = null;
            return false;
        }

        /// <inheritdoc />
        public bool IsSettled(LobbyHandle lobby)
        {
            _thread.Verify();
            return !_lobbies.ContainsKey(lobby.Value);
        }

        /// <inheritdoc />
        bool IKitLobbyLookup.TryGetKitLobby(LobbyHandle lobby, out KitLobbyHandle kitLobby)
        {
            _thread.Verify();

            if (_lobbies.TryGetValue(lobby.Value, out var found) && found.IsHeld && !found.IsLeaving && !found.HasEnded)
            {
                kitLobby = found.Kit;
                return true;
            }

            kitLobby = default;
            return false;
        }

        /// <inheritdoc />
        public int MaxLength => PlayerLobbies.MaxConnectionStringLength;

        /// <inheritdoc />
        public bool TryCopy(LobbyHandle lobby, Span<char> destination, out int length)
        {
            _thread.Verify();
            length = 0;

            // Only a lobby whose view the game reads: the player is in it, and it is not leaving.
            if (!_lobbies.TryGetValue(lobby.Value, out var found)
                || !found.IsHeld
                || found.IsLeaving
                || found.HasEnded
                || found.View is null)
            {
                return false;
            }

            if (_kit.CopyConnectionString(found.Kit, destination, out var written).Failed || written <= 0)
            {
                return false;
            }

            length = written;
            return true;
        }

        /// <inheritdoc />
        public void Abandon(RequestId request)
        {
            _thread.Verify();

            if (FindRequest(request) is { Answered: false } open)
            {
                // The debt counts from this call on. The work in the PlayFab adapter waits for the next update.
                open.Abandoned = true;
            }
        }

        /// <inheritdoc />
        public bool IsSettled(RequestId request)
        {
            _thread.Verify();
            return FindRequest(request) is not { } found || IsSettled(found);
        }

        /// <summary>
        /// True while the PlayFab adapter's background load of the PlayFab Multiplayer
        /// library's file runs, for at most 10 seconds (<see cref="PrepareLibrary"/>).
        /// A create or a join that the PlayFab adapter refuses meanwhile tries again in the next update.
        /// </summary>
        public bool IsPreparingLibrary
        {
            get
            {
                _thread.Verify();
                return _kit.IsPreparingLibrary;
            }
        }

        /// <summary>
        /// Asks the PlayFab adapter to load the PlayFab Multiplayer library's file on its own thread,
        /// once (<c>PlayerLobbies.PrepareLibrary</c>), so the first create or join
        /// does not freeze a frame in that load. Later calls do nothing.
        /// </summary>
        public void PrepareLibrary()
        {
            _thread.Verify();

            // Only a shutdown that has begun refuses it, and then no lobby command starts the library any more.
            _ = _kit.PrepareLibrary();
        }

        /// <summary>
        /// Moves every request forward in the PlayFab adapter, and gives the answers and
        /// the events of the frame. Call it once a frame, after the PlayFab adapter's pump.
        /// </summary>
        public void Update()
        {
            _thread.Verify();
            EndLobbiesThatEnded();
            TendLeaves();

            // A request that this loop answers stays in the list until
            // it is settled, so the index loop sees each one once.
            for (var index = 0; index < _requests.Count; index++)
            {
                Advance(_requests[index]);
            }

            RefreshViews();

            foreach (var request in _requests)
            {
                if (request.IsChecking)
                {
                    CheckUpdate(request);
                }
            }

            _requests.RemoveAll(_isDone);
            RaiseEvents();
        }

        private static KitLobbyAccess KitAccess(LobbyAccess access)
            => access == LobbyAccess.Public ? KitLobbyAccess.Public : KitLobbyAccess.Private;

        // A request is done when it was answered or given back, and nothing of it is left.
        private bool IsDone(Request request) => (request.Answered || request.Abandoned) && IsSettled(request);

        // A request that got an answer other than TimedOut has left nothing.
        // A request that was given back, or that timed out, is settled once its operation in
        // the PlayFab adapter has ended and the lobby that it made, or that it leaves, has ended too.
        private static bool IsSettled(Request request)
        {
            if (request.Answered && !request.TimedOut)
            {
                return true;
            }

            if (!request.Abandoned && !request.TimedOut)
            {
                return false;
            }

            if (request.HasOperation)
            {
                return false;
            }

            // A create or a join is settled when it made no lobby,
            // when the caller holds its lobby, or when its lobby has ended.
            if (IsOpening(request.Kind))
            {
                return request.Lobby is not { IsHeld: false, HasEnded: false };
            }

            return request.Kind != Kind.Leave || request.Lobby is not { HasEnded: false };
        }

        // A create or a join: the requests that make the caller a member of a new lobby.
        private static bool IsOpening(Kind kind)
            => kind == Kind.Create
                || kind == Kind.JoinArranged
                || kind == Kind.JoinWithCode
                || kind == Kind.JoinWithConnectionString;

        private Request NewRequest(Kind kind, Deadline deadline, LobbyHandle target)
        {
            _lastRequest++;
            var request =
                new Request(new RequestId(_lastRequest), kind, deadline, target, target.IsNone ? null : Find(target));
            _requests.Add(request);
            return request;
        }

        private enum UpdateStep : byte
        {
            Lobby = 0,
            Member = 1,
        }

        private enum PropertyScope : byte
        {
            Search = 0,
            Lobby = 1,
            Member = 2,
        }

        /// <summary>
        /// The PlayFab adapter's listener of the lobbies. It runs during the PlayFab adapter's pump, so it only marks
        /// what changed; the adapter's update does the rest. It must not throw.
        /// </summary>
        private sealed class Listener : ILobbyListener
        {
            private readonly PlayFabLobbies _owner;

            public Listener(PlayFabLobbies owner) => _owner = owner;

            public void OnMemberAdded(KitLobbyHandle lobby, in EntityId member) => _owner.OnLobbyEvent(lobby);

            public void OnMemberRemoved(KitLobbyHandle lobby, in EntityId member, LobbyMemberRemovedReason reason)
                => _owner.OnLobbyEvent(lobby);

            public void OnOwnerChanged(KitLobbyHandle lobby, in EntityId owner) => _owner.OnLobbyEvent(lobby);

            public void OnLobbyChanged(KitLobbyHandle lobby, LobbyChanges changes) => _owner.OnLobbyEvent(lobby);

            public void OnMemberChanged(KitLobbyHandle lobby, in EntityId member) => _owner.OnLobbyEvent(lobby);

            public void OnLobbyEnded(KitLobbyHandle lobby, LobbyEndReason reason) => _owner.OnLobbyEnded(lobby);
        }

        /// <summary>
        /// The keys of one kind of property that the views read, in the order in which the adapter learned them.
        /// </summary>
        private sealed class KnownKeys
        {
            private readonly List<string> _keys = new List<string>();
            private readonly HashSet<string> _set = new HashSet<string>(StringComparer.Ordinal);

            public KnownKeys(IEnumerable<string> keys)
            {
                foreach (var key in keys)
                {
                    Add(key);
                }
            }

            public int Count => _keys.Count;

            public List<string> All => _keys;

            public void Add(string key)
            {
                if (_set.Add(key))
                {
                    _keys.Add(key);
                }
            }
        }

        /// <summary>
        /// One lobby of the PlayFab adapter that the adapter tracks, from its create until the PlayFab adapter ends it.
        /// </summary>
        private sealed class Lobby
        {
            public Lobby(LobbyHandle handle, KitLobbyHandle kit)
            {
                Handle = handle;
                Kit = kit;
            }

            public LobbyHandle Handle { get; }

            public KitLobbyHandle Kit { get; }

            // The caller got the lobby: its create answered Ok.
            public bool IsHeld { get; set; }

            // The PlayFab adapter reports the lobby as joined.
            public bool IsJoined { get; set; }

            // A leave of the caller or of the adapter has started.
            public bool IsLeaving { get; set; }

            // The PlayFab adapter has ended the lobby, so the adapter holds nothing for it.
            public bool HasEnded { get; set; }

            // The PlayFab adapter ended the lobby in its pump, and the next update has not ended it yet.
            public bool EndedInPump { get; set; }

            // The caller heard of the lobby's loss.
            public bool WasLost { get; set; }

            // A leave that failed or timed out: owed until the PlayFab adapter ends the lobby.
            public bool LeaveOwed { get; set; }

            // The PlayFab adapter had no room for the leave's operation, so the next update starts it again.
            public bool IsLeaveRefusedForAMoment { get; set; }

            public bool ViewDirty { get; set; }

            public LobbyView? View { get; set; }

            // The one update of the lobby that runs in the PlayFab adapter.
            public Request? ActiveUpdate { get; set; }

            // The caller's first leave of the lobby.
            public Request? Leave { get; set; }

            public OperationHandle LeaveOperation { get; set; }

            public bool HasLeaveOperation { get; set; }
        }

        /// <summary>One request of the seam, from its call until it is settled.</summary>
        private sealed class Request
        {
            public Request(RequestId id, Kind kind, Deadline deadline, LobbyHandle target, Lobby? lobby)
            {
                Id = id;
                Kind = kind;
                Deadline = deadline;
                Target = target;
                Lobby = lobby;
            }

            public RequestId Id { get; }

            public Kind Kind { get; }

            public Deadline Deadline { get; }

            // The lobby that the request is about, or that its create made.
            public Lobby? Lobby { get; set; }

            // The lobby that the caller named, for the answer.
            public LobbyHandle Target { get; }

            public LobbySetup? Setup { get; set; }

            // The member properties of a create, or null when it has none.
            public LobbyChange? MemberChange { get; set; }

            // The code or the connection string of a join. It names a lobby: never write it to a log.
            public string? JoinText { get; set; }

            // The matched ticket's reference and the size of the lobby of an arranged join.
            public ArrangedLobbyReference Arranged { get; set; }

            public int MaxMembers { get; set; }

            // The required search properties of a join by a code, or null when it has none.
            public LobbyChange? CodeSearch { get; set; }

            public LobbyChange? Change { get; set; }

            public bool Started { get; set; }

            public UpdateStep Step { get; set; }

            public bool IsChecking { get; set; }

            public OperationHandle Operation { get; set; }

            public bool HasOperation { get; set; }

            public bool CancelSent { get; set; }

            public bool Abandoned { get; set; }

            public bool TimedOut { get; set; }

            public bool Answered { get; set; }

            public PlatformResult Outcome { get; set; }

            // The first leave of the lobby, whose answer a second leave takes.
            public Request? First { get; set; }
        }
    }
}
