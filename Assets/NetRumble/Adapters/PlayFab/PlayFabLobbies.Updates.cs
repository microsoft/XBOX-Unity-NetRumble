// The update of a lobby: one PlayFab update for each step, and the check that the lobby shows it.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabLobbies
    {
        private void AdvanceUpdate(Request request)
        {
            var lobby = request.Lobby;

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
                            "The lobby update did not start before its deadline."));
                    return;
                }

                if (lobby is not { IsHeld: true, IsLeaving: false, HasEnded: false })
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "The lobby is not held, or it is being left or has ended."));
                    return;
                }

                // The PlayFab adapter runs one update of each lobby at a time, so the next waits for the one before it.
                if (lobby.ActiveUpdate is not null)
                {
                    return;
                }

                lobby.ActiveUpdate = request;
                request.Started = true;
                request.Step = NeedsLobbyStep(request) ? UpdateStep.Lobby : UpdateStep.Member;
                StartUpdateStep(request);
                return;
            }

            if (DeadlinePassed(request))
            {
                Answer(
                    request,
                    PlatformResult.Fail(PlatformStatus.TimedOut, "The lobby update did not end before its deadline."));
            }

            if (request.HasOperation && TryEnd(request, out var ended))
            {
                if (request.Answered || request.Abandoned)
                {
                    FreeUpdate(request);
                    return;
                }

                if (ended.Failed)
                {
                    AnswerKitFailure(
                        request,
                        request.Step == UpdateStep.Lobby ? "PlayerLobbies.UpdateLobby" : "PlayerLobbies.UpdateMember",
                        ended);
                    FreeUpdate(request);
                    return;
                }

                if (request.Step == UpdateStep.Lobby && HasMemberStep(request))
                {
                    request.Step = UpdateStep.Member;
                    StartUpdateStep(request);
                    return;
                }

                // A key that the update named for the first time joins the view, also when its value did not change.
                lobby!.ViewDirty = true;
                request.IsChecking = true;
                return;
            }

            if (!request.HasOperation && !request.IsChecking && !request.Answered && !request.Abandoned)
            {
                if (lobby is not { IsLeaving: false, HasEnded: false })
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "The lobby ended, or its leave started, before the update could start."));
                    FreeUpdate(request);
                    return;
                }

                // A step that the PlayFab adapter refused for a moment starts again.
                StartUpdateStep(request);
            }

            if (!request.HasOperation && (request.Answered || request.Abandoned))
            {
                FreeUpdate(request);
            }
        }

        private static bool NeedsLobbyStep(Request request)
            => request.Kind != Kind.Update
                || request.Change!.Access.HasValue
                || request.Change.SearchProperties.Length > 0
                || request.Change.Properties.Length > 0;

        private static bool HasMemberStep(Request request)
            => request.Kind == Kind.Update && request.Change!.MemberProperties.Length > 0;

        private void StartUpdateStep(Request request)
        {
            var lobby = request.Lobby!;
            KitResult started;
            OperationHandle operation;

            if (request.Step == UpdateStep.Lobby)
            {
                if (!_kit.GetInfo(lobby.Kit, out var info).Succeeded || !info.IsLocalPlayerOwner)
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "Only the lobby's owner changes the lobby, its access or its lock."));
                    FreeUpdate(request);
                    return;
                }

                // A lobby that has the lock already needs no update, only the check that its view shows it.
                if ((request.Kind == Kind.Lock || request.Kind == Kind.Unlock)
                    && info.IsLocked == (request.Kind == Kind.Lock))
                {
                    request.IsChecking = true;
                    return;
                }

                if (FillUpdate(request) is { } refused)
                {
                    Answer(request, refused);
                    FreeUpdate(request);
                    return;
                }

                started = _kit.UpdateLobby(lobby.Kit, _updateOptions, out operation);
            }
            else
            {
                _memberUpdate.Clear();

                if (Fill(_memberUpdate, request.Change!.MemberProperties, _memberKeys, forCreate: false) is { } refused)
                {
                    Answer(request, refused);
                    FreeUpdate(request);
                    return;
                }

                started = _kit.UpdateMember(lobby.Kit, _memberUpdate, out operation);
            }

            if (started.Failed)
            {
                if (!KitResults.IsWorthRetry(started))
                {
                    AnswerKitFailure(
                        request,
                        request.Step == UpdateStep.Lobby ? "PlayerLobbies.UpdateLobby" : "PlayerLobbies.UpdateMember",
                        started);
                    FreeUpdate(request);
                }

                return;
            }

            request.Operation = operation;
            request.HasOperation = true;
        }

        // Writes the lobby part of an update, a lock or an unlock into the update's options.
        private PlatformResult? FillUpdate(Request request)
        {
            _updateOptions.Reset();

            if (request.Kind == Kind.Lock || request.Kind == Kind.Unlock)
            {
                _updateOptions.SetLocked(request.Kind == Kind.Lock);
                return null;
            }

            var change = request.Change!;

            if (change.Access is { } access)
            {
                _updateOptions.SetAccess(KitAccess(access));
            }

            foreach (var property in change.SearchProperties)
            {
                _searchKeys.Add(property.Key);

                if (string.Equals(property.Key, _keys.JoinCodeKey, StringComparison.Ordinal))
                {
                    var code = JoinCode.FromText(property.Value.AsSpan(), out var joinCode);

                    if (code.Failed)
                    {
                        return KitResults.ToPlatform("JoinCode.FromText", code);
                    }

                    _updateOptions.SetJoinCode(joinCode);
                    continue;
                }

                if (_updateOptions.SearchProperties.Set(property.Key, property.Value) is { Failed: true } failed)
                {
                    return KitResults.ToPlatform("LobbyPropertySet.Set", failed);
                }
            }

            return Fill(_updateOptions.LobbyProperties, change.Properties, _lobbyKeys, forCreate: false);
        }

        private static void FreeUpdate(Request request)
        {
            request.IsChecking = false;

            if (request.Lobby is { } lobby && lobby.ActiveUpdate == request && !request.HasOperation)
            {
                lobby.ActiveUpdate = null;
            }
        }

        // An update answers Ok once the PlayFab adapter's copy of the lobby shows every value that it wrote.
        private void CheckUpdate(Request request)
        {
            var lobby = request.Lobby!;

            if (request.Answered || request.Abandoned || lobby.HasEnded || lobby.IsLeaving)
            {
                if (!request.Answered && !request.Abandoned)
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "The lobby ended, or its leave started, before the update showed."));
                }

                FreeUpdate(request);
                return;
            }

            if (DeadlinePassed(request))
            {
                Answer(
                    request,
                    PlatformResult.Fail(
                        PlatformStatus.TimedOut,
                        "The lobby did not show the update before its deadline."));
                FreeUpdate(request);
                return;
            }

            if (Shows(request))
            {
                Answer(request, PlatformResult.Ok());
                FreeUpdate(request);
            }
        }

        private bool Shows(Request request)
        {
            var lobby = request.Lobby!;

            if (!_kit.GetInfo(lobby.Kit, out var info).Succeeded)
            {
                return false;
            }

            if (request.Kind == Kind.Lock || request.Kind == Kind.Unlock)
            {
                return info.IsLocked == (request.Kind == Kind.Lock);
            }

            var change = request.Change!;

            if (change.Access is { } access && info.Access != KitAccess(access))
            {
                return false;
            }

            foreach (var property in change.SearchProperties)
            {
                var joinCode = string.Equals(property.Key, _keys.JoinCodeKey, StringComparison.Ordinal);

                if (!ShowsValue(
                    PropertyScope.Search,
                    lobby,
                    default,
                    property.Key,
                    property.Value,
                    ignoreCase: joinCode))
                {
                    return false;
                }
            }

            foreach (var entry in change.Properties)
            {
                if (!ShowsValue(PropertyScope.Lobby, lobby, default, entry.Key, entry.Value, ignoreCase: false))
                {
                    return false;
                }
            }

            var local = _signIn.EntityId;

            foreach (var entry in change.MemberProperties)
            {
                if (!ShowsValue(PropertyScope.Member, lobby, local, entry.Key, entry.Value, ignoreCase: false))
                {
                    return false;
                }
            }

            return true;
        }

        // True when the PlayFab adapter's copy holds the value. An empty value shows as a property that is gone.
        private bool ShowsValue(
            PropertyScope scope,
            Lobby lobby,
            in EntityId member,
            string key,
            string value,
            bool ignoreCase)
        {
            var read = ReadValue(scope, lobby, member, key, out var length);

            if (read.Code == KitErrorCode.NotFound)
            {
                return value.Length == 0;
            }

            if (read.Failed)
            {
                return false;
            }

            ReadOnlySpan<char> shown = _value.AsSpan(0, length);
            return ignoreCase
                ? shown.Equals(value.AsSpan(), StringComparison.OrdinalIgnoreCase)
                : shown.SequenceEqual(value.AsSpan());
        }

        // Copies one value of the PlayFab adapter's copy into the value buffer, which grows when the value is longer.
        private KitResult ReadValue(PropertyScope scope, Lobby lobby, in EntityId member, string key, out int length)
        {
            while (true)
            {
                var read = scope switch
                {
                    PropertyScope.Search => _kit.CopySearchProperty(lobby.Kit, key, _value, out length),
                    PropertyScope.Lobby => _kit.CopyLobbyProperty(lobby.Kit, key, _value, out length),
                    _ => _kit.CopyMemberProperty(lobby.Kit, member, key, _value, out length),
                };

                if (read.Code != KitErrorCode.BufferTooSmall || _value.Length >= LargestValueChars)
                {
                    return read;
                }

                _value = new char[_value.Length * 2];
            }
        }
    }
}
