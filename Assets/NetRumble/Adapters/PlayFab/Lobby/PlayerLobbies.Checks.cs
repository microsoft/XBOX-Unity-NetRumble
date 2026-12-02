// The checks of each lobby command, and the start of the PlayFab Multiplayer library.

using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    public sealed partial class PlayerLobbies
    {
        [HotPath]
        private static KitResult CheckConnectionString(string connectionString)
        {
            if (connectionString == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (connectionString.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            if (connectionString.Length > MaxConnectionStringLength)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            for (int index = 0; index < connectionString.Length; index++)
            {
                char character = connectionString[index];
                if (character < ' ' || character > '~')
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        [HotPath]
        private static LobbyMemberRemovedReason ToReason(PFMultiplayer.LobbyMemberRemovedReason reason)
        {
            switch (reason)
            {
                case PFMultiplayer.LobbyMemberRemovedReason.LocalUserLeftLobby:
                    return LobbyMemberRemovedReason.LocalPlayerLeft;
                case PFMultiplayer.LobbyMemberRemovedReason.LocalUserForciblyRemoved:
                    return LobbyMemberRemovedReason.LocalPlayerRemoved;
                default:
                    return LobbyMemberRemovedReason.RemoteMemberLeft;
            }
        }

        // The first lobby of a join code search that has a connection string,
        // as Godot NetRumble takes the first live result. NotFound when no lobby has the code,
        // and LobbyFull when that lobby had no room at the time of the search.
        [HotPath]
        private static KitResult PickCodeLobby(
            IList<PFMultiplayer.LobbySearchResult> results,
            out string connectionString)
        {
            connectionString = null;
            if (results == null)
            {
                return KitResult.Failure(KitErrorCode.NotFound);
            }

            for (int index = 0; index < results.Count; index++)
            {
                if (LobbyCalls.ReadSearchResult(results[index], out SdkSearchResult read).Failed
                    || string.IsNullOrEmpty(read.ConnectionString))
                {
                    continue;
                }

                if (read.MaxMembers > 0 && read.MemberCount >= read.MaxMembers)
                {
                    return KitResult.Failure(KitErrorCode.LobbyFull);
                }

                connectionString = read.ConnectionString;
                return KitResult.Success;
            }

            return KitResult.Failure(KitErrorCode.NotFound);
        }

        // The player must be signed in. The entity is the player's entity, which PlayerSignIn owns.
        // It also starts the Multiplayer library. PlayerMatchmaking calls it too,
        // because its tickets use the same entity and the same library.
        [HotPath]
        internal KitResult CheckPlayer(out PF.PFPlayerEntity entity, out EntityId localMember)
        {
            entity = null;
            localMember = default;
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            entity = _signIn.Entity as PF.PFPlayerEntity;
            localMember = _signIn.EntityId;
            if (entity == null || localMember.IsEmpty)
            {
                entity = null;
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            return EnsureLibrary(entity);
        }

        [HotPath]
        private KitResult CheckSearch(out PF.PFPlayerEntity entity, out EntityId localMember)
        {
            entity = null;
            localMember = default;
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (_search != SearchUse.None)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            return CheckPlayer(out entity, out localMember);
        }

        // The library must not stop inside the SDK's events: see MultiplayerLibrary.
        [HotPath]
        private KitResult CheckCanStopLibrary()
        {
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            return _library.IsProcessing
                ? KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true)
                : KitResult.Success;
        }

        // An update needs a joined lobby, the same entity that joined it, and no other update of the lobby in the SDK.
        [HotPath]
        private KitResult CheckUpdatable(LobbyHandle lobby, out LobbySlot slot)
        {
            slot = null;
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (!TryGetSlot(lobby, out slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            if (slot.State != LobbyState.Joined || slot.Lobby == null || !IsEntityOpen(slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            return slot.UpdateRuns
                ? KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true)
                : KitResult.Success;
        }

        // Starts the PlayFab Multiplayer library for the title of the player's entity.
        // The library serves one title. When the player signed in to another title, it starts again,
        // but only while no lobby and no search needs it, and never inside the SDK's events.
        [HotPath]
        private KitResult EnsureLibrary(PF.PFPlayerEntity entity)
        {
            // A restart of the multiplayer services keeps the library stopped until it ends.
            if (_restartHold)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            if (_library.IsStarted && ReferenceEquals(entity, _libraryEntity))
            {
                return KitResult.Success;
            }

            // Each lobby, search and ticket uses the entity of the library, so these belong to an earlier sign-in.
            // The pump of the lobbies ends them in CheckSignedOut. Until then, the new entity waits.
            if (_slotIds.Count > 0 || _search != SearchUse.None || _library.HoldsTickets)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            KitResult read = LobbyCalls.GetTitleId(entity, out string titleId);
            if (read.Failed)
            {
                return read;
            }

            // The SDK asks to start the library on the GDK, also after a suspend,
            // only when the networking stack is ready (APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs,
            // lines 1162-1166, in the SDK). The connectivity gate knows that, and it fails open.
            if (_connectivity.ReadStatus() == ConnectivityStatus.NoNetwork)
            {
                return KitResult.Failure(KitErrorCode.Offline);
            }

            if (_library.IsStarted && !string.Equals(titleId, _library.TitleId))
            {
                if (_library.IsProcessing)
                {
                    return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
                }

                // Nothing runs in the library now, so no operation gets this end.
                _ = _library.Stop(KitResult.Failure(KitErrorCode.Canceled));
            }

            // The background load of the library's native file runs (PrepareLibrary): the start waits for it,
            // so that the main thread does not wait in that load. After the wait limit, the start goes on.
            MonotonicTime now = _clock.Now;
            if (_fileLoad.IsLoading(now))
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            ReportFileLoad(now);
            KitResult started = _library.Start(titleId);
            if (started.Succeeded)
            {
                _libraryEntity = entity;
            }

            return started;
        }

        // Logs once that the background load of the library's file is late or failed. The start of the
        // library then loads the file itself, as without PrepareLibrary, and it reports its own failure.
        [HotPath]
        private void ReportFileLoad(MonotonicTime now)
        {
            if (_fileLoadReported)
            {
                return;
            }

            if (_fileLoad.IsLate(now))
            {
                _fileLoadReported = true;
                _log.Write(LogLevel.Warning, FileLoadLateMessage);
            }
            else if (_fileLoad.HasFailed(out KitResult failure))
            {
                _fileLoadReported = true;
                _log.Write(LogLevel.Warning, FileLoadFailedMessage, failure);
            }
        }
    }
}
