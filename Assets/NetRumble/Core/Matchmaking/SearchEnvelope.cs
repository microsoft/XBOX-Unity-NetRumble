// The search envelope: what the owner of a Quick Match group publishes in the group lobby about the current attempt.
// Ported from Godot NetRumble party_service.gd and matchmaking_flow.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using NetRumble.Core.Net;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>Where the group's current attempt is, as its search envelope says.</summary>
    /// <remarks>Zero is not a phase, so an unset value never reads as one.</remarks>
    public enum EnvelopePhase : byte
    {
        /// <summary>The group gathers. After a stop, the envelope also says why the attempt stopped.</summary>
        Gathering = 1,

        /// <summary>The owner freezes the group for a search.</summary>
        Freezing = 2,

        /// <summary>The ticket searches. The envelope names the ticket, so that the members can join it.</summary>
        Searching = 3,

        /// <summary>The owner stops the search.</summary>
        Cancelling = 4,

        /// <summary>The search found a match.</summary>
        Matched = 5,

        /// <summary>The group of four starts a private match in its lobby.</summary>
        Private = 6,
    }

    /// <summary>
    /// The search envelope: what the owner of a Quick Match group publishes in the group lobby, in
    /// the lobby property <see cref="LobbyControls.SearchKey"/>, about the current attempt.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A member that joins, or that missed a group message, reads the envelope. It tells the
    /// attempt, its phase, the frozen group, the ticket to join, and why the last attempt stopped.
    /// The attempt number tells an envelope of an earlier attempt apart from the current one.
    /// </para>
    /// <para>
    /// The envelope carries the reason of a stop as a code, never as words. Each game words the code
    /// from its own string table. The text has the form of <see cref="CanonicalText"/>.
    /// </para>
    /// <para>
    /// The envelope names players and a ticket. Never write its text to a log: <see cref="ToString"/>
    /// shows only the attempt, the phase, the size of the group and the reason.
    /// </para>
    /// </remarks>
    public sealed class SearchEnvelope
    {
        /// <summary>The version of the envelope's form. A reader refuses any other version.</summary>
        public const int Schema = 1;

        private readonly PlayerKey[] _group;

        private SearchEnvelope(
            int attempt,
            EnvelopePhase phase,
            PlayerKey[] group,
            string ticketId,
            GroupFlowReason reason)
        {
            Attempt = attempt;
            Phase = phase;
            _group = group;
            TicketId = ticketId;
            Reason = reason;
        }

        /// <summary>The owner's attempt number, 1 or more.</summary>
        public int Attempt { get; }

        /// <summary>Where the attempt is.</summary>
        public EnvelopePhase Phase { get; }

        /// <summary>
        /// The group that the owner froze for the attempt, in the order of
        /// <see cref="PlayerKey.CompareTo"/>. Empty before the first freeze.
        /// </summary>
        public ReadOnlySpan<PlayerKey> Group => _group;

        /// <summary>
        /// The ticket's ID in the matchmaking service, which the members join. Empty unless the phase
        /// is <see cref="EnvelopePhase.Searching"/> and the ticket has its ID. Never write it to a log.
        /// </summary>
        public string TicketId { get; }

        /// <summary>
        /// Why the last attempt stopped. <see cref="GroupFlowReason.None"/> unless the phase is
        /// <see cref="EnvelopePhase.Gathering"/> after a stop.
        /// </summary>
        public GroupFlowReason Reason { get; }

        /// <summary>An envelope with no ticket and no reason, for any phase.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt is below 1,
        /// or the phase is not a phase.</exception>
        /// <exception cref="ArgumentException">
        /// An entry of the group is not a player, a player appears twice, or the group holds more
        /// players than a match can have.
        /// </exception>
        public static SearchEnvelope For(int attempt, EnvelopePhase phase, IReadOnlyList<PlayerKey> group)
            => new SearchEnvelope(
                RequireAttempt(attempt),
                RequirePhase(phase),
                SortedGroup(group),
                string.Empty,
                GroupFlowReason.None);

        /// <summary>The envelope of a search, with the ticket that the members join.</summary>
        /// <param name="ticketId">
        /// The ticket's ID. It must be a token (<see cref="LobbyProperty.IsToken"/>): the matchmaking
        /// service's ticket IDs are GUIDs, which are tokens.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">The attempt is below 1.</exception>
        /// <exception cref="ArgumentException">The ticket ID is not a token,
        /// or the group is not valid (see <see cref="For"/>).</exception>
        public static SearchEnvelope Searching(int attempt, IReadOnlyList<PlayerKey> group, string ticketId)
        {
            if (!LobbyProperty.IsToken(ticketId))
            {
                throw new ArgumentException("The ticket ID of an envelope is a token.", nameof(ticketId));
            }

            return new SearchEnvelope(
                RequireAttempt(attempt),
                EnvelopePhase.Searching,
                SortedGroup(group),
                ticketId,
                GroupFlowReason.None);
        }

        /// <summary>The envelope of a group that gathers again after its attempt stopped, with the reason.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt is below 1,
        /// or the reason is not a reason.</exception>
        /// <exception cref="ArgumentException">The group is not valid (see <see cref="For"/>).</exception>
        public static SearchEnvelope Stopped(int attempt, IReadOnlyList<PlayerKey> group, GroupFlowReason reason)
        {
            if (!StopReasons.IsStopReason(reason))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reason),
                    reason,
                    "A stopped attempt names why it stopped.");
            }

            return new SearchEnvelope(
                RequireAttempt(attempt),
                EnvelopePhase.Gathering,
                SortedGroup(group),
                string.Empty,
                reason);
        }

        /// <summary>Reads an envelope from the text of the lobby property. False for any other text.</summary>
        public static bool TryDecode(string? text, [NotNullWhen(true)] out SearchEnvelope? envelope)
        {
            envelope = null;
            if (text is null)
            {
                return false;
            }

            var index = 0;
            if (!CanonicalText.Expect(text, ref index, "{\"epoch\":")
                || !CanonicalText.TryReadCount(text, ref index, out var attempt)
                || attempt < 1
                || !CanonicalText.Expect(text, ref index, ",\"group\":")
                || !CanonicalText.TryReadPlayerKeys(text, ref index, NetProtocol.MaxPlayers, out var group)
                || !CanonicalText.Expect(text, ref index, ",\"phase\":")
                || !CanonicalText.TryReadToken(text, ref index, out var phaseName)
                || !TryParsePhase(phaseName, out var phase))
            {
                return false;
            }

            var reason = GroupFlowReason.None;
            if (CanonicalText.Expect(text, ref index, ",\"reason_code\":")
                && (phase != EnvelopePhase.Gathering
                    || !CanonicalText.TryReadToken(text, ref index, out var code)
                    || !TryParseReason(code, out reason)))
            {
                return false;
            }

            if (!CanonicalText.Expect(text, ref index, ",\"schema\":")
                || !CanonicalText.TryReadCount(text, ref index, out var schema)
                || schema != Schema)
            {
                return false;
            }

            var ticketId = string.Empty;
            if (CanonicalText.Expect(text, ref index, ",\"ticket_id\":")
                && (phase != EnvelopePhase.Searching || !CanonicalText.TryReadToken(text, ref index, out ticketId)))
            {
                return false;
            }

            if (!CanonicalText.Expect(text, ref index, "}") || index != text.Length)
            {
                return false;
            }

            envelope = new SearchEnvelope(attempt, phase, group, ticketId, reason);
            return true;
        }

        /// <summary>The text of the lobby property.</summary>
        public string Encode()
        {
            var text = new StringBuilder(96 + (_group.Length * 48));
            text.Append("{\"epoch\":").Append(CanonicalText.Count(Attempt));
            text.Append(",\"group\":");
            CanonicalText.AppendPlayerKeys(text, _group);
            text.Append(",\"phase\":");
            CanonicalText.AppendToken(text, PhaseName(Phase));
            if (Reason != GroupFlowReason.None)
            {
                text.Append(",\"reason_code\":");
                CanonicalText.AppendToken(text, ReasonCode(Reason));
            }

            text.Append(",\"schema\":").Append(CanonicalText.Count(Schema));
            if (TicketId.Length > 0)
            {
                text.Append(",\"ticket_id\":");
                CanonicalText.AppendToken(text, TicketId);
            }

            text.Append('}');
            return text.ToString();
        }

        /// <summary>
        /// The envelope for a log line: the attempt, the phase,
        /// the size of the group and the reason. No key and no ticket ID.
        /// </summary>
        public override string ToString()
        {
            var text = "attempt " + Attempt.ToString(CultureInfo.InvariantCulture) + ", " + Phase
                + ", group of " + _group.Length.ToString(CultureInfo.InvariantCulture);
            return Reason == GroupFlowReason.None ? text : text + ", " + Reason;
        }

        private static int RequireAttempt(int attempt)
        {
            if (attempt < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(attempt), attempt, "An attempt number is 1 or more.");
            }

            return attempt;
        }

        private static EnvelopePhase RequirePhase(EnvelopePhase phase)
        {
            if (phase < EnvelopePhase.Gathering || phase > EnvelopePhase.Private)
            {
                throw new ArgumentOutOfRangeException(nameof(phase), phase, "An envelope has one of six phases.");
            }

            return phase;
        }

        private static PlayerKey[] SortedGroup(IReadOnlyList<PlayerKey> group)
            => CanonicalText.SortedKeys(group, NetProtocol.MaxPlayers, nameof(group));

