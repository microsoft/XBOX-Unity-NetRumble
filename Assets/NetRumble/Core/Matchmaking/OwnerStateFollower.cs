// How a guest of a Quick Match group follows its owner's state: the owner's messages, the lobby envelope, one request.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>How a guest of a Quick Match group follows the state of the group's owner.</summary>
    /// <remarks>
    /// <para>
    /// One reducer takes the owner's state from every source: the owner's broadcast of a phase, the
    /// owner's answer to this guest's own request, and the search envelope in the group lobby. The
    /// guest's attempt number only moves forward, so a late or a repeated input never moves the
    /// guest back to an older attempt.
    /// </para>
    /// <para>
    /// Only an answer to this guest's own request can say that the owner gathers at attempt 0, the
    /// owner's first attempt. A broadcast never carries attempt 0.
    /// </para>
    /// <para>
    /// The guest acknowledges the owner's gathering: each time the owner's own message about it
    /// comes, and once for each attempt that only the lobby showed. The owner counts a member's Ready
    /// only after that acknowledgement, so a Ready never counts for a group that the member did not
    /// see.
    /// </para>
    /// <para>
    /// Within one attempt the guest follows the owner forward only: the freeze, the search, the
    /// cancel, the restore, and then a gathering again. It acknowledges the owner's freeze once for
    /// each attempt, and it never acknowledges a restore that is still running. It learns
    /// the time that is left of the search only from the owner, never from the lobby: a broadcast
    /// counts from its arrival, and an answer from the moment that the guest asked, so the guest's
    /// budget is never longer than the owner's. A later copy for the same attempt can only make it
    /// shorter.
    /// </para>
    /// <para>
    /// A guest that does not know the owner's state yet asks for it: one request at a time, with a
    /// deadline. Until it knows the state, it cannot press Ready, because its Ready would be about a
    /// group that it cannot see.
    /// </para>
    /// <para>
    /// A full group's private start is followed like a freeze: the guest acknowledges it once for
    /// each attempt. The follower keeps the start's four players, which only the lobby's envelope
    /// names, and the session of the owner's commit, which only the owner's message names. A private
    /// start has no search and no cancel, so neither moves it.
    /// </para>
    /// <para>
    /// The guest's wait for the owner's first state takes the deadline of its first request, and
    /// only that state ends the wait. An answer that the follower cannot take closes the request,
    /// but the wait keeps its deadline. Once the deadline has passed, the follower takes no state
    /// from any source, so a reply, a broadcast or an envelope that comes later never syncs the
    /// guest.
    /// </para>
    /// <para>
    /// The follower keeps what the guest knows, and it decides nothing else. It sends nothing: the
    /// flow sends the acknowledgement and the request that the follower asks for.
    /// </para>
    /// </remarks>
    internal sealed class OwnerStateFollower
    {
        private const int NoAttempt = -1;

        private readonly IMonotonicClock _clock;
        private int _gatheringAckedAttempt = NoAttempt;
        private int _freezeAckedAttempt = NoAttempt;
        private int _requestCount;
        private Deadline _requestEnds;
        private long _requestSentAt;

        // The time that is left of the search of one attempt, as the owner told it.
        private int _budgetAttempt = NoAttempt;
        private Deadline _searchEnds;

        // The wait for the owner's first state: it starts with the first request, and it keeps that request's deadline.
        private bool _isWaitingForState;
        private Deadline _stateEnds;

        // The players of the owner's private start of Attempt, from the group lobby's envelope.
        private PlayerKey[] _privateGroup = Array.Empty<PlayerKey>();

        public OwnerStateFollower(IMonotonicClock clock)
            => _clock = clock ?? throw new ArgumentNullException(nameof(clock));

        /// <summary>The owner's attempt that the guest follows.</summary>
        public int Attempt { get; private set; }

        /// <summary>How far the guest followed the owner within <see cref="Attempt"/>.</summary>
        public OwnerStage Stage { get; private set; }

        /// <summary>True once the guest took the owner's state from any source.</summary>
        public bool IsSynced { get; private set; }

        /// <summary>Why the owner's last attempt stopped, or <see cref="GroupFlowReason.None"/>.</summary>
        public GroupFlowReason Reason { get; private set; }

        /// <summary>The attempt that <see cref="Reason"/> belongs to, or 0.</summary>
        public int ReasonAttempt { get; private set; }

        /// <summary>The attempt of the owner's phase that the guest still has to acknowledge, or -1.</summary>
        public int AcknowledgementDue { get; private set; } = NoAttempt;

        /// <summary>
        /// The phase that <see cref="AcknowledgementDue"/> acknowledges:
        /// the owner's gathering, its freeze, or its private start.
        /// </summary>
        public GroupFlowPhase AcknowledgementPhase { get; private set; }

        /// <summary>
        /// True when the owner's attempt <see cref="Attempt"/> is the private start of a full group, not a search.
        /// </summary>
        public bool IsPrivateStart { get; private set; }

        /// <summary>
        /// The players of the owner's private start, from the group lobby's envelope. Empty until the guest read them.
        /// </summary>
        public ReadOnlySpan<PlayerKey> PrivateGroup => _privateGroup;

        /// <summary>
        /// The session under which the owner committed its private start of <see cref="Attempt"/>, or null.
        /// </summary>
        public GroupSessionId? CommittedSession { get; private set; }

        /// <summary>True when the guest knows the time that is left of the search of <see cref="Attempt"/>.</summary>
        public bool HasSearchBudget => _budgetAttempt >= 1 && _budgetAttempt == Attempt;

        /// <summary>
        /// When the search of <see cref="Attempt"/> ends. Read it only while <see cref="HasSearchBudget"/> is true.
        /// </summary>
        public Deadline SearchEnds => _searchEnds;

        /// <summary>The number of the guest's open request for the owner's state, or 0.</summary>
        public int PendingRequest { get; private set; }

        /// <summary>True when the open request has reached its deadline without an answer.</summary>
        public bool IsRequestOverdue => PendingRequest != 0 && _requestEnds.HasPassed(_clock);

        /// <summary>
        /// True when the guest still does not know the owner's state, and the deadline of its wait for
        /// that state has passed. The guest then has no group: nothing can sync it any more.
        /// </summary>
        public bool IsStateOverdue => _isWaitingForState && !IsSynced && _stateEnds.HasPassed(_clock);

        /// <summary>
        /// Takes the owner's broadcast of its phase. The time that is left of a search counts from now.
        /// </summary>
        public void TakeOwnerPhase(int attempt, GroupFlowPhase phase, in FlowPhaseDetail detail)
        {
            if (attempt > 0)
            {
                TakeOwnerState(attempt, phase, detail, _clock.NowMilliseconds);
            }
        }

        /// <summary>
        /// Takes the owner's answer to the open request. An answer to another request, or one that
        /// comes after the request's deadline, changes nothing. An answer that the follower cannot
        /// take closes the request, and the wait for the owner's first state keeps its deadline. The
        /// time that is left of a search counts from the moment that the guest asked.
        /// </summary>
        public void TakeStateReply(int attempt, GroupFlowPhase phase, in FlowPhaseDetail detail)
        {
            if (detail.RequestId <= 0 || detail.RequestId != PendingRequest || IsRequestOverdue)
            {
                return;
            }

            var askedAt = _requestSentAt;
            CloseRequest();
            if (attempt > 0)
            {
                TakeOwnerState(attempt, phase, detail, askedAt);
            }
            else if (attempt == 0 && phase == GroupFlowPhase.Gathering && Attempt == 0)
            {
                AdoptGathering(0, GroupFlowReason.None, fromOwner: true);
            }
        }

        /// <summary>
        /// Takes the search envelope that the owner published in the group lobby. The envelope never
        /// tells the time that is left of a search.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="envelope"/> is null.</exception>
        public void TakeEnvelope(SearchEnvelope envelope)
        {
            if (envelope is null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            switch (envelope.Phase)
            {
                case EnvelopePhase.Gathering:
                    AdoptGathering(envelope.Attempt, envelope.Reason, fromOwner: false);
                    break;
                case EnvelopePhase.Freezing:
                    AdoptFreeze(envelope.Attempt);
                    break;
                case EnvelopePhase.Searching:
                    AdoptSearch(envelope.Attempt, null, 0);
                    break;
                case EnvelopePhase.Cancelling:
                    AdoptCancelling(envelope.Attempt);
                    break;
                case EnvelopePhase.Private:
                    AdoptPrivate(envelope.Attempt);
                    NotePrivateGroup(envelope);
                    break;
            }
        }

        /// <summary>The flow sent the acknowledgement that <see cref="AcknowledgementDue"/> asked for.</summary>
        public void NoteAcknowledged()
        {
            if (AcknowledgementPhase == GroupFlowPhase.Gathering)
            {
                _gatheringAckedAttempt = AcknowledgementDue;
            }

            AcknowledgementDue = NoAttempt;
        }

        /// <summary>
        /// Opens a request for the owner's state, with its own budget. Does nothing while a request is
        /// open. The first request of a guest that does not know the owner's state also starts the
        /// wait for that state, with the same deadline. A later request never moves that deadline.
        /// </summary>
        public void OpenRequest(TimeSpan budget)
        {
            if (PendingRequest != 0)
            {
                return;
            }

            _requestCount++;
            PendingRequest = _requestCount;
            _requestSentAt = _clock.NowMilliseconds;
            _requestEnds = Deadline.After(_clock, budget);
            if (!IsSynced && !_isWaitingForState)
            {
                _isWaitingForState = true;
                _stateEnds = _requestEnds;
            }
        }

        /// <summary>Closes the open request: it was answered, or its deadline passed.</summary>
        public void CloseRequest()
        {
            PendingRequest = 0;
            _requestEnds = default;
        }

        /// <summary>
        /// Asks again for the open request, under a new number, because the guest could not take the
        /// answer to it. The new request ends at the old request's deadline, or at
        /// <paramref name="limit"/> when that comes first, so no time is added. An answer to the old
        /// number is not taken. Does nothing while no request is open.
        /// </summary>
        public void ReissueRequest(Deadline limit)
        {
            if (PendingRequest == 0)
            {
                return;
            }

            _requestCount++;
            PendingRequest = _requestCount;
            _requestSentAt = _clock.NowMilliseconds;
            if (limit.Remaining(_clock) < _requestEnds.Remaining(_clock))
            {
                _requestEnds = limit;
            }
        }

        // The owner reports its ticket's creation as its freeze. A private start is followed
        // until its commit: what comes after the commit belongs to the play session.
        private void TakeOwnerState(int attempt, GroupFlowPhase phase, in FlowPhaseDetail detail, long anchor)
        {
            switch (phase)
            {
                case GroupFlowPhase.Gathering:
                    AdoptGathering(attempt, detail.Reason, fromOwner: true);
                    break;
                case GroupFlowPhase.Freezing:
                case GroupFlowPhase.CreatingTicket:
                    AdoptFreeze(attempt);
                    break;
                case GroupFlowPhase.Searching:
                    AdoptSearch(attempt, detail.RemainingMilliseconds, anchor);
                    break;
                case GroupFlowPhase.Cancelling:
                    AdoptCancelling(attempt);
                    break;
                case GroupFlowPhase.RestoringStaging:
                    AdoptRestoring(attempt, detail.Reason);
                    break;
                case GroupFlowPhase.PrivatePreparing:
                    AdoptPrivate(attempt);
                    break;
                case GroupFlowPhase.CommittingStart:
                    AdoptPrivateCommit(attempt, detail.SessionId);
                    break;
            }
        }

        private void AdoptGathering(int attempt, GroupFlowReason reason, bool fromOwner)
        {
            if (attempt < Attempt || IsStateOverdue)
            {
                return;
            }

            var adopted = false;
            if (attempt > Attempt || Stage < OwnerStage.Gathering)
            {
                BeginStage(attempt, OwnerStage.Gathering);
                adopted = true;
                NoteReason(attempt, reason);
            }

            if (fromOwner || (adopted && _gatheringAckedAttempt != attempt))
            {
                AskAcknowledgement(attempt, GroupFlowPhase.Gathering);
            }
        }

        // The owner cancels the search of the attempt that this guest follows. Only a guest that followed the
        // attempt's freeze or search takes it: a cancel names no newer attempt, and a private start has no cancel.
        private void AdoptCancelling(int attempt)
        {
            if (IsStateOverdue
                || attempt != Attempt
                || IsPrivateStart
                || Stage == OwnerStage.None
                || Stage >= OwnerStage.Cancelling)
            {
                return;
            }

            Stage = OwnerStage.Cancelling;
        }

        // The owner restores the group after the attempt stopped, with the reason.
        // The guest acknowledges nothing yet: only the gathering after the restore asks for that.
        private void AdoptRestoring(int attempt, GroupFlowReason reason)
        {
            if (IsStateOverdue || attempt < Attempt || (attempt == Attempt && Stage >= OwnerStage.Restoring))
            {
                return;
            }

            BeginStage(attempt, OwnerStage.Restoring);
            NoteReason(attempt, reason);
        }

        private void NoteReason(int attempt, GroupFlowReason reason)
        {
            if (reason != GroupFlowReason.None && (ReasonAttempt != attempt || Reason != reason))
            {
                Reason = reason;
                ReasonAttempt = attempt;
            }
        }

        // A newer attempt, or the freeze of the current one. A freeze always has an attempt number of its own.
        private void AdoptFreeze(int attempt)
        {
            if (IsStateOverdue || attempt < Attempt || (attempt == Attempt && Stage >= OwnerStage.Frozen))
            {
                return;
            }

            BeginStage(attempt, OwnerStage.Frozen);
            Reason = GroupFlowReason.None;
            if (_freezeAckedAttempt != attempt)
            {
                _freezeAckedAttempt = attempt;
                AskAcknowledgement(attempt, GroupFlowPhase.Freezing);
            }
        }

        // A newer attempt that is the private start of a full group. The guest freezes, holds its readiness,
        // withdraws its activity and acknowledges the start, once for each attempt, as for a freeze.
        private void AdoptPrivate(int attempt)
        {
            if (IsStateOverdue || attempt < Attempt || (attempt == Attempt && Stage >= OwnerStage.Frozen))
            {
                return;
            }

            BeginStage(attempt, OwnerStage.Frozen);
            IsPrivateStart = true;
            Reason = GroupFlowReason.None;
            if (_freezeAckedAttempt != attempt)
            {
                _freezeAckedAttempt = attempt;
                AskAcknowledgement(attempt, GroupFlowPhase.PrivatePreparing);
            }
        }

        // The four players of the owner's private start, read once from the envelope of that attempt.
        private void NotePrivateGroup(SearchEnvelope envelope)
        {
            if (IsStateOverdue || envelope.Attempt != Attempt || !IsPrivateStart || _privateGroup.Length > 0)
            {
                return;
            }

            _privateGroup = envelope.Group.ToArray();
        }

        // The owner committed the private start of the attempt that the
        // guest follows, under this session. The first commit stays.
        private void AdoptPrivateCommit(int attempt, GroupSessionId? sessionId)
        {
            if (IsStateOverdue || attempt != Attempt || !IsPrivateStart || Stage != OwnerStage.Frozen
                || sessionId is null || CommittedSession.HasValue)
            {
                return;
            }

            CommittedSession = sessionId;
        }

        // The owner's search. A guest that missed the freeze takes the search as it is:
        // the owner is past the acknowledgements. A private start has no search.
        private void AdoptSearch(int attempt, int? remainingMilliseconds, long anchor)
        {
            if (IsStateOverdue || attempt < Attempt || (attempt == Attempt && IsPrivateStart))
            {
                return;
            }

            if (attempt > Attempt)
            {
                BeginStage(attempt, OwnerStage.None);
                Reason = GroupFlowReason.None;
            }

            if (Stage > OwnerStage.Searching)
            {
                return;
            }

            if (remainingMilliseconds is { } remaining && remaining >= 0)
            {
                AnchorBudget(remaining, anchor);
            }

            if (Stage < OwnerStage.Searching)
            {
                BeginStage(attempt, OwnerStage.Searching);
            }
        }

        // The budget counts from the anchor. A new attempt takes the new budget;
        // the same attempt keeps the shorter one.
        private void AnchorBudget(int remainingMilliseconds, long anchor)
        {
            var spent = Math.Max(0L, _clock.NowMilliseconds - anchor);
            var left = Math.Max(0L, remainingMilliseconds - spent);
            var candidate = Deadline.After(_clock, TimeSpan.FromMilliseconds(left));
            if (_budgetAttempt != Attempt || candidate.Remaining(_clock) < _searchEnds.Remaining(_clock))
            {
                _budgetAttempt = Attempt;
                _searchEnds = candidate;
            }
        }

        // Each new stage leaves the private start of the stage before it behind.
        private void BeginStage(int attempt, OwnerStage stage)
        {
            Attempt = attempt;
            Stage = stage;
            IsSynced = true;
            IsPrivateStart = false;
            _privateGroup = Array.Empty<PlayerKey>();
            CommittedSession = null;
        }

        private void AskAcknowledgement(int attempt, GroupFlowPhase phase)
        {
            AcknowledgementDue = attempt;
            AcknowledgementPhase = phase;
        }
    }

    /// <summary>
    /// How far a guest has followed its owner within one attempt. Within an attempt, the stage only moves forward.
    /// </summary>
    /// <remarks>
    /// A freeze always starts a new attempt number, and a gathering ends an attempt, so a gathering
    /// is the last stage of its attempt.
    /// </remarks>
    internal enum OwnerStage : byte
    {
        /// <summary>The guest knows nothing of the attempt yet.</summary>
        None = 0,

        /// <summary>The owner froze the group for a search, or for the private start of a full group.</summary>
        Frozen = 1,

        /// <summary>The owner's ticket searches.</summary>
        Searching = 2,

        /// <summary>The owner cancels the search, and waits for the service's answer.</summary>
        Cancelling = 3,

        /// <summary>The owner restores the group after the search stopped.</summary>
        Restoring = 4,

        /// <summary>The owner's group gathers: with no search in this attempt, or again after its stop.</summary>
        Gathering = 5,
    }
}
