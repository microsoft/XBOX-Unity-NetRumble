// A full group of four starts a private match: the owner's switch, and each guest's following of it.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // The owner prepares a private start. A new attempt of the owner starts this guest's attempt, with the
        // guest's own budget for the owner's start, taken now, once. The guest acknowledged the start already. It
        // reads the switch once the owner published it, and it takes the owner's commit for the session that it read.
        private void FollowOwnersPrivate(OwnerStateFollower follower)
        {
            var start = _private ??= PrivateStart.Follow(Deadline.After(_context.Clock, _context.Tuning.PrivateStart));
            var attempt = _search ??= SearchAttempt.Follow(follower.Attempt, start.GuestEnds);
            if (_step != FlowStep.Following)
            {
                MoveTo(GroupFlowPhase.PrivatePreparing, FlowStep.Following);
                if (HasEnded)
                {
                    return;
                }
            }

            TickPrivateFollowing(start);
            ReadPrivateSwitch(start, follower);
            if (!HasEnded && follower.CommittedSession is { } committed)
            {
                TakeOwnersCommit(attempt, start, committed);
            }
        }

        // The guest reads the switch that the owner published in the group lobby, once, while it can prove the
        // owner the owner of the lobby. A switch for the first match that names this player and its whole group is
        // acknowledged, once, and its session kept. One that leaves either out ends the Quick Match: the match does
        // not include this player's group. Until the guest knows its group from the lobby's envelope, it waits.
        private void ReadPrivateSwitch(PrivateStart start, OwnerStateFollower follower)
        {
            if (start.ReadSession.HasValue
                || follower.PrivateGroup.IsEmpty
                || ProveOwner() != OwnerProof.Proven
                || !_context.Services.Lobbies.TryRead(_groupLobby, out var lobby)
                || !PrivateControl.TryRead(lobby.Setup, _context.Tuning, out var control)
                || control.Round != 0)
            {
                return;
            }

            if (!control.Names(lobby.LocalPlayer, follower.PrivateGroup))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchMismatch));
                return;
            }

            start.NoteControlRead(control.SessionId);
            _network!.GroupFlow.SendAck(follower.Attempt, GroupFlowPhase.CommittingStart);
        }

        // The owner committed its private start. The guest takes the commit only for
        // the session that it read from the lobby. A commit that names another session,
        // or one that comes before the guest could read the switch, ends the Quick Match.
        private void TakeOwnersCommit(SearchAttempt attempt, PrivateStart start, GroupSessionId committed)
        {
            if (start.ReadSession != committed)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchMismatch));
                return;
            }

            EnterPrivateCommit(attempt);
        }

        // The guest's budget for the owner's private start. When it passes with nothing
        // committed or restored, the guest asks the owner for its state, once. Before that,
        // a message of the owner that the guest dropped makes it ask as soon as it can prove the owner again,
        // and an answer that it dropped is asked for again, once, on what is left of that request's deadline.
        // Each question has the deadline of a state request, and asking again adds no time.
        private void TickPrivateFollowing(PrivateStart start)
        {
            if (AskAtPrivateBudgetEnd(start))
            {
                return;
            }

            if (!start.IsCatchUpWanted || ProveOwner() != OwnerProof.Proven)
            {
                return;
            }

            var follower = _follower!;
            if (follower.PendingRequest == 0 || follower.IsRequestOverdue)
            {
                AskAboutPrivateStart(start);
            }
            else if (start.IsAskAgainDue(follower.PendingRequest))
            {
                var dropped = follower.PendingRequest;
                follower.ReissueRequest(start.GuestEnds);
                start.NoteAskedAgain(dropped, follower.PendingRequest);
                _network!.GroupFlow.RequestState(follower.PendingRequest, follower.Attempt);
            }
        }

        // When the guest's budget for the owner's private start passed with nothing
        // committed or restored, the guest asks the owner for its state, once.
        // The tick and each input of the guest check it first. True when the budget passed.
        private bool AskAtPrivateBudgetEnd(PrivateStart start)
        {
            if (!start.GuestEnds.HasPassed(_context.Clock))
            {
                return false;
            }

            if (!start.AskedAtEnd)
            {
                start.NoteAskedAtEnd();
                AskAboutPrivateStart(start);
            }

            return true;
        }

        // The guest asks the owner about its private start. A request that is out,
        // within its deadline, is that question. A request whose deadline passed is out no more,
        // so the guest closes it and asks anew: it was no question about the start,
        // because a question past its deadline ends the guest before any tick or input comes here.
        private void AskAboutPrivateStart(PrivateStart start)
        {
            var follower = _follower!;
            if (follower.IsRequestOverdue)
            {
                follower.CloseRequest();
            }

            if (follower.PendingRequest == 0)
            {
                RequestOwnerState();
            }

            start.NoteQuestion(follower.PendingRequest);
        }

        // The guest's question about the owner's private start got no answer by its deadline.
        private bool IsPrivateQuestionOverdue()
            => _step == FlowStep.Following
                && _private is { Question: > 0 } start
                && _follower!.PendingRequest == start.Question
                && _follower.IsRequestOverdue;

        // The owner answered after the guest's budget for the private start passed,
        // and the guest still follows that start: the owner is there, but it did not finish the start in time.
        // An answer that the start is still in preparation does this, as in Godot; so does any other
        // answer that moves the guest neither to a commit nor to a restore, so the wait keeps its bound.
        private bool IsPrivateStartOverdue()
            => _step == FlowStep.Following && _private is { } start && start.GuestEnds.HasPassed(_context.Clock);

        private static bool TryReadEnvelope(LobbyView lobby, [NotNullWhen(true)] out SearchEnvelope? envelope)
        {
            envelope = null;
            return lobby.Setup.TryGetProperty(LobbyControls.SearchKey, out var text)
                && SearchEnvelope.TryDecode(text, out envelope);
        }

        private static bool Includes(ReadOnlySpan<PlayerKey> group, PlayerKey player)
        {
            if (player.IsNone)
            {
                return false;
            }

            foreach (var key in group)
            {
                if (key == player)
                {
                    return true;
                }
            }

            return false;
        }

        // --- The owner's private start -------------------------------------------

        // A full group of four cannot search, so it starts a private match in its own lobby:
        // the group freezes with a new attempt number and the private start's one budget,
        // which also covers the switch and every member's reading of it.
        private void BeginPrivateStart(AdmittedGroup group)
        {
            _private = PrivateStart.Prepare(group, _network!.LocalPeerId);
            FreezeGroup(group, GroupFlowPhase.PrivatePreparing, EnvelopePhase.Private, _context.Tuning.PrivateStart);
        }

        // Each frozen member acknowledged the start. The owner reads the group, its ownership and
        // the budget again, and then asks for the switch: one checked update of the locked lobby,
        // with a new session ID and the four players. From here the owner cannot cancel.
        private void TrySwitch(SearchAttempt search, PrivateStart start)
        {
            var problem = PrivateProblem(search);
            if (problem != GroupFlowReason.None)
            {
                StopPrivate(problem);
                return;
            }

            start.BeginSwitch(_context.Setup.NewSessionId(), _context.Tuning);
            _lobbyRequest = _context.Services.Lobbies.Update(_groupLobby, start.SwitchChange(), search.FreezeEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.PrivatePreparing, FlowStep.Switching);
        }

        // What stands between the private start and its next step, as the reason of its stop, or none. The group
        // comes first, as in Godot: it changed, or a player of it is no longer ready. Then this player no longer owns
        // the lobby, the lobby is no longer locked, an earlier ticket still owes clean-up, or the budget passed.
        private GroupFlowReason PrivateProblem(SearchAttempt search)
        {
            if (!_context.Services.Lobbies.TryRead(_groupLobby, out var lobby)
                || !search.IsIntact(Roster(), lobby, _context.Tuning))
            {
                return GroupFlowReason.PrivateGroupChanged;
            }

            return !lobby.LocalPlayerIsOwner
                || !lobby.IsLocked
                || EarlierTicketOwesCleanup()
                || search.FreezeEnds.HasPassed(_context.Clock)
                ? GroupFlowReason.PrivateStartFailed
                : GroupFlowReason.None;
        }

        // The switch answered. A stop that came while the switch was out acts now. A switch that failed stops the
        // start with what stood in its way, if anything did. A switch that the lobby does not show as it was asked
        // for stops the start as failed, as in Godot. Else the owner waits for each member to read the switch.
        private void OnPrivateSwitched(PlatformResult outcome)
        {
            if (StopPrivateIfOverdue())
            {
                return;
            }

            var search = _search!;
            if (!search.IsStopping && outcome.Failed)
            {
                var problem = PrivateProblem(search);
                search.BeginStop(problem != GroupFlowReason.None ? problem : GroupFlowReason.PrivateStartFailed);
            }
            else if (!search.IsStopping && !IsSwitchShown(search, _private!))
            {
                search.BeginStop(GroupFlowReason.PrivateStartFailed);
            }

            if (search.IsStopping)
            {
                RestorePrivate(search);
                return;
            }

            MoveTo(GroupFlowPhase.PrivatePreparing, FlowStep.AwaitingCommitAcks);
            if (!HasEnded)
            {
                TryCommitPrivateStart();
            }
        }

        private bool IsSwitchShown(SearchAttempt search, PrivateStart start)
            => _context.Services.Lobbies.TryRead(_groupLobby, out var lobby)
                && start.IsSwitchShown(lobby, search.Number, _context.Tuning);

        // Each member read the switch and acknowledged it, so the owner commits the start
        // and tells the members its session. What stands in the way first undoes the switch.
        private void TryCommitPrivateStart()
        {
            var search = _search!;
            var problem = PrivateProblem(search);
            if (problem != GroupFlowReason.None)
            {
                StopPrivate(problem);
                return;
            }

            var start = _private!;
            if (!start.IsCommitAcknowledged())
            {
                return;
            }

            _network!.GroupFlow.BroadcastPhase(
                search.Number,
                GroupFlowPhase.CommittingStart,
                new FlowPhaseDetail(0, null, start.Control!.SessionId, null, GroupFlowReason.None));
            EnterPrivateCommit(search);
        }

        // The private start is committed, for the owner and for each guest: the group's own lobby is the play session,
        // and its first match starts with exactly the four. The attempt has its result once the flow's state shows
        // the commit. The owner takes the commit's budget now, readies the four, checks them once more and commits
        // the match; it answers each held question of the four about the start. A guest waits for the owner's
        // start on the commit's budget, taken at its own commit, and follows it once it can prove the owner.
        private void EnterPrivateCommit(SearchAttempt attempt)
        {
            var start = _private!;
            var group = Role == QuickMatchRole.Owner ? KeysOf(start.FrozenGroup) : _follower!.PrivateGroup.ToArray();
            var sessionId = Role == QuickMatchRole.Owner ? start.Control!.SessionId : start.ReadSession!.Value;
            var session = PlaySession.Private(_groupLobby, _network!, sessionId, PrivateOwner(start), group);
            var first = new FirstStart(session, _context);
            if (Role == QuickMatchRole.Owner)
            {
                first.CommitPrivate(start.FrozenGroup);
                _stepEnds = first.CommitEnds;
            }
            else
            {
                _stepEnds = Deadline.After(_context.Clock, _context.Tuning.Commit);
            }

            _search = null;
            _private = null;
            _session = session;
            _firstStart = first;
            _playOrigin = PlayOrigin.Private;
            _selectedCount = _context.Tuning.Capacity;
            Phase = GroupFlowPhase.CommittingStart;
            _step = Role == QuickMatchRole.Owner ? FlowStep.AwaitingRunning : FlowStep.AwaitingFirstStart;
            AttemptEnded?.Invoke(AttemptResult.PrivateCommitted(attempt.Number));
            if (HasEnded)
            {
                return;
            }

            if (Role != QuickMatchRole.Owner)
            {
                PublishView();
                if (!HasEnded)
                {
                    TryFollowFirstStart();
                }

                return;
            }

            session.Network.ReadyEveryone();
            if (!HasEnded && !first.Cohort!.IsIntact())
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchMemberLost));
                return;
            }

            if (!HasEnded)
            {
                CommitFirstMatch(session, first);
            }

            AnswerFirstStartRequests();
        }

        // The owner of a private match is the group's owner, who hosts the group's network:
        // for the owner, its own key from the frozen group; for a guest, the key that the network
        // authenticated for its host. A lobby that shows no owner at the commit changes neither.
        private PlayerKey PrivateOwner(PrivateStart start)
        {
            if (Role != QuickMatchRole.Owner)
            {
                return _context.Services.Networks.TryGetPeerKey(_groupLobby, MatchPeers.HostPeerId, out var host)
                    ? host
                    : PlayerKey.None;
            }

            foreach (var member in start.FrozenGroup.Members)
            {
                if (member.PeerId == _network!.LocalPeerId)
                {
                    return member.Player;
                }
            }

            return PlayerKey.None;
        }

        // The owner stops the private start, once, with reason; the first known reason stays.
        // Before the switch, the group is restored as after a stopped search. While the switch is out,
        // the stop is kept, and the switch's answer acts on it. After the switch, the owner undoes it.
        private void StopPrivate(GroupFlowReason reason)
        {
            if (HasEnded || Role != QuickMatchRole.Owner || Phase != GroupFlowPhase.PrivatePreparing
                || _search is not { } search || _private is not { } start)
            {
                return;
            }

            search.BeginStop(reason);
            if (_step == FlowStep.Switching)
            {
                return;
            }

            if (start.IsSwitchAsked)
            {
                RestorePrivate(search);
                return;
            }

            AbandonOpenRequest();
            BeginRestore(search);
        }

        // The switch was asked for, so the lobby can be private, and only a confirmed undo of the switch
        // proves the group's gathering again. The undo runs only when none of the flow's requests can
        // still change the lobby: else nothing proves the lobby's state, and the Quick Match ends.
        private void RestorePrivate(SearchAttempt search)
        {
            AbandonOpenRequest();
            if (!AreRequestsSettled())
            {
                End(QuickMatchResult.Of(QuickMatchEnd.PrivateNotStarted));
                return;
            }

            BeginRestore(search);
        }

        // The private start's one budget passed. The tick and every input of the owner check it first, so an input
        // that comes after the budget and before the tick finds the start stopped, and it starts nothing. A switch
        // that is still out is given back, so its work may still change the lobby. True when the start stopped here.
        private bool StopPrivateIfOverdue()
        {
            if (Role != QuickMatchRole.Owner || Phase != GroupFlowPhase.PrivatePreparing || _search is not { } search
                || !search.FreezeEnds.HasPassed(_context.Clock))
            {
                return false;
            }

            if (_step == FlowStep.Switching)
            {
                search.BeginStop(GroupFlowReason.PrivateStartFailed);
                RestorePrivate(search);
            }
            else
            {
                StopPrivate(GroupFlowReason.PrivateStartFailed);
            }

            return true;
        }
    }
}