#pragma warning disable CS8524 // A value outside the enumeration has no name. A missing name still shows as CS8509.
        private static string PhaseName(EnvelopePhase phase) => phase switch
        {
            EnvelopePhase.Gathering => "gathering",
            EnvelopePhase.Freezing => "freezing",
            EnvelopePhase.Searching => "searching",
            EnvelopePhase.Cancelling => "cancelling",
            EnvelopePhase.Matched => "matched",
            EnvelopePhase.Private => "private",
        };

        // Godot's code of each reason. GroupFlowReason.None has no code:
        // an envelope without a reason leaves the code out.
        private static string ReasonCode(GroupFlowReason reason) => reason switch
        {
            GroupFlowReason.None => throw new ArgumentOutOfRangeException(
                nameof(reason),
                reason,
                "No reason has no code."),
            GroupFlowReason.SearchCancelled => "search_cancelled",
            GroupFlowReason.GroupChanged => "group_changed",
            GroupFlowReason.FreezeFailed => "freeze_failed",
            GroupFlowReason.MemberLeft => "member_left",
            GroupFlowReason.GuestJoinFailed => "guest_join_failed",
            GroupFlowReason.NoMatch => "no_match",
            GroupFlowReason.SearchFailed => "search_failed",
            GroupFlowReason.PrivateGroupChanged => "private_group_changed",
            GroupFlowReason.PrivateStartFailed => "private_start_failed",
            GroupFlowReason.PrivateStartCancelled => "private_start_cancelled",
        };
#pragma warning restore CS8524

        private static bool TryParsePhase(string name, out EnvelopePhase phase)
        {
            for (var candidate = EnvelopePhase.Gathering; candidate <= EnvelopePhase.Private; candidate++)
            {
                if (string.Equals(PhaseName(candidate), name, StringComparison.Ordinal))
                {
                    phase = candidate;
                    return true;
                }
            }

            phase = default;
            return false;
        }

        private static bool TryParseReason(string code, out GroupFlowReason reason)
        {
            for (var candidate = GroupFlowReason.SearchCancelled; StopReasons.IsStopReason(candidate); candidate++)
            {
                if (string.Equals(ReasonCode(candidate), code, StringComparison.Ordinal))
                {
                    reason = candidate;
                    return true;
                }
            }

            reason = GroupFlowReason.None;
            return false;
        }
    }
}
