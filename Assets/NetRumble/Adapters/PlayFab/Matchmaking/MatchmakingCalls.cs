using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    // Every call that the matchmaking feature makes into the PlayFab SDK's matchmaking API,
    // and every read of an SDK ticket object. Each one runs inside its own profiler marker, so a measurement shows the
    // SDK's garbage apart from the PlayFab adapter's own. A call that throws gives SdkError with the HRESULT of the
    // exception. A call that fails at once returns null or nothing, and the SDK gives its HRESULT to
    // MultiplayerLibrary.LastError. The commands use only the entity-handle versions of the native matchmaking
    // functions: the SDK's PlayFabMultiplayer class calls them
    // (InteropWrapper/PlayFabMultiplayer/PFMultiplayerMatchmaking.cs, lines 73 and 132). The SDK makes new lists,
    // arrays and strings for most of these calls. They are control operations, so a measurement compares their garbage
    // with a budget.
    internal static class MatchmakingCalls
    {
        // E_FAIL: a call threw an exception without a failure HRESULT.
        private const int CallFailed = unchecked((int)0x80004005);

        private static readonly ProfilerMarker CreateMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.CreateMatchmakingTicket");
        private static readonly ProfilerMarker JoinMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.JoinMatchmakingTicketFromId");
        private static readonly ProfilerMarker CancelMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "MatchmakingTicket.Cancel");
        private static readonly ProfilerMarker ReadTicketMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "MatchmakingTicket.Read");
        private static readonly ProfilerMarker ReadMatchMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "MatchmakingTicket.GetMatchDetails");
        private static readonly ProfilerMarker LocalUserMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "MatchUser.Set");

        // Puts the local player into the request: the SDK's MatchUser holds the player's entity and attributes.
        [HotPath]
        internal static KitResult SetLocalUser(
            PFMultiplayer.MatchUser[] localUsers,
            PF.PFPlayerEntity entity,
            string attributes)
        {
            LocalUserMarker.Begin();
            try
            {
                localUsers[0] = new PFMultiplayer.MatchUser(entity, attributes);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                LocalUserMarker.End();
            }

            return KitResult.Success;
        }

        // Creates a ticket for the local player, and for the other members of a group.
        // ticket is null when the call failed at once. The SDK takes the other members
        // only as a List (APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs, lines 795-819).
        [HotPath]
        internal static KitResult CreateTicket(
            IList<PFMultiplayer.MatchUser> localUsers,
            string queueName,
            List<PF.PFEntityKey> otherMembers,
            uint timeoutSeconds,
            out PFMultiplayer.MatchmakingTicket ticket)
        {
            ticket = null;
            CreateMarker.Begin();
            try
            {
                ticket = PFMultiplayer.PlayFabMultiplayer.CreateMatchmakingTicket(
                    localUsers,
                    queueName,
                    otherMembers,
                    timeoutSeconds);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                CreateMarker.End();
            }

            return KitResult.Success;
        }

        // Adds the local player to the ticket of the group's leader.
        // ticket is null when the call failed at once. The native join takes no other members,
        // but the SDK still copies the list with ToList, so a null list throws ArgumentNullException
        // (APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs, lines 899-924). So the caller gives an empty list.
        [HotPath]
        internal static KitResult JoinTicket(
            IList<PFMultiplayer.MatchUser> localUsers,
            string ticketId,
            string queueName,
            IList<PF.PFEntityKey> noMembers,
            out PFMultiplayer.MatchmakingTicket ticket)
        {
            ticket = null;
            JoinMarker.Begin();
            try
            {
                ticket = PFMultiplayer.PlayFabMultiplayer.JoinMatchmakingTicketFromId(
                    localUsers,
                    ticketId,
                    queueName,
                    noMembers);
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

        // Asks PlayFab to cancel a ticket. PlayFab answers with the ticket's completion:
        // canceled, or matched when the match came first. The native library retries a cancel that fails
        // for a reason that a retry may fix (the GDK 260404 header PFMatchmaking.h, lines 764-774).
        [HotPath]
        internal static KitResult Cancel(PFMultiplayer.MatchmakingTicket ticket)
        {
            CancelMarker.Begin();
            try
            {
                ticket.Cancel();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                CancelMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static KitResult ReadStatus(
            PFMultiplayer.MatchmakingTicket ticket,
            out PFMultiplayer.MatchmakingTicketStatus status)
        {
            status = PFMultiplayer.MatchmakingTicketStatus.Failed;
            ReadTicketMarker.Begin();
            try
            {
                status = ticket.Status;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadTicketMarker.End();
            }

            return KitResult.Success;
        }

        // The ID is empty until PlayFab has the ticket: while the ticket is created, and after a failure before that
        // (the GDK 260404 header PFMatchmaking.h, lines 792-799). The SDK makes a new string for each read.
        [HotPath]
        internal static KitResult ReadTicketId(PFMultiplayer.MatchmakingTicket ticket, out string ticketId)
        {
            ticketId = null;
            ReadTicketMarker.Begin();
            try
            {
                ticketId = ticket.TicketId;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadTicketMarker.End();
            }

            return KitResult.Success;
        }

        // Reads the match of a matched ticket. It keeps each member's entity ID in members, up to its length. The SDK
        // makes new lists and strings for the match (APIs/PlayFabMultiplayer/MatchmakingMatchDetails.cs, lines 44-53).
        [HotPath]
        internal static KitResult ReadMatch(
            PFMultiplayer.MatchmakingTicket ticket,
            EntityId[] members,
            out SdkMatch match)
        {
            match = default;
            PFMultiplayer.MatchmakingMatchDetails details = null;
            ReadMatchMarker.Begin();
            try
            {
                details = ticket.GetMatchDetails();
                if (details != null)
                {
                    IList<PFMultiplayer.MatchmakingTicketMatchMember> found = details.Members;
                    int count = found == null ? 0 : found.Count;
                    int kept = 0;
                    for (int index = 0; index < count && kept < members.Length; index++)
                    {
                        PFMultiplayer.MatchmakingTicketMatchMember member = found[index];
                        if (member != null && EntityId.FromText(member.EntityKey.Id, out EntityId id).Succeeded)
                        {
                            members[kept] = id;
                            kept++;
                        }
                    }

                    match = new SdkMatch(details.MatchId, details.LobbyArrangementString, count, kept);
                }
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadMatchMarker.End();
            }

            return details == null
                ? KitResult.Failure(KitErrorCode.SdkError, CallFailed, retryMayHelp: false)
                : KitResult.Success;
        }

        [HotPath]
        internal static KitResult SdkFailure(int hresult) => KitResult.Failure(
            KitErrorCode.SdkError,
            hresult < 0 ? hresult : CallFailed,
            retryMayHelp: true);

        [HotPath]
        private static KitResult Failure(Exception exception) =>
            KitResult.Failure(
                KitErrorCode.SdkError,
                exception.HResult < 0 ? exception.HResult : CallFailed,
                retryMayHelp: false);
    }
}
