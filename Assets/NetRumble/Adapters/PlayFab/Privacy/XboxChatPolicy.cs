using System;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The chat rules of an Xbox session, as Godot NetRumble and MonoGame NetRumble apply them. Voice uses the player's
    // own default devices with the player's XUID, never with an empty XUID. Another player's XUID is a claim:
    // the owner lookup names the account that owns it, and the claim holds only when that account is the entity
    // that Party authenticated. For the confirmed XUIDs, one privacy check reads the mute list and the avoid list,
    // and it checks voice and text separately. Chat stays off until both checks answer (XboxChatRule).
    // One owner lookup and one privacy check run at a time, each with the time limit of the settings.
    // A check that got no answer runs again when the roster changes. Each check reads the lists again.
    // Each list reply that succeeds applies at once to every confirmed player: also while the rest of the check runs,
    // and also after the time limit dropped the check. The time limit drops only the answers for voice and text.
    // The answers for voice and text belong to the confirmed XUID, not to one chat control (XboxPermissionAnswers).
    // Every remote chat control with that XUID shares one answer, and a newer answer reaches all of them at once.
    // An answer stays until the session ends, or until CheckAgain drops every answer after the account of
    // the local player changed. Godot NetRumble also keeps one answer for each XUID, and on a roster change
    // it asks only for XUIDs that have no answer yet, and it applies the lists to every player (6db9e8e:
    // scripts/services/privacy_service.gd, lines 100-136; scripts/autoload/platform_session.gd,
    // lines 639-640 and 647-706). So no newer answer can contradict a kept answer.
    internal sealed class XboxChatPolicy : IChatPolicy
    {
        private const string LookupStartFailedMessage =
            "The PlayFab adapter could not start the check of an Xbox ID claim. "
            + "It checks the claim again when the roster changes.";
        private const string LookupFailedMessage =
            "PlayFab gave no answer for an Xbox ID claim. The PlayFab adapter checks the claim again when the roster "
                + "changes.";
        private const string LookupTimedOutMessage =
            "The check of an Xbox ID claim took too long. The PlayFab adapter checks the claim again when the roster "
                + "changes.";
        private const string ClaimRejectedMessage =
            "An Xbox ID claim does not match the PlayFab entity that Party authenticated. "
            + "Chat with that player stays off.";
        private const string AnswersFullMessage =
            "The PlayFab adapter has no place for the privacy answers of another Xbox ID. Chat with that player stays "
                + "off.";
        private const string PrivacyStartFailedMessage =
            "The PlayFab adapter could not start an Xbox privacy check. It checks again when the roster changes.";
        private const string PrivacyFailedMessage =
            "The Xbox privacy check got no answer. Chat with those players stays off until the roster changes.";
        private const string PrivacyTimedOutMessage =
            "The Xbox privacy check took too long. Chat with those players stays off until the roster changes.";

        private readonly IXboxPrivacy _privacy;
        private readonly KitLog _log;
        private readonly TimeSpan _checkTimeout;
        private readonly XboxPermissionAnswers _answers;

        // The entries of the running privacy check, with the generation and the XUID that each had when it started.
        private readonly int[] _batchEntries;
        private readonly int[] _batchGenerations;
        private readonly XboxUserId[] _batchXboxUserIds;

        private IXboxIdOwnerLookup _ownerLookup;
        private XboxUserId _localXboxUserId;
        private string _voiceDeviceContext;
        private int _seenRosterVersion;
        private int _seenListsVersion;

        private RemoteChatPlayer _lookupPlayer;
        private int _lookupGeneration;
        private XboxUserId _lookupXboxUserId;
        private MonotonicTime _lookupDeadline;

        private int _batchCount;
        private MonotonicTime _batchDeadline;

        // Allocates the arrays here, at setup.
        internal XboxChatPolicy(IXboxPrivacy privacy, KitLog log, int capacity, TimeSpan checkTimeout)
        {
            _privacy = privacy;
            _log = log;
            _checkTimeout = checkTimeout;
            _answers = new XboxPermissionAnswers(capacity);
            _batchEntries = new int[capacity];
            _batchGenerations = new int[capacity];
            _batchXboxUserIds = new XboxUserId[capacity];
        }

        public XboxUserId LocalXboxUserId
        {
            [HotPath]
            get => _localXboxUserId;
        }

        // True while a privacy call of Unity's GDK package can still call back, also after the session ended.
        internal bool HasPendingCallbacks
        {
            [HotPath]
            get => _privacy.HasPendingCallbacks;
        }

        [HotPath]
        internal KitResult Begin(XUserHandle user, IXboxIdOwnerLookup ownerLookup)
        {
            KitResult opened = _privacy.Open(user, out XboxUserId localXboxUserId);
            if (opened.Failed)
            {
                return opened;
            }

            _ownerLookup = ownerLookup;
            _localXboxUserId = localXboxUserId;
            _seenListsVersion = _privacy.ListsVersion;

            // Party takes the XUID as text. Open refuses XUID 0, so the text is never empty.
            _voiceDeviceContext = localXboxUserId.CopyToString();
            return KitResult.Success;
        }

        // Party needs the user's XUID for "platform user default" (Party.h, lines 9489-9509).
        [HotPath]
        public void SelectVoiceDevices(
            PARTY_CHAT_CONTROL_HANDLE localChatControl,
            out uint inputError,
            out uint outputError)
        {
            const PARTY_AUDIO_DEVICE_SELECTION_TYPE PlayerDefault =
                PARTY_AUDIO_DEVICE_SELECTION_TYPE.PARTY_AUDIO_DEVICE_SELECTION_TYPE_PLATFORM_USER_DEFAULT;
            inputError = PartyCalls.SetAudioInput(localChatControl, PlayerDefault, _voiceDeviceContext);
            outputError = PartyCalls.SetAudioOutput(localChatControl, PlayerDefault, _voiceDeviceContext);
        }

        [HotPath]
        public void Update(RemoteChatPlayers players, MonotonicTime now)
        {
            if (players.RosterVersion != _seenRosterVersion)
            {
                _seenRosterVersion = players.RosterVersion;
                players.RetryFailedChecks();
                _answers.RetryFailedChecks();
            }

            UpdateOwnerLookup(players, now);
            ApplyNewLists(players);
            UpdatePrivacyCheck(players, now);
        }

        // Chat needs the confirmed XUID, its answers for voice and text, and both lists.
        [HotPath]
        public ChatDecision Decide(RemoteChatPlayer player)
        {
            if (player.XboxIdStatus != XboxIdStatus.Verified)
            {
                return ChatDecision.Denied;
            }

            XboxUserId xboxUserId = player.ClaimedXboxUserId;
            bool answered = _answers.TryRead(xboxUserId, out bool voicePermitted, out bool textPermitted);
            _privacy.ReadListMembership(xboxUserId, out XboxListMembership muteList, out XboxListMembership avoidList);
            bool privacyKnown =
                answered && muteList != XboxListMembership.Unknown && avoidList != XboxListMembership.Unknown;
            XboxPrivacyFacts privacy = new XboxPrivacyFacts(
                voicePermitted,
                textPermitted,
                muteList == XboxListMembership.Listed,
                avoidList == XboxListMembership.Listed);
            return XboxChatRule.Decide(new RemoteChatFacts(true, privacyKnown, privacy));
        }

        [HotPath]
        public void End()
        {
            if (_lookupPlayer is not null)
            {
                _ownerLookup.Release();
                _lookupPlayer = null;
            }

            ClearBatch();
            _answers.Clear();
            _privacy.Close();
            _ownerLookup = null;
            _localXboxUserId = default;
            _voiceDeviceContext = null;
        }

        // The account of the local player changed, so the answers of the session can be out of date.
        // The policy drops its running checks with their answers, forgets the answers and the lists, and checks each
        // claim and its privacy again. Chat with each player stays off until then, as at the start of a session.
        [HotPath]
        public void CheckAgain(RemoteChatPlayers players)
        {
            if (_lookupPlayer is not null)
            {
                _ownerLookup.Release();
                _lookupPlayer = null;
            }

            _privacy.Release();
            ClearBatch();
            _answers.Clear();
            _privacy.ForgetLists();
            players.CheckClaimsAgain();
            players.RequestAllDecisions();
        }

        private static RemoteChatPlayer FindClaimToCheck(RemoteChatPlayers players)
        {
            for (int index = 0; index < players.Count; index++)
            {
                RemoteChatPlayer player = players.At(index);
                if (player.XboxIdStatus == XboxIdStatus.Claimed)
                {
                    return player;
                }
            }

            return null;
        }

        private void UpdateOwnerLookup(RemoteChatPlayers players, MonotonicTime now)
        {
            if (_lookupPlayer is not null)
            {
                if (_ownerLookup.IsFinished)
                {
                    FinishOwnerLookup(players);
                }
                else if (now >= _lookupDeadline)
                {
                    DropOwnerLookup();
                }
                else
                {
                    return;
                }
            }

            RemoteChatPlayer player = FindClaimToCheck(players);
            if (player is null)
            {
                return;
            }

            XboxUserId claimed = player.ClaimedXboxUserId;
            KitResult started = _ownerLookup.Start(claimed);
            if (started.Failed)
            {
                player.FailXboxIdCheck();
                _log.Write(LogLevel.Warning, LookupStartFailedMessage, started);
                return;
            }

            player.BeginXboxIdCheck();
            _lookupPlayer = player;
            _lookupGeneration = player.Generation;
            _lookupXboxUserId = claimed;
            _lookupDeadline = now + _checkTimeout;
        }

        private void FinishOwnerLookup(RemoteChatPlayers players)
        {
            KitResult answer = _ownerLookup.ReadOwner(out EntityId owner);
            _ownerLookup.Release();
            RemoteChatPlayer player = TakeLookupPlayer();
            if (player is null)
            {
                return;
            }

            if (answer.Failed)
            {
                player.FailXboxIdCheck();
                _log.Write(LogLevel.Warning, LookupFailedMessage, answer);
                return;
            }

            if (!owner.IsEmpty && owner == player.Entity)
            {
                player.ConfirmXboxId();
                RequireAnswer(player, players);
            }
            else
            {
                player.RejectXboxId();
                _log.Write(LogLevel.Warning, ClaimRejectedMessage);
            }
        }

        // A confirmed XUID that has an answer already uses it, also when the answer came for another chat control.
        private void RequireAnswer(RemoteChatPlayer player, RemoteChatPlayers players)
        {
            KitResult required = _answers.Require(player.ClaimedXboxUserId, players);
            if (required.Failed)
            {
                _log.Write(LogLevel.Warning, AnswersFullMessage, required);
            }
        }

        private void DropOwnerLookup()
        {
            _ownerLookup.Release();
            RemoteChatPlayer player = TakeLookupPlayer();
            if (player is null)
            {
                return;
            }

            player.FailXboxIdCheck();
            _log.Write(LogLevel.Warning, LookupTimedOutMessage);
        }

        // Gives the player of the lookup when the player still waits for it.
        // The player may have left, or claimed another XUID.
        private RemoteChatPlayer TakeLookupPlayer()
        {
            RemoteChatPlayer player = _lookupPlayer;
            _lookupPlayer = null;
            bool waiting = player.Generation == _lookupGeneration
                && player.XboxIdStatus == XboxIdStatus.Checking
                && player.ClaimedXboxUserId == _lookupXboxUserId;
            return waiting ? player : null;
        }

        private void UpdatePrivacyCheck(RemoteChatPlayers players, MonotonicTime now)
        {
            PrivacyCheckStatus status = _privacy.Status;
            if (status == PrivacyCheckStatus.Running)
            {
                // A dropped check has no batch. Its list replies still count when they arrive (ApplyNewLists),
                // unless CheckAgain forgot the lists while the check ran.
                if (_batchCount > 0 && now >= _batchDeadline)
                {
                    _privacy.Release();
                    FailBatch();
                    _log.Write(LogLevel.Warning, PrivacyTimedOutMessage);
                }

                return;
            }

            if (status == PrivacyCheckStatus.Finished)
            {
                FinishPrivacyCheck(players);
            }

            StartPrivacyCheck(players, now);
        }

        // An entry stays when its players leave, but the check asks only for the XUIDs of players who are here.
        private void StartPrivacyCheck(RemoteChatPlayers players, MonotonicTime now)
        {
            int count = 0;
            for (int index = 0; index < _answers.Capacity && count < _batchEntries.Length; index++)
            {
                if (!_answers.NeedsCheck(index) || !players.HasVerified(_answers.XboxUserIdAt(index)))
                {
                    continue;
                }

                _answers.BeginCheck(index);
                _batchEntries[count] = index;
                _batchGenerations[count] = _answers.GenerationAt(index);
                _batchXboxUserIds[count] = _answers.XboxUserIdAt(index);
                count++;
            }

            if (count == 0)
            {
                return;
            }

            _batchCount = count;
            _batchDeadline = now + _checkTimeout;
            KitResult started = _privacy.StartCheck(new ReadOnlySpan<XboxUserId>(_batchXboxUserIds, 0, count));
            if (started.Failed)
            {
                FailBatch();
                _log.Write(LogLevel.Warning, PrivacyStartFailedMessage, started);
            }
        }

        // An answer counts only with both lists known, so that a check without them runs again when the roster changes.
        private void FinishPrivacyCheck(RemoteChatPlayers players)
        {
            KitResult result = _privacy.CheckResult;
            bool answered = false;
            for (int index = 0; index < _batchCount; index++)
            {
                int entry = _batchEntries[index];
                if (!_answers.IsChecking(entry, _batchGenerations[index]))
                {
                    continue;
                }

                XboxUserId xboxUserId = _batchXboxUserIds[index];
                _privacy.ReadListMembership(
                    xboxUserId,
                    out XboxListMembership muteList,
                    out XboxListMembership avoidList);
                bool listsKnown = muteList != XboxListMembership.Unknown && avoidList != XboxListMembership.Unknown;
                if (listsKnown
                    && _privacy.TryReadPermissions(xboxUserId, out bool voicePermitted, out bool textPermitted))
                {
                    _answers.SetAnswer(entry, voicePermitted, textPermitted);
                    answered = true;
                }
                else
                {
                    _answers.FailCheck(entry);
                }
            }

            ClearBatch();
            _privacy.Release();
            if (answered)
            {
                players.RequestAllDecisions();
            }

            if (result.Failed)
            {
                _log.Write(LogLevel.Warning, PrivacyFailedMessage, result);
            }
        }

        // A list reply can arrive before, with or after the rest of its check, so the lists apply as soon
        // as they change. Every player decides again, so no player keeps chat that the newest lists forbid.
        private void ApplyNewLists(RemoteChatPlayers players)
        {
            int listsVersion = _privacy.ListsVersion;
            if (listsVersion == _seenListsVersion)
            {
                return;
            }

            _seenListsVersion = listsVersion;
            players.RequestAllDecisions();
        }

        private void FailBatch()
        {
            for (int index = 0; index < _batchCount; index++)
            {
                int entry = _batchEntries[index];
                if (_answers.IsChecking(entry, _batchGenerations[index]))
                {
                    _answers.FailCheck(entry);
                }
            }

            ClearBatch();
        }

        private void ClearBatch() => _batchCount = 0;
    }
}
