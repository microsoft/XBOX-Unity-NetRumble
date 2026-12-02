// The private start of a full Quick Match group: the owner switches the group lobby, and each guest follows.
// Ported from Godot NetRumble matchmaking_flow.gd and party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// The private start of a full Quick Match group, as this player takes part in it: the owner's
    /// switch of the group lobby to a private match, and each guest's following of it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A full group cannot search, because the queue refuses a ticket that is already at its largest
    /// size. So when all four are ready and consented, the owner starts a private match in the same
    /// lobby, with the same network and the same players, and with no ticket. The group freezes as
    /// it does for a search, so the attempt's <see cref="SearchAttempt"/> keeps the frozen group, the
    /// acknowledgements of the preparation, the start's one budget, the stop and the result. This
    /// part keeps what only a private start has.
    /// </para>
    /// <para>
    /// <b>The owner</b> switches the locked lobby in one checked update: private access, the kind of
    /// a private group, and the private control, with a new session ID and the four players. It
    /// reads the switch back. Each member then reads the same control from the lobby and
    /// acknowledges it, and only then does the owner commit the start. Once the owner asked for the
    /// switch, it cannot cancel, and a stop waits for the switch's answer.
    /// </para>
    /// <para>
    /// <b>A guest</b> follows the start on a budget of its own, taken when it learns of the start. It
    /// reads the control while the owner is proven the owner of the lobby, and it acknowledges the
    /// control once. It takes the owner's commit only for the session that it read. When its budget
    /// passes with nothing committed or restored, it asks the owner for its state, once, with a
    /// request that is within its deadline. A message of the owner that it dropped, because it could
    /// not prove the owner then, makes it ask as soon as it can prove the owner again, within its
    /// budget. A dropped answer is asked for again once, under a new number.
    /// </para>
    /// <para>
    /// The private start keeps the facts and answers questions about them. It changes no phase and
    /// calls no service: the state machine of the Quick Match does both.
    /// </para>
    /// </remarks>
    internal sealed class PrivateStart
    {
        private readonly HashSet<int> _commitAcks = new HashSet<int>();
        private readonly AdmittedGroup? _group;
        private readonly int _ownerPeerId;

        // A guest's: the request whose answer it dropped, and the request under which it asked again, or 0.
        // Each names its request, so a later request starts with neither.
        private int _missedAnswer;
        private int _askedAgain;

        private PrivateStart(AdmittedGroup? group, int ownerPeerId, Deadline guestEnds)
        {
            _group = group;
            _ownerPeerId = ownerPeerId;
            GuestEnds = guestEnds;
        }

        /// <summary>
        /// The owner's: the control that its switch publishes, once it asked for the switch; else null.
        /// </summary>
        public PrivateControl? Control { get; private set; }

        /// <summary>The owner's: true once it asked for the switch. From then on it cannot cancel.</summary>
        public bool IsSwitchAsked => Control is not null;

        /// <summary>A guest's: when its own budget for the owner's private start ends.</summary>
        public Deadline GuestEnds { get; }

        /// <summary>A guest's: the session of the control that it read and acknowledged, or null.</summary>
        public GroupSessionId? ReadSession { get; private set; }

        /// <summary>A guest's: the number of its open question to the owner about the start, or 0.</summary>
        public int Question { get; private set; }

        /// <summary>
        /// A guest's: true once it asked the owner because its budget passed. It asks for that reason once.
        /// </summary>
        public bool AskedAtEnd { get; private set; }

        /// <summary>
        /// A guest's: true when it dropped a message of the owner,
        /// so it asks the owner once it can prove the owner again.
        /// </summary>
        public bool IsCatchUpWanted { get; private set; }

        private AdmittedGroup OwnersGroup
            => _group ?? throw new InvalidOperationException("Only the owner holds the group of a private start.");

        /// <summary>The owner's start for <paramref name="group"/>, which it froze for the start.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="group"/> is null.</exception>
        public static PrivateStart Prepare(AdmittedGroup group, int ownerPeerId)
            => new PrivateStart(group ?? throw new ArgumentNullException(nameof(group)), ownerPeerId, default);

        /// <summary>A guest's start: it follows the owner's private start until <paramref name="guestEnds"/>.</summary>
        public static PrivateStart Follow(Deadline guestEnds) => new PrivateStart(null, 0, guestEnds);

        // --- The owner ---------------------------------------------------------

        /// <summary>The owner asks for the switch, with a new session ID for its four players.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="tuning"/> is null.</exception>
        /// <exception cref="InvalidOperationException">A guest has no switch,
        /// or the switch was asked for already.</exception>
        public void BeginSwitch(GroupSessionId sessionId, MatchmakingTuning tuning)
        {
            if (IsSwitchAsked)
            {
                throw new InvalidOperationException("A private start asks for its switch once.");
            }

            Control = PrivateControl.Starting(sessionId, OwnersGroup.Players, tuning);
        }

        /// <summary>The one checked update of the switch.</summary>
        /// <exception cref="InvalidOperationException">The switch was not asked for.</exception>
        public LobbyChange SwitchChange() => LobbyControls.PrivateSwitch(AskedControl);

        /// <summary>
        /// True when the group lobby shows the switch as the owner asked for it: private access, the
        /// lock, the kind of a private group, this start's control, and the private envelope of
        /// <paramref name="attempt"/>, unchanged.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/>
        /// or <paramref name="tuning"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The switch was not asked for.</exception>
        public bool IsSwitchShown(LobbyView lobby, int attempt, MatchmakingTuning tuning)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            var setup = lobby.Setup;
            return setup.Access == LobbyAccess.Private
                && lobby.IsLocked
                && setup.TryGetSearchProperty(LobbySearch.LobbyKindKey, out var kind)
                && string.Equals(
                    kind,
                    LobbySearch.KindProperty(MatchmakingLobbyKind.PrivateGroup).Value,
                    StringComparison.Ordinal)
                && PrivateControl.TryRead(setup, tuning, out var shown)
                && shown.SameAs(AskedControl)
                && setup.TryGetProperty(LobbyControls.SearchKey, out var text)
                && SearchEnvelope.TryDecode(text, out var envelope)
                && envelope.Attempt == attempt
                && envelope.Phase == EnvelopePhase.Private;
        }

        /// <summary>
        /// A player of the group read the switch and acknowledged it. A peer outside the group changes nothing.
        /// </summary>
        public void NoteCommitAck(int peerId)
        {
            if (_group is not null && _group.ContainsPeer(peerId))
            {
                _commitAcks.Add(peerId);
            }
        }

        /// <summary>
        /// The owner's: the group that it froze for the start,
        /// each player on its peer. The first match starts with exactly them.
        /// </summary>
        /// <exception cref="InvalidOperationException">A guest holds no group.</exception>
        public AdmittedGroup FrozenGroup => OwnersGroup;

        /// <summary>True when each player of the group but the owner acknowledged the switch.</summary>
        public bool IsCommitAcknowledged() => OwnersGroup.AreOthersIn(_ownerPeerId, _commitAcks);

        private PrivateControl AskedControl
            => Control ?? throw new InvalidOperationException("The switch was not asked for.");

        // --- A guest -----------------------------------------------------------

        /// <summary>
        /// The guest read the owner's control, which names it and its whole group, and it acknowledged the control.
        /// </summary>
        public void NoteControlRead(GroupSessionId sessionId) => ReadSession = sessionId;

        /// <summary>
        /// The guest asked the owner about the start, with request
        /// <paramref name="requestId"/>. That also answers a wish to catch up.
        /// </summary>
        public void NoteQuestion(int requestId)
        {
            Question = requestId;
            IsCatchUpWanted = false;
        }

        /// <summary>The guest's budget passed, and it asks the owner.</summary>
        public void NoteAskedAtEnd() => AskedAtEnd = true;

        /// <summary>
        /// The guest dropped a message of the owner, because it could not prove the owner. It asks
        /// once it can. <paramref name="answeredRequest"/> is the open request that the message
        /// answered, or 0.
        /// </summary>
        public void NoteMissed(int answeredRequest)
        {
            IsCatchUpWanted = true;
            if (answeredRequest > 0)
            {
                _missedAnswer = answeredRequest;
            }
        }

        /// <summary>
        /// True when the guest dropped the answer to <paramref name="openRequest"/>, which is not a
        /// request that it asked again. So each request is asked again once at most.
        /// </summary>
        public bool IsAskAgainDue(int openRequest)
            => openRequest > 0 && openRequest == _missedAnswer && openRequest != _askedAgain;

        /// <summary>
        /// The guest asked again, under <paramref name="newRequest"/>, for the answer to
        /// <paramref name="droppedRequest"/> that it dropped. The new request is the question when
        /// the dropped one was.
        /// </summary>
        public void NoteAskedAgain(int droppedRequest, int newRequest)
        {
            if (Question == droppedRequest)
            {
                Question = newRequest;
            }

            _askedAgain = newRequest;
            IsCatchUpWanted = false;
        }

        /// <summary>The owner answered the guest's open request. Nothing more is owed to the guest for it.</summary>
        public void NoteAnswered()
        {
            Question = 0;
            IsCatchUpWanted = false;
        }
    }
}
