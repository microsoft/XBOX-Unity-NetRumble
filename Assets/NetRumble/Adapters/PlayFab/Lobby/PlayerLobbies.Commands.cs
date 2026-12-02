// The lobby commands: create, join, find, leave and update. Each one starts an operation.

using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    public sealed partial class PlayerLobbies
    {
        /// <summary>
        /// Creates a lobby, and adds the local player to it as its owner.
        /// </summary>
        /// <param name="options">The settings and the first properties of the lobby.
        /// The PlayFab adapter copies them, so the game can reuse them at once.</param>
        /// <param name="lobby">The handle of the new lobby, or the default handle when the command failed.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the creation started. <see cref="KitErrorCode.InvalidArgument"/> for options that are
        /// not valid, for example a search key outside PlayFab's search index, a property without a value,
        /// more members than <see cref="LobbySettings.MaxMembers"/>, or an owner migration other than
        /// <see cref="LobbyOwnerMigration.Automatic"/> for a lobby that is not <see cref="LobbyAccess.Private"/>.
        /// <see cref="KitErrorCode.TextRefused"/> when the game's name check did not allow the name.
        /// A retry may help when the check has not answered yet. <see cref="KitErrorCode.TextCheckFailed"/>
        /// when the game's name check threw an exception. Then the PlayFab adapter sends nothing.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> for a name when the settings have no name key.
        /// <see cref="KitErrorCode.InvalidState"/> when no player is signed in, or when another component started the
        /// PlayFab Multiplayer library. The same code with a retry hint while the lobbies of an earlier sign-in end,
        /// inside a lobby event when the library must start for another title, and while a restart of the
        /// multiplayer services keeps the library stopped (<see cref="KitRuntime.RestartMultiplayerServices"/>).
        /// <see cref="KitErrorCode.Offline"/>, with a retry hint, when the PlayFab Multiplayer library
        /// must start and the connectivity gate says that the networking stack of the device is not ready.
        /// <see cref="KitErrorCode.PoolFull"/> when the player is in <see cref="LobbySettings.MaxLobbies"/> lobbies,
        /// or when <see cref="LobbySettings.MaxOperations"/> operation handles are live. Release each handle
        /// when its operation has ended. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// <see cref="KitErrorCode.SdkError"/> when the PlayFab SDK refused the call, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The operation succeeds when PlayFab has made the lobby. Then <see cref="GetState"/> gives
        /// <see cref="LobbyState.Joined"/>, and the queries give the lobby's information and properties.
        /// A failure from PlayFab ends the operation with <see cref="KitErrorCode.SdkError"/> and
        /// the HRESULT of PlayFab, and the lobby ends with <see cref="LobbyEndReason.Failed"/>.
        /// </para>
        /// <para>
        /// The PlayFab adapter publishes the join code and the name of the options in the search keys of the settings.
        /// The join code is the one allocation of this command in the PlayFab adapter's own code: the SDK takes it only
        /// as a string.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult CreateLobby(LobbyCreateOptions options, out LobbyHandle lobby, out OperationHandle operation)
        {
            lobby = default;
            operation = default;
            KitResult ready = CheckPlayer(out PF.PFPlayerEntity entity, out EntityId localMember);
            if (ready.Failed)
            {
                return ready;
            }

            KitResult prepared = _requests.PrepareCreate(options);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult begun =
                BeginLobby(LobbyState.Creating, entity, in localMember, out LobbySlot slot, out operation);
            if (begun.Failed)
            {
                return begun;
            }

            _library.ClearLastError();
            KitResult called = LobbyCalls.CreateAndJoinLobby(
                entity,
                _requests.CreateConfiguration,
                _requests.JoinConfiguration,
                out PFMultiplayer.Lobby created);
            if (called.Succeeded && created == null)
            {
                called = _library.LastFailure();
            }

            if (called.Failed)
            {
                _log.Write(LogLevel.Warning, CreateFailedMessage, in called);
                AbortLobby(slot, ref operation, called);
                return called;
            }

            slot.AttachLobby(created);
            lobby = new LobbyHandle(this, slot.Id);
            return KitResult.Success;
        }

        /// <summary>
        /// Joins a lobby with its connection string, for example from an Xbox invitation that the game received.
        /// </summary>
        /// <param name="connectionString">
        /// The connection string: 1 to <see cref="MaxConnectionStringLength"/> printable ASCII characters. It comes
        /// from the network, so the PlayFab adapter checks it first. The PlayFab adapter gives the game's string to
        /// PlayFab unchanged.
        /// </param>
        /// <param name="lobby">The handle of the lobby, or the default handle when the command failed.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the join started. <see cref="KitErrorCode.InvalidArgument"/> for a null connection string.
        /// <see cref="KitErrorCode.InvalidText"/> or <see cref="KitErrorCode.TextTooLong"/> for a
        /// connection string that is not valid. The other results are those of <see cref="CreateLobby"/>.
        /// </returns>
        /// <remarks>
        /// The operation succeeds when the local player is a member. Then the game can read the lobby's
        /// search properties, for example to check the protocol version before the Party network connects.
        /// Leave a lobby that the game refuses. A failure from PlayFab, for example a full or locked lobby,
        /// ends the operation with <see cref="KitErrorCode.SdkError"/> and the HRESULT of PlayFab.
        /// </remarks>
        [HotPath]
        public KitResult JoinLobby(string connectionString, out LobbyHandle lobby, out OperationHandle operation)
        {
            lobby = default;
            operation = default;
            KitResult valid = CheckConnectionString(connectionString);
            if (valid.Failed)
            {
                return valid;
            }

            KitResult ready = CheckPlayer(out PF.PFPlayerEntity entity, out EntityId localMember);
            return ready.Failed ? ready : StartJoin(connectionString, entity, in localMember, out lobby, out operation);
        }

        /// <summary>
        /// Joins a lobby that the last search found.
        /// </summary>
        /// <param name="index">The index of the search result,
        /// from 0 to <see cref="SearchResultCount"/> minus 1.</param>
        /// <param name="lobby">The handle of the lobby, or the default handle when the command failed.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the join started. <see cref="KitErrorCode.InvalidArgument"/> for an index outside the results.
        /// The other results are those of <see cref="JoinLobby"/>.
        /// </returns>
        [HotPath]
        public KitResult JoinSearchResult(int index, out LobbyHandle lobby, out OperationHandle operation)
        {
            lobby = default;
            operation = default;
            if (index < 0 || index >= _results.Count)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult ready = CheckPlayer(out PF.PFPlayerEntity entity, out EntityId localMember);
            return ready.Failed
                ? ready
                : StartJoin(_results.ConnectionStringAt(index), entity, in localMember, out lobby, out operation);
        }

        /// <summary>
        /// Finds the lobby of a join code, and joins it.
        /// </summary>
        /// <param name="code">The join code that the player typed. It must not be empty.</param>
        /// <param name="requiredSearchProperties">
        /// The search properties that the lobby must have exactly, for example the game and the protocol version,
        /// or null. Each key and value must be a token: 1 to <see cref="MaxFilterValueLength"/> letters,
        /// digits and the characters <c>. _ + -</c>. A number key takes a decimal number.
        /// </param>
        /// <param name="lobby">The handle of the lobby, or the default handle when the command failed.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the search started. <see cref="KitErrorCode.InvalidArgument"/> for an empty code,
        /// a key that is not a search key, or the name key. <see cref="KitErrorCode.InvalidText"/>
        /// or <see cref="KitErrorCode.TextTooLong"/> for a value that is not a token or a number,
        /// or a filter longer than PlayFab allows. <see cref="KitErrorCode.InvalidState"/> with a retry
        /// hint while another search runs. The other results are those of <see cref="CreateLobby"/>.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The PlayFab adapter searches for the code in the search key <see cref="LobbySettings.JoinCodeKey"/>, and it
        /// joins the first lobby found, as Godot NetRumble does. The lobby stays <see cref="LobbyState.Joining"/>
        /// during the search and the join. The operation ends with <see cref="KitErrorCode.NotFound"/> when no lobby
        /// has the code, and with <see cref="KitErrorCode.LobbyFull"/> when the lobby had no room at the time of the
        /// search.
        /// </para>
        /// <para>
        /// The search filter is the one allocation of this command in
        /// the PlayFab adapter's own code: the SDK takes it only as a string.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult JoinLobbyWithCode(
            in JoinCode code,
            LobbyPropertySet requiredSearchProperties,
            out LobbyHandle lobby,
            out OperationHandle operation)
        {
            lobby = default;
            operation = default;
            KitResult ready = CheckSearch(out PF.PFPlayerEntity entity, out EntityId localMember);
            if (ready.Failed)
            {
                return ready;
            }

            KitResult prepared = _requests.PrepareCodeSearch(in code, requiredSearchProperties);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult begun = BeginLobby(LobbyState.Joining, entity, in localMember, out LobbySlot slot, out operation);
            if (begun.Failed)
            {
                return begun;
            }

            KitResult called = StartSearch(entity);
            if (called.Failed)
            {
                _log.Write(LogLevel.Warning, SearchFailedMessage, in called);
                AbortLobby(slot, ref operation, called);
                return called;
            }

            _search = SearchUse.JoinWithCode;
            _codeJoinSlot = slot.Id;
            lobby = new LobbyHandle(this, slot.Id);
            return KitResult.Success;
        }

        /// <summary>
        /// Searches for lobbies that have each required search property exactly.
        /// </summary>
        /// <param name="requiredSearchProperties">
        /// The search properties that each lobby must have exactly, or null to find each lobby that the player may see.
        /// The rules of each key and value are those of <see cref="JoinLobbyWithCode"/>.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>The results of <see cref="JoinLobbyWithCode"/>, without the join code checks.</returns>
        /// <remarks>
        /// <para>
        /// When the operation succeeds, the results of the search replace the last results. Read them with
        /// <see cref="SearchResultCount"/>, <see cref="GetSearchResult"/>, <see cref="CopySearchResultProperty"/>
        /// and <see cref="CopySearchResultName"/>, and join one with <see cref="JoinSearchResult"/>.
        /// The PlayFab adapter keeps at most <see cref="LobbySettings.MaxSearchResults"/> lobbies.
        /// A search that fails, ends early or is canceled keeps the last results.
        /// A search whose handle the game released goes on, and its results replace the last results when it succeeds.
        /// One search runs at a time, also after a cancel: <see cref="IsSearching"/> stays true until PlayFab answers.
        /// </para>
        /// <para>
        /// PlayFab's lobby search sees only public lobbies, and the friends lobbies of
        /// the player's friends. Its index can lag behind a new lobby by a short time.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult FindLobbies(LobbyPropertySet requiredSearchProperties, out OperationHandle operation)
        {
            operation = default;
            KitResult ready = CheckSearch(out PF.PFPlayerEntity entity, out _);
            if (ready.Failed)
            {
                return ready;
            }

            KitResult prepared = _requests.PrepareSearch(requiredSearchProperties);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = _operations.Start(Deadline(), out operation);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = StartSearch(entity);
            if (called.Failed)
            {
                _log.Write(LogLevel.Warning, SearchFailedMessage, in called);
                EndFailedCommand(ref operation, called);
                return called;
            }

            _search = SearchUse.Find;
            _findOperation = operation;
            return KitResult.Success;
        }

        /// <summary>
        /// Leaves a lobby.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the leave started. <see cref="KitErrorCode.InvalidHandle"/> when the handle is
        /// not valid or its lobby has ended. <see cref="KitErrorCode.InvalidState"/> when a leave of the
        /// lobby runs already, or when the player has signed out. <see cref="KitErrorCode.PoolFull"/>
        /// when <see cref="LobbySettings.MaxOperations"/> operation handles are live.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun. <see cref="KitErrorCode.SdkError"/> when
        /// the PlayFab SDK refused the leave, with its HRESULT. The lobby stays <see cref="LobbyState.Leaving"/>,
        /// and the PlayFab adapter tries the leave again once a second. You can also call this method again.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The state becomes <see cref="LobbyState.Leaving"/> at once. The operation succeeds when PlayFab reports
        /// the leave, and the lobby ends with <see cref="LobbyEndReason.Left"/> when PlayFab disconnects it.
        /// A create or a join that still runs ends with <see cref="KitErrorCode.Canceled"/>,
        /// and the PlayFab adapter leaves the lobby when PlayFab has made it.
        /// </para>
        /// <para>
        /// A leave needs the player's entity, so leave each lobby before the player signs out.
        /// PlayFab retries a leave that fails for a network reason. When it gives up,
        /// it disconnects the player, who stays a disconnected member until the owner removes the player.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult LeaveLobby(LobbyHandle lobby, out OperationHandle operation)
        {
            operation = default;
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (!TryGetSlot(lobby, out LobbySlot slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            if (slot.LeaveIssued || slot.LeaveOperation != default || !IsEntityOpen(slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitResult started = _operations.Start(Deadline(), out operation);
            if (started.Failed)
            {
                return started;
            }

            slot.SetLeaveOperation(operation);
            WantLeave(slot, LobbyEndReason.Left);
            CompleteStart(slot, KitResult.Failure(KitErrorCode.Canceled));
            if (slot.Lobby == null)
            {
                // The search of a join code still runs, so no lobby exists yet.
                // The lobby ends at once, and the search answer is dropped.
                EndLobby(slot, KitResult.Failure(KitErrorCode.Canceled));
                return KitResult.Success;
            }

            // Before the SDK reports the create or the join, no leave can start. OnStartCompleted leaves then.
            KitResult left = slot.StartReported ? IssueLeave(slot) : KitResult.Success;
            if (left.Failed)
            {
                slot.EndLeaveOperation();
                EndFailedCommand(ref operation, left);
            }

            return left;
        }

        /// <summary>
        /// Changes a lobby: its search properties, lobby properties, name, join code,
        /// largest number of members, access or lock. Only the owner may change these.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="options">The changes. The PlayFab adapter copies them, so the game can reuse them at
        /// once.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the update started. <see cref="KitErrorCode.InvalidHandle"/> when the handle is
        /// not valid or its lobby has ended. <see cref="KitErrorCode.InvalidState"/> when the lobby is not
        /// <see cref="LobbyState.Joined"/>, the local player is not its owner, or the player signed out or in again.
        /// The same code with a retry hint while another update of this lobby runs.
        /// <see cref="KitErrorCode.InvalidArgument"/> for options that change nothing or are not valid.
        /// The same code for an access other than <see cref="LobbyAccess.Private"/> when the lobby does
        /// not use <see cref="LobbyOwnerMigration.Automatic"/>: see <see cref="LobbyOwnerMigration"/>.
        /// <see cref="KitErrorCode.TextRefused"/> when the game's name check did not allow a new name.
        /// <see cref="KitErrorCode.TextCheckFailed"/> when the game's name check threw an exception.
        /// Then the PlayFab adapter sends nothing. The other results are those of <see cref="CreateLobby"/>.
        /// </returns>
        /// <remarks>
        /// The operation succeeds when PlayFab has accepted the update.
        /// The copy of the lobby changes later, when PlayFab reports the change, and then the listeners
        /// get <see cref="ILobbyListener.OnLobbyChanged"/>. The PlayFab adapter cannot change the owner.
        /// </remarks>
        [HotPath]
        public KitResult UpdateLobby(LobbyHandle lobby, LobbyUpdateOptions options, out OperationHandle operation)
        {
            operation = default;
            KitResult ready = CheckUpdatable(lobby, out LobbySlot slot);
            if (ready.Failed)
            {
                return ready;
            }

            if (slot.View.Owner != slot.LocalMember)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitResult prepared = _requests.PrepareUpdate(options, slot.View, out PFMultiplayer.LobbyDataUpdate update);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = _operations.Start(Deadline(), out operation);
            if (started.Failed)
            {
                return started;
            }

            _library.ClearLastError();
            KitResult called = LobbyCalls.PostLobbyUpdate(slot.Lobby, slot.Entity, update);
            return FinishUpdateCommand(slot, called, ref operation);
        }

        /// <summary>
        /// Changes the member properties of the local player in a lobby.
        /// Every member can read them, for example a Party network descriptor.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="memberProperties">The member properties to add, change or delete.
        /// The value null deletes a property. The PlayFab adapter copies them.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// The results of <see cref="UpdateLobby"/>. The local player does not need to own the lobby.
        /// <see cref="KitErrorCode.InvalidArgument"/> for a null or empty list.
        /// </returns>
        /// <remarks>
        /// The operation succeeds when PlayFab has accepted the update. The copy of the member changes later,
        /// when PlayFab reports the change, and then the listeners get <see cref="ILobbyListener.OnMemberChanged"/>.
        /// </remarks>
        [HotPath]
        public KitResult UpdateMember(
            LobbyHandle lobby,
            LobbyPropertySet memberProperties,
            out OperationHandle operation)
        {
            operation = default;
            KitResult ready = CheckUpdatable(lobby, out LobbySlot slot);
            if (ready.Failed)
            {
                return ready;
            }

            KitResult prepared = _requests.PrepareMemberUpdate(memberProperties);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = _operations.Start(Deadline(), out operation);
            if (started.Failed)
            {
                return started;
            }

            _library.ClearLastError();
            KitResult called = LobbyCalls.PostMemberUpdate(slot.Lobby, slot.Entity, _requests.MemberProperties);
            return FinishUpdateCommand(slot, called, ref operation);
        }

        // Joins the lobby of a match that matchmaking found, with the arrangement string of the match.
        // PlayerMatchmaking.JoinMatchLobby calls it, after it checked that the match belongs to the signed-in player.
        // The arrangement string is the SDK's own text from the match, so the PlayFab adapter gives it
        // to PlayFab unchanged, and it never shows it. The lobby is then a lobby like any other:
        // the same states, queries, events, cancel and deadline as a join with a connection string.
        [HotPath]
        internal KitResult JoinArrangedLobby(
            string arrangementString,
            int maxMembers,
            out LobbyHandle lobby,
            out OperationHandle operation)
        {
            lobby = default;
            operation = default;
            KitResult ready = CheckPlayer(out PF.PFPlayerEntity entity, out EntityId localMember);
            if (ready.Failed)
            {
                return ready;
            }

            KitResult prepared = _requests.PrepareArrangedJoin(maxMembers);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult begun = BeginLobby(LobbyState.Joining, entity, in localMember, out LobbySlot slot, out operation);
            if (begun.Failed)
            {
                return begun;
            }

            KitResult called = CallArrangedJoin(slot, arrangementString);
            if (called.Failed)
            {
                _log.Write(LogLevel.Warning, JoinFailedMessage, in called);
                AbortLobby(slot, ref operation, called);
                return called;
            }

            lobby = new LobbyHandle(this, slot.Id);
            return KitResult.Success;
        }
    }
}
