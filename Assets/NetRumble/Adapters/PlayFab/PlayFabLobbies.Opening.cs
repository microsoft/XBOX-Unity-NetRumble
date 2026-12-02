// The create and the join of a lobby, from the game's request to PlayFab's answer.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Lobby;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using KitLobbyHandle = NetRumble.Adapters.PlayFab.Lobby.LobbyHandle;
using LobbyHandle = NetRumble.Platform.Networking.LobbyHandle;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabLobbies
    {
        // A create or a join: its start, its operation in the PlayFab adapter, and the lobby that it made.
        private void AdvanceOpening(Request request)
        {
            if (!request.Started)
            {
                if (request.Abandoned)
                {
                    return;
                }

                if (DeadlinePassed(request))
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.TimedOut,
                            "The lobby create or join did not start before its deadline."));
                    return;
                }

                if (request.Kind == Kind.Create)
                {
                    StartCreate(request);
                }
                else
                {
                    StartJoin(request);
                }

                return;
            }

            // The deadline decides before a late answer of the PlayFab adapter, as at a tick.
            if (request.HasOperation && (request.Abandoned || DeadlinePassed(request)) && !request.CancelSent)
            {
                if (!request.Abandoned)
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.TimedOut,
                            "The lobby create or join did not end before its deadline."));
                }

                // The PlayFab adapter ends the operation at once, and it leaves the lobby when PlayFab makes it.
                _ = request.Operation.Cancel();
                request.CancelSent = true;
            }

            if (!request.HasOperation || !TryEnd(request, out var ended))
            {
                return;
            }

            var lobby = request.Lobby!;

            if (ended.Failed)
            {
                AnswerKitFailure(request, KitCall(request.Kind), ended, LobbyJoinFailures.Of(ended));
                return;
            }

            lobby.IsJoined = true;
            lobby.ViewDirty = true;

            if (request.Answered || request.Abandoned)
            {
                // Nobody holds the lobby that PlayFab made, so the adapter leaves it, once.
                StartOwnLeave(lobby);
                return;
            }

            // The PlayFab adapter can end the new lobby in the pump that ends its create or its join.
            if (lobby.HasEnded)
            {
                Answer(
                    request,
                    PlatformResult.Fail(
                        PlatformStatus.Failed,
                        "The PlayFab adapter ended the lobby before its create or join answered."),
                    LobbyJoinFailure.Ended);
                return;
            }

            lobby.IsHeld = true;
            Answer(request, PlatformResult.Ok());
        }

        // The name of the PlayFab adapter's call of a create or a join, for the detail of an answer.
        private static string KitCall(Kind kind) => kind switch
        {
            Kind.JoinArranged => "PlayerMatchmaking.JoinMatchLobby",
            Kind.JoinWithCode => "PlayerLobbies.JoinLobbyWithCode",
            Kind.JoinWithConnectionString => "PlayerLobbies.JoinLobby",
            _ => "PlayerLobbies.CreateLobby",
        };

        // Starts a join in the PlayFab adapter. A join that the PlayFab adapter refuses ends at once, with its kind;
        // an arranged join has none. A join by a code or by a connection string that the PlayFab adapter refuses
        // for a moment (InvalidState or PoolFull with a retry hint, for example while the PlayFab adapter loads the
        // library's file) stays unstarted, and the next update tries again until its deadline, as a create does.
        // An arranged join comes after matchmaking, whose tickets started the library already.
        private void StartJoin(Request request)
        {
            KitResult started;
            KitLobbyHandle kitLobby;
            OperationHandle operation;

            if (request.Kind == Kind.JoinArranged)
            {
                if (_arranged is null)
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Unavailable,
                            "The PlayFab adapter's matchmaking did not start, so the game joins no arranged lobby."));
                    return;
                }

                if (!_arranged.TryJoinLobby(
                    request.Arranged,
                    request.MaxMembers,
                    out started,
                    out kitLobby,
                    out operation))
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "The reference names no matched ticket that the caller holds, so it joins no lobby."));
                    return;
                }

                if (started.Failed)
                {
                    AnswerKitFailure(request, KitCall(request.Kind), started);
                    return;
                }
            }
            else if (request.Kind == Kind.JoinWithCode)
            {
                // A code that the PlayFab adapter refuses fits no lobby, so no lobby has it.
                var code = JoinCode.FromText(request.JoinText!.AsSpan(), out var joinCode);

                if (code.Failed)
                {
                    AnswerKitFailure(request, "JoinCode.FromText", code, LobbyJoinFailure.NotFound);
                    return;
                }

                _codeSearch.Clear();

                if (request.CodeSearch is { } required && FillSearch(required.SearchProperties) is { } refused)
                {
                    Answer(request, refused, LobbyJoinFailure.Unknown);
                    return;
                }

                started = _kit.JoinLobbyWithCode(joinCode, _codeSearch, out kitLobby, out operation);

                if (started.Failed)
                {
                    if (!KitResults.IsWorthRetry(started))
                    {
                        AnswerKitFailure(
                            request,
                            KitCall(request.Kind),
                            started,
                            LobbyJoinFailures.OfCodeSearchStart(started));
                    }

                    return;
                }
            }
            else
            {
                started = _kit.JoinLobby(request.JoinText!, out kitLobby, out operation);

                if (started.Failed)
                {
                    if (!KitResults.IsWorthRetry(started))
                    {
                        AnswerKitFailure(request, KitCall(request.Kind), started, LobbyJoinFailures.Of(started));
                    }

                    return;
                }
            }

            Track(request, kitLobby, operation);
        }

        // Writes the required search properties of a join by a code.
        // Their keys join the views, so the caller can check the lobby.
        private PlatformResult? FillSearch(ReadOnlySpan<LobbyProperty> properties)
        {
            foreach (var property in properties)
            {
                _searchKeys.Add(property.Key);

                if (_codeSearch.Set(property.Key, property.Value) is { Failed: true } failed)
                {
                    return KitResults.ToPlatform("LobbyPropertySet.Set", failed);
                }
            }

            return null;
        }

        private void StartCreate(Request request)
        {
            var setup = request.Setup!;
            _createOptions.Reset();
            _createOptions.MaxMembers = setup.MaxMembers;
            _createOptions.Access = KitAccess(setup.Access);
            _createOptions.OwnerMigration = LobbyOwnerMigration.Automatic;

            if (FillCreate(
                setup,
                request.MemberChange is { } members ? members.MemberProperties : default) is { } refused)
            {
                Answer(request, refused);
                return;
            }

            var started = _kit.CreateLobby(_createOptions, out var kitLobby, out var operation);

            if (started.Failed)
            {
                if (!KitResults.IsWorthRetry(started))
                {
                    AnswerKitFailure(request, "PlayerLobbies.CreateLobby", started);
                }

                return;
            }

            Track(request, kitLobby, operation);
        }

        // Tracks the lobby of a create or a join that the PlayFab adapter started, until the PlayFab adapter ends it.
        private void Track(Request request, KitLobbyHandle kitLobby, OperationHandle operation)
        {
            _lastLobby++;
            var lobby = new Lobby(new LobbyHandle(_lastLobby), kitLobby);
            _lobbies.Add(lobby.Handle.Value, lobby);
            RemoveByKit(kitLobby);
            _byKit.Add(lobby);
            request.Lobby = lobby;
            request.Started = true;
            request.Operation = operation;
            request.HasOperation = true;
        }

        // Writes the setup into the options of a create.
        // Returns the refusal of a value that the PlayFab adapter cannot take, or null.
        private PlatformResult? FillCreate(LobbySetup setup, ReadOnlySpan<LobbyEntry> memberProperties)
        {
            foreach (var property in setup.SearchProperties)
            {
                _searchKeys.Add(property.Key);

                if (string.Equals(property.Key, _keys.JoinCodeKey, StringComparison.Ordinal))
                {
                    var code = JoinCode.FromText(property.Value.AsSpan(), out var joinCode);

                    if (code.Failed)
                    {
                        return KitResults.ToPlatform("JoinCode.FromText", code);
                    }

                    _createOptions.JoinCode = joinCode;
                    continue;
                }

                if (_createOptions.SearchProperties.Set(property.Key, property.Value) is { Failed: true } failed)
                {
                    return KitResults.ToPlatform("LobbyPropertySet.Set", failed);
                }
            }

            if (Fill(_createOptions.LobbyProperties, setup.Properties, _lobbyKeys, forCreate: true) is { } lobbyRefused)
            {
                return lobbyRefused;
            }

            return Fill(_createOptions.MemberProperties, memberProperties, _memberKeys, forCreate: true);
        }

        // Writes entries into a property list.
        // An empty text deletes a property in an update, and a create leaves it out.
        private static PlatformResult? Fill(
            LobbyPropertySet target,
            ReadOnlySpan<LobbyEntry> entries,
            KnownKeys known,
            bool forCreate)
        {
            foreach (var entry in entries)
            {
                known.Add(entry.Key);

                if (entry.Value.Length == 0 && forCreate)
                {
                    continue;
                }

                if (target.Set(entry.Key, entry.Value.Length == 0 ? null! : entry.Value) is { Failed: true } failed)
                {
                    return KitResults.ToPlatform("LobbyPropertySet.Set", failed);
                }
            }

            return null;
        }
    }
}
