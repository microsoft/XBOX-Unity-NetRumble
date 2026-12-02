using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // Every call that the lobby feature makes into the PlayFab SDK's lobby API, and every read of an SDK lobby object.
    // Each one runs inside its own profiler marker, so a measurement shows the SDK's garbage apart
    // from the PlayFab adapter's own. A call that throws gives SdkError with the HRESULT of the exception.
    // A call that fails at once returns null or nothing, and the SDK gives its HRESULT to MultiplayerLibrary.LastError.
    // The commands use only the entity-handle versions of the native lobby functions: the SDK's PlayFabMultiplayer
    // and Lobby classes call them (InteropWrapper/PlayFabMultiplayer/    PFMultiplayerLobby.cs, lines 146, 259
        // and 339, and InteropWrapper/PlayFabMultiplayer/Lobby.cs, lines 243 and 622). The SDK makes new objects
    // for most of these reads. They are control operations, so a measurement compares their garbage with a budget.
    internal static class LobbyCalls
    {
        // E_FAIL: a call threw an exception without a failure HRESULT.
        private const int CallFailed = unchecked((int)0x80004005);

        private static readonly ProfilerMarker GetTitleIdMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.GetTitleId");
        private static readonly ProfilerMarker CreateAndJoinMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.CreateAndJoinLobby");
        private static readonly ProfilerMarker JoinMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.JoinLobby");
        private static readonly ProfilerMarker JoinArrangedMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.JoinArrangedLobby");
        private static readonly ProfilerMarker FindMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.FindLobbies");
        private static readonly ProfilerMarker LeaveMarker = new ProfilerMarker(KitMarkerNames.Sdk + "Lobby.Leave");
        private static readonly ProfilerMarker PostUpdateMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "Lobby.PostUpdate");
        private static readonly ProfilerMarker ReadLobbyMarker = new ProfilerMarker(KitMarkerNames.Sdk + "Lobby.Read");
        private static readonly ProfilerMarker ReadSearchResultMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "LobbySearchResult.Read");
        private static readonly ProfilerMarker ReadMemberUpdateMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "LobbyMemberUpdateSummary.Read");

        [HotPath]
        internal static KitResult GetTitleId(PF.PFEntity entity, out string titleId)
        {
            titleId = null;
            int hresult;
            string read;
            GetTitleIdMarker.Begin();
            try
            {
                PF.PFResult<string> result = entity.GetTitleId();
                hresult = result.HResult;
                read = hresult < 0 ? null : result.Result;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                GetTitleIdMarker.End();
            }

            if (hresult < 0)
            {
                return SdkFailure(hresult);
            }

            if (string.IsNullOrEmpty(read))
            {
                return KitResult.Failure(KitErrorCode.SdkError);
            }

            titleId = read;
            return KitResult.Success;
        }

        // Starts the creation of a lobby. lobby is null when the call failed at once.
        // The SDK caches one Lobby object for each native lobby (APIs/PlayFabMultiplayer/Lobby.cs,
        // lines 899-913), so each event of this lobby gives the same object.
        [HotPath]
        internal static KitResult CreateAndJoinLobby(
            PF.PFEntity creator,
            PFMultiplayer.LobbyCreateConfiguration createConfiguration,
            PFMultiplayer.LobbyJoinConfiguration joinConfiguration,
            out PFMultiplayer.Lobby lobby)
        {
            lobby = null;
            CreateAndJoinMarker.Begin();
            try
            {
                lobby = PFMultiplayer.PlayFabMultiplayer.CreateAndJoinLobby(
                    creator,
                    createConfiguration,
                    joinConfiguration);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                CreateAndJoinMarker.End();
            }

            return KitResult.Success;
        }

        // Starts a join without member properties. The SDK copies the member properties of a join into new arrays
        // (APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs, lines 566-569;
        // InteropWrapper/PlayFabMultiplayer/PFLobbyJoinConfiguration.cs, lines 61-63), so the adapter sends none.
        [HotPath]
        internal static KitResult JoinLobby(
            PF.PFPlayerEntity member,
            string connectionString,
            out PFMultiplayer.Lobby lobby)
        {
            lobby = null;
            JoinMarker.Begin();
            try
            {
                lobby = PFMultiplayer.PlayFabMultiplayer.JoinLobby(member, connectionString, null);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                JoinMarker.End();
            }

            return KitResult.Success;
        }

        // Starts the join of the lobby of a match, with the arrangement string of the match.
        // The first member to join makes the lobby with the configuration;
        // the others join it (APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs, lines 588-636). The configuration
        // copies member properties from any IDictionary, but the PlayFab adapter sends none, as with JoinLobby.
        [HotPath]
        internal static KitResult JoinArrangedLobby(
            PF.PFPlayerEntity member,
            string arrangementString,
            PFMultiplayer.LobbyArrangedJoinConfiguration configuration,
            out PFMultiplayer.Lobby lobby)
        {
            lobby = null;
            JoinArrangedMarker.Begin();
            try
            {
                lobby = PFMultiplayer.PlayFabMultiplayer.JoinArrangedLobby(member, arrangementString, configuration);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                JoinArrangedMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static KitResult FindLobbies(
            PF.PFPlayerEntity searcher,
            PFMultiplayer.LobbySearchConfiguration searchConfiguration)
        {
            FindMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.FindLobbies(searcher, searchConfiguration);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                FindMarker.End();
            }

            return KitResult.Success;
        }

        // Leaves with the local player's entity, so the leave needs the entity to be open.
        [HotPath]
        internal static KitResult Leave(PFMultiplayer.Lobby lobby, PF.PFPlayerEntity member)
        {
            LeaveMarker.Begin();
            try
            {
                lobby.Leave(member);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                LeaveMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static KitResult PostLobbyUpdate(
            PFMultiplayer.Lobby lobby,
            PF.PFPlayerEntity member,
            PFMultiplayer.LobbyDataUpdate update)
        {
            PostUpdateMarker.Begin();
            try
            {
                lobby.PostUpdate(member, update);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                PostUpdateMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static KitResult PostMemberUpdate(
            PFMultiplayer.Lobby lobby,
            PF.PFPlayerEntity member,
            IDictionary<string, string> memberProperties)
        {
            PostUpdateMarker.Begin();
            try
            {
                lobby.PostUpdate(member, memberProperties);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                PostUpdateMarker.End();
            }

            return KitResult.Success;
        }

        // Reads what the PlayFab adapter keeps of a lobby. The SDK reads each value from native memory into new
        // objects.
        [HotPath]
        internal static KitResult ReadLobby(PFMultiplayer.Lobby lobby, out SdkLobbyFacts facts)
        {
            facts = default;
            ReadLobbyMarker.Begin();
            try
            {
                bool hasOwner = lobby.TryGetOwner(out PF.PFEntityKey owner);
                facts = new SdkLobbyFacts(
                    lobby.Id,
                    lobby.ConnectionString,
                    hasOwner ? owner.Id : null,
                    lobby.MaxMemberCount,
                    lobby.AccessPolicy,
                    lobby.MembershipLock,
                    lobby.OwnerMigrationPolicy);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static KitResult ReadOwner(PFMultiplayer.Lobby lobby, out string ownerId)
        {
            ownerId = null;
            ReadLobbyMarker.Begin();
            try
            {
                if (lobby.TryGetOwner(out PF.PFEntityKey owner))
                {
                    ownerId = owner.Id;
                }
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static KitResult ReadSettings(
            PFMultiplayer.Lobby lobby,
            out uint maxMembers,
            out PFMultiplayer.LobbyAccessPolicy access,
            out PFMultiplayer.LobbyMembershipLock membershipLock)
        {
            maxMembers = 0;
            access = PFMultiplayer.LobbyAccessPolicy.Private;
            membershipLock = PFMultiplayer.LobbyMembershipLock.Unlocked;
            ReadLobbyMarker.Begin();
            try
            {
                maxMembers = lobby.MaxMemberCount;
                access = lobby.AccessPolicy;
                membershipLock = lobby.MembershipLock;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        // Gives a new Dictionary that the SDK made (APIs/PlayFabMultiplayer/Lobby.cs, lines 348-367).
        [HotPath]
        internal static KitResult ReadSearchProperties(
            PFMultiplayer.Lobby lobby,
            out IDictionary<string, string> properties)
        {
            properties = null;
            ReadLobbyMarker.Begin();
            try
            {
                properties = lobby.GetSearchProperties();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        // Gives a new Dictionary that the SDK made (APIs/PlayFabMultiplayer/Lobby.cs, lines 387-406).
        [HotPath]
        internal static KitResult ReadLobbyProperties(
            PFMultiplayer.Lobby lobby,
            out IDictionary<string, string> properties)
        {
            properties = null;
            ReadLobbyMarker.Begin();
            try
            {
                properties = lobby.GetLobbyProperties();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        // Gives a new list that the SDK made (APIs/PlayFabMultiplayer/Lobby.cs, lines 272-284).
        [HotPath]
        internal static KitResult ReadMembers(PFMultiplayer.Lobby lobby, out IList<PF.PFEntityKey> members)
        {
            members = null;
            ReadLobbyMarker.Begin();
            try
            {
                members = lobby.GetMembers();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        // Gives a new Dictionary that the SDK made (APIs/PlayFabMultiplayer/Lobby.cs, lines 429-448).
        [HotPath]
        internal static KitResult ReadMemberProperties(
            PFMultiplayer.Lobby lobby,
            PF.PFEntityKey member,
            out IDictionary<string, string> properties)
        {
            properties = null;
            ReadLobbyMarker.Begin();
            try
            {
                properties = lobby.GetMemberProperties(member);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        // The member's connection to PlayFab's notification service, which brings the lobby's updates
        // (APIs/PlayFabMultiplayer/Lobby.cs, lines 450-479). A failed read gives NotConnected.
        [HotPath]
        internal static KitResult ReadMemberConnection(
            PFMultiplayer.Lobby lobby,
            PF.PFEntityKey member,
            out bool isConnected)
        {
            isConnected = false;
            ReadLobbyMarker.Begin();
            try
            {
                isConnected =
                    lobby.GetMemberConnectionStatus(member) == PFMultiplayer.LobbyMemberConnectionStatus.Connected;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadLobbyMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static KitResult ReadSearchResult(PFMultiplayer.LobbySearchResult result, out SdkSearchResult read)
        {
            read = default;
            if (result == null)
            {
                return KitResult.Failure(KitErrorCode.SdkError);
            }

            ReadSearchResultMarker.Begin();
            try
            {
                // The owner ID is null for a lobby with no owner. Every lobby that this adapter lets others find
                // has an owner, so the caller skips such a result.
                string ownerId = result.OwnerEntity.Id;
                if (ownerId == null)
                {
                    return KitResult.Failure(KitErrorCode.SdkError);
                }

                read = new SdkSearchResult(
                    result.LobbyId,
                    result.ConnectionString,
                    ownerId,
                    result.CurrentMemberCount,
                    result.MaxMemberCount,
                    result.MembershipLock,
                    result.SearchProperties);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadSearchResultMarker.End();
            }

            return KitResult.Success;
        }

        // propertiesChanged: the update names member properties.
        // connectionChanged: the member's connection to the lobby's updates changed.
        [HotPath]
        internal static KitResult ReadMemberUpdate(
            PFMultiplayer.LobbyMemberUpdateSummary summary,
            out PF.PFEntityKey member,
            out bool propertiesChanged,
            out bool connectionChanged)
        {
            member = default;
            propertiesChanged = false;
            connectionChanged = false;
            if (summary == null)
            {
                return KitResult.Failure(KitErrorCode.SdkError);
            }

            ReadMemberUpdateMarker.Begin();
            try
            {
                member = summary.Member;
                List<string> keys = summary.UpdatedMemberPropertyKeys;
                propertiesChanged = keys != null && keys.Count > 0;
                connectionChanged = summary.ConnectionStatusUpdated;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadMemberUpdateMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        private static KitResult SdkFailure(int hresult) => KitResult.Failure(
            KitErrorCode.SdkError,
            hresult,
            retryMayHelp: true);

        [HotPath]
        private static KitResult Failure(Exception exception) =>
            KitResult.Failure(
                KitErrorCode.SdkError,
                exception.HResult < 0 ? exception.HResult : CallFailed,
                retryMayHelp: false);
    }
}
