// The game's lobby requests: their lookup, their answers and their deadlines.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using LobbyHandle = NetRumble.Platform.Networking.LobbyHandle;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabLobbies
    {
        private Lobby? Find(LobbyHandle lobby) => _lobbies.TryGetValue(lobby.Value, out var found) ? found : null;

        private Request? FindRequest(RequestId request)
        {
            foreach (var found in _requests)
            {
                if (found.Id == request)
                {
                    return found;
                }
            }

            return null;
        }

        private void GiveBackOpenRequests(Lobby lobby, Request leave)
        {
            foreach (var request in _requests)
            {
                if (request != leave && request.Lobby == lobby && !request.Answered && request.Kind != Kind.Leave)
                {
                    request.Abandoned = true;
                }
            }
        }

        private void Answer(
            Request request,
            PlatformResult outcome,
            LobbyJoinFailure joinFailure = LobbyJoinFailure.None,
            LobbyCallFailure? failure = null)
        {
            // A request that the caller gave back gets no answer, and its settlement follows its work in the PlayFab
            // adapter.
            if (request.Answered || request.Abandoned)
            {
                return;
            }

            request.Answered = true;
            request.Outcome = outcome;
            request.TimedOut = outcome.Status == PlatformStatus.TimedOut;
            var lobby = IsOpening(request.Kind) && outcome.Succeeded && request.Lobby is { } made
                ? made.Handle
                : request.Target;

            // Only a join that failed before its deadline has a kind; the caller words its own time-out.
            var kind = IsJoin(request.Kind) && outcome.Failed && !request.TimedOut
                ? joinFailure
                : LobbyJoinFailure.None;
            _answers.Add((request.Id, new LobbyResult(outcome, lobby, kind), failure));
        }

        private void AnswerKitFailure(
            Request request,
            string call,
            KitResult failed,
            LobbyJoinFailure joinFailure = LobbyJoinFailure.None)
            => Answer(
                request,
                KitResults.ToPlatform(call, failed),
                joinFailure,
                new LobbyCallFailure(request.Kind.ToString(), failed.Code.ToString(), failed.HResult));

        // A join by a code or by a connection string: the requests whose failed answers give a kind.
        private static bool IsJoin(Kind kind) => kind == Kind.JoinWithCode || kind == Kind.JoinWithConnectionString;

        private void Advance(Request request)
        {
            if (request.Answered && !request.HasOperation && !IsOpening(request.Kind) && request.Kind != Kind.Leave)
            {
                return;
            }

            switch (request.Kind)
            {
                case Kind.Create:
                case Kind.JoinArranged:
                case Kind.JoinWithCode:
                case Kind.JoinWithConnectionString:
                    AdvanceOpening(request);
                    break;
                case Kind.Leave:
                    AdvanceLeave(request);
                    break;
                default:
                    AdvanceUpdate(request);
                    break;
            }
        }

        private bool DeadlinePassed(Request request) => !request.Answered && request.Deadline.HasPassed(_clock);
    }
}
