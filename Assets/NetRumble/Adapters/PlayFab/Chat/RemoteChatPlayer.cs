using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // One remote chat control and what the PlayFab adapter knows about its player.
    // The answers of the privacy check belong to the confirmed XUID, not to the control (XboxPermissionAnswers).
    // The Party owner keeps a fixed set of these and reuses them. Use it on the main thread only.
    internal sealed class RemoteChatPlayer
    {
        private PARTY_CHAT_CONTROL_HANDLE _chatControl;
        private EntityId _entity;
        private int _generation;
        private XboxUserId _claimedXboxUserId;
        private XboxIdStatus _xboxIdStatus;

        // A fact change bumps the revision. The Party owner decides again when the decided revision differs.
        private int _revision;
        private int _decidedRevision;
        private ChatDecision _decision;
        private ChatLevers _appliedLevers;

        // The local player muted this player's voice. It adds to the decision, and it never lifts what the rules stop.
        private bool _mutedByPlayer;
        private bool _volumeApplied;
        private float _appliedVolume;

        // Tries in a row after which Party's settings still differ from the decision. A safe change failed
        // when the settings let through no chat that the decision stops, for example a failed grant.
        // A revocation failed when the settings still let through chat that the decision stops.
        private int _failedSafeChanges;
        private int _failedRevocations;

        internal PARTY_CHAT_CONTROL_HANDLE ChatControl
        {
            [HotPath]
            get => _chatControl;
        }

        // The PlayFab entity that Party authenticated for the player.
        internal EntityId Entity
        {
            [HotPath]
            get => _entity;
        }

        // Changes each time the item is freed, so that a running check can tell that its player left.
        internal int Generation
        {
            [HotPath]
            get => _generation;
        }

        internal XboxUserId ClaimedXboxUserId
        {
            [HotPath]
            get => _claimedXboxUserId;
        }

        internal XboxIdStatus XboxIdStatus
        {
            [HotPath]
            get => _xboxIdStatus;
        }

        internal bool NeedsDecision
        {
            [HotPath]
            get => _revision != _decidedRevision;
        }

        // The last decision. The typed text of the local player goes only to players whose decision allows text.
        internal ChatDecision Decision
        {
            [HotPath]
            get => _decision;
        }

        internal ChatLevers AppliedLevers
        {
            [HotPath]
            get => _appliedLevers;
        }

        internal bool MutedByPlayer
        {
            [HotPath]
            get => _mutedByPlayer;
        }

        // The settings that Party must have: the decision, with the local player's own mute.
        internal ChatLevers WantedLevers
        {
            [HotPath]
            get => ChatLevers.For(_decision, _mutedByPlayer);
        }

        // True when the local player may hear this player: the decision allows voice,
        // and the local player did not mute the player. It is the rule that mutes the player's
        // incoming audio in Party (ChatLevers.For). The captions of the chat follow it.
        internal bool MayBeHeard
        {
            [HotPath]
            get => !WantedLevers.IncomingAudioMuted;
        }

        internal int FailedSafeChanges
        {
            [HotPath]
            get => _failedSafeChanges;
        }

        [HotPath]
        internal bool HasVolume(float volume) => _volumeApplied && _appliedVolume == volume;

        [HotPath]
        internal void RecordVolume(float volume)
        {
            _appliedVolume = volume;
            _volumeApplied = true;
        }

        [HotPath]
        internal void ResetVolume() => _volumeApplied = false;

        internal int FailedRevocations
        {
            [HotPath]
            get => _failedRevocations;
        }

        // Party gives a new remote chat control no permissions and no mutes, so the item starts with Party's defaults.
        [HotPath]
        internal void Attach(PARTY_CHAT_CONTROL_HANDLE chatControl, in EntityId entity)
        {
            _chatControl = chatControl;
            _entity = entity;
            ResetVolume();
            _claimedXboxUserId = default;
            _xboxIdStatus = XboxIdStatus.None;
            _decision = ChatDecision.Denied;
            _appliedLevers = default;
            _mutedByPlayer = false;
            _failedSafeChanges = 0;
            _failedRevocations = 0;
            _revision = _decidedRevision + 1;
        }

        [HotPath]
        internal void Detach()
        {
            _chatControl = null;
            _entity = default;
            ResetVolume();
            _claimedXboxUserId = default;
            _xboxIdStatus = XboxIdStatus.None;
            _decision = ChatDecision.Denied;
            _appliedLevers = default;
            _mutedByPlayer = false;
            _failedSafeChanges = 0;
            _failedRevocations = 0;
            _generation++;
        }

        [HotPath]
        internal bool HasClaimed(XboxUserId xboxUserId) => _xboxIdStatus != XboxIdStatus.None
            && _claimedXboxUserId == xboxUserId;

        [HotPath]
        internal bool IsVerifiedAs(XboxUserId xboxUserId) => _xboxIdStatus == XboxIdStatus.Verified
            && _claimedXboxUserId == xboxUserId;

        // A new claim forgets the confirmation of the old one, so chat stops until the new claim is confirmed.
        [HotPath]
        internal void Claim(XboxUserId xboxUserId)
        {
            _claimedXboxUserId = xboxUserId;
            _xboxIdStatus = XboxIdStatus.Claimed;
            _revision++;
        }

        [HotPath]
        internal void BeginXboxIdCheck() => _xboxIdStatus = XboxIdStatus.Checking;

        [HotPath]
        internal void ConfirmXboxId()
        {
            _xboxIdStatus = XboxIdStatus.Verified;
            _revision++;
        }

        [HotPath]
        internal void RejectXboxId()
        {
            _xboxIdStatus = XboxIdStatus.Rejected;
            _revision++;
        }

        [HotPath]
        internal void FailXboxIdCheck() => _xboxIdStatus = XboxIdStatus.CheckFailed;

        [HotPath]
        internal void RetryFailedChecks()
        {
            if (_xboxIdStatus == XboxIdStatus.CheckFailed)
            {
                _xboxIdStatus = XboxIdStatus.Claimed;
            }
        }

        // Forgets the outcome of the check of the claim, so the claim is checked again and chat stops until then.
        [HotPath]
        internal void CheckClaimAgain()
        {
            if (_xboxIdStatus != XboxIdStatus.None)
            {
                Claim(_claimedXboxUserId);
            }
        }

        [HotPath]
        internal bool TryGetVerifiedXboxUserId(out XboxUserId xboxUserId)
        {
            if (_xboxIdStatus != XboxIdStatus.Verified)
            {
                xboxUserId = default;
                return false;
            }

            xboxUserId = _claimedXboxUserId;
            return true;
        }

        [HotPath]
        internal void RequestDecision() => _revision++;

        // A new decision gets new tries for its safe changes. A failed revocation keeps its
        // count while Party's settings still let through chat that the new decision stops,
        // so a decision that changes back and forth cannot keep a grant.
        [HotPath]
        internal void SetDecision(ChatDecision decision)
        {
            _decision = decision;
            _decidedRevision = _revision;
            ResetTries();
        }

        // The local player's own mute changes the settings that Party must have, as a new decision does.
        [HotPath]
        internal void SetMutedByPlayer(bool muted)
        {
            if (_mutedByPlayer == muted)
            {
                return;
            }

            _mutedByPlayer = muted;
            ResetTries();
        }

        // Records the settings that Party has after a try to reach the decision.
        [HotPath]
        internal void RecordLevers(ChatLevers applied)
        {
            ChatLevers wanted = WantedLevers;
            _appliedLevers = applied;
            if (applied.AllowsMoreThan(wanted))
            {
                _failedRevocations++;
                _failedSafeChanges = 0;
                return;
            }

            _failedRevocations = 0;
            _failedSafeChanges = applied.Matches(wanted) ? 0 : _failedSafeChanges + 1;
        }

        [HotPath]
        private void ResetTries()
        {
            _failedSafeChanges = 0;
            if (!_appliedLevers.AllowsMoreThan(WantedLevers))
            {
                _failedRevocations = 0;
            }
        }
    }
}
