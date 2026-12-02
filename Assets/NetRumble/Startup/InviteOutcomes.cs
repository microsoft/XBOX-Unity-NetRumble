// The outcome lines of invitations: registrations, pending invitations, requests to join, joins and friend reads.
#nullable enable

using System;
using NetRumble.Adapters.Xbox;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Social;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the results and events of invitations into outcome lines,
    /// through <see cref="OutcomeLog"/>. Each method writes the line of one result or event.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A request to join gets one line when it arrives, one line for each new wait, and one line for its end,
    /// except a request whose join starts: the join's lines follow it. A pending invitation gets
    /// one line when its question opens, one line for the answer or the close of that question,
    /// and one line for its accept. A look-up of a player gets one line when it begins and one when it ends,
    /// so a log reader can count the look-ups that began and that ended. A join of an invitation gets one line
    /// when it begins and exactly one line for its end. A read of the friends for the list of friends to join,
    /// and the platform's window of game invitations, each get one line when they begin and one when they end.
    /// </para>
    /// <para>
    /// A line never holds a connection string, an address, an Xbox user ID, a gamertag or a group ID.
    /// It says which shape a request had (<c>target=connection-string</c> or <c>target=player</c>) as a word only.
    /// </para>
    /// </remarks>
    internal static class InviteOutcomes
    {
        private const string StartupArea = "startup";
        private const string InviteArea = "invite";
        private const string FriendsArea = "friends";
        internal const string WindowArea = "invite-window";
        private const string RequestStep = "request";
        private const string LookUpStep = "lookup";
        private const string JoinStep = "join";

        /// <summary>
        /// The registrations for the requests to join, before the first screen: the events that carry them, and why the
        /// activation event did not hold when the deprecated events took its place.
        /// </summary>
        public static void RegistrationsStarted(JoinRequestsStart start)
            => OutcomeLog.Write(
                StartupArea,
                "invitations",
                start.Result.Succeeded ? "worked" : "failed",
                RegistrationFacts(start));

        /// <summary>
        /// An address asked for no join that the game can make:
        /// the kind of its event and its problem, never a part of it.
        /// </summary>
        public static void AddressRefused(JoinRequestKind kind, JoinAddressProblem problem)
            => OutcomeLog.Write(
                InviteArea,
                "address",
                "refused",
                KindFact(kind),
                OutcomeFact.Word("problem", OutcomeLog.WordOf(problem.ToString())));

        /// <summary>
        /// A request to join arrived: its kind, and whether it carries a connection string or names a player.
        /// </summary>
        public static void RequestReceived(JoinRequest request)
            => OutcomeLog.Write(
                InviteArea,
                RequestStep,
                "received",
                KindFact(request.Kind),
                OutcomeFact.Word("target", request.NamesFriend ? "player" : "connection-string"));

        /// <summary>
        /// The kept request waits for something new: the sign-in, the saves,
        /// a screen, a join, the end of the play, the cleanup or a look-up.
        /// </summary>
        public static void RequestKept(InvitationWait wait)
            => OutcomeLog.Write(InviteArea, RequestStep, "kept", WaitFact(wait));

        /// <summary>
        /// The end of a kept request, with the time since its arrival.
        /// A request whose join starts writes nothing here: the join's own lines follow.
        /// </summary>
        public static void RequestEnded(InvitationOutcome outcome)
        {
            var waited = OutcomeFact.Milliseconds(outcome.Waited);

            switch (outcome.End)
            {
                case InvitationEnd.JoinStarts:
                    return;
                case InvitationEnd.Expired:
                    OutcomeLog.Write(InviteArea, RequestStep, "expired", WaitFact(outcome.LastWait), waited);
                    return;
                case InvitationEnd.RestartRequired:
                    OutcomeLog.Write(
                        InviteArea,
                        RequestStep,
                        "answered",
                        OutcomeFact.Name("readiness", nameof(CleanupReadiness.RestartRequired)),
                        waited);
                    return;
                case InvitationEnd.AlreadyInLobby:
                    OutcomeLog.Write(
                        InviteArea,
                        RequestStep,
                        "acknowledged",
                        OutcomeFact.Word("reason", "same-lobby"),
                        waited);
                    return;
                case InvitationEnd.Dropped:
                    OutcomeLog.Write(
                        InviteArea,
                        RequestStep,
                        "dropped",
                        OutcomeFact.Word("reason", OutcomeLog.WordOf(outcome.DropReason.ToString())),
                        waited);
                    return;
                default:
                    // Replaced, Canceled and NoMatch: the end alone says it.
                    OutcomeLog.Write(InviteArea, RequestStep, OutcomeLog.WordOf(outcome.End.ToString()), waited);
                    return;
            }
        }

        /// <summary>A look-up of the player that a request names began.</summary>
        public static void LookUpBegun() => OutcomeLog.Write(InviteArea, LookUpStep, "begun");

        /// <summary>A look-up answered: whether it found a match, the status of the read, and its time.</summary>
        public static void LookUpEnded(in ActivityLookupResult result, TimeSpan elapsed)
            => OutcomeLog.Write(
                InviteArea,
                LookUpStep,
                "ended",
                OutcomeFact.Word("found", result.Found ? "yes" : "no"),
                OutcomeFact.Status(result.Outcome.Status),
                OutcomeFact.Milliseconds(elapsed));

        /// <summary>
        /// The start-up stopped a look-up before its answer, which it then ignores.
        /// The line ends the look-up for the counts.
        /// </summary>
        public static void LookUpStopped(LookUpStop stop, TimeSpan elapsed)
            => OutcomeLog.Write(
                InviteArea,
                LookUpStep,
                "ended",
                OutcomeFact.Word("found", "no"),
                OutcomeFact.Status(PlatformStatus.Canceled),
                OutcomeFact.Milliseconds(elapsed),
                OutcomeFact.Word("stop", OutcomeLog.WordOf(stop.ToString())));

        /// <summary>
        /// The current play ended for an invitation, with no message:
        /// Practice, a session of Host Match or Join Match, or a Quick Match.
        /// </summary>
        public static void PlayEnded(PlayKind kind)
            => OutcomeLog.Write(
                InviteArea,
                "play",
                "ended",
                OutcomeFact.Word("kind", OutcomeLog.WordOf(kind.ToString())));

        /// <summary>The join of an invitation began with the online entry.</summary>
        public static void JoinBegun() => OutcomeLog.Write(InviteArea, JoinStep, "begun");

        /// <summary>
        /// The join of an invitation could not start, because another online entry ran. The request has gone.
        /// </summary>
        public static void JoinNotStarted()
            => OutcomeLog.Write(InviteArea, JoinStep, "not-started", OutcomeFact.Word("reason", "entry-runs"));

        /// <summary>The one end of a join of an invitation, with the facts of that end and its time.</summary>
        public static void JoinEnded(InviteJoinResult result)
        {
            var (outcome, facts) = JoinEndFacts(result, OutcomeFact.Milliseconds(result.Elapsed));
            OutcomeLog.Write(InviteArea, JoinStep, outcome, facts);
        }

        /// <summary>A read of the friends' activities began, for the list of friends to join.</summary>
        public static void FriendsReadBegun() => OutcomeLog.Write(FriendsArea, "read", "begun");

        /// <summary>
        /// A read of the friends' activities ended:
        /// how many of its matches the player can join now, and its status. Never a name.
        /// </summary>
        public static void FriendsReadEnded(PlatformResult result, int joinable)
            => OutcomeLog.Write(
                FriendsArea,
                "read",
                "ended",
                OutcomeFact.Count("joinable", joinable),
                OutcomeFact.Status(result.Status));

        /// <summary>
        /// The list of friends to join opened, or Refresh was chosen, within the wait of its reads,
        /// so it showed the answer of its last read again with no read:
        /// how many of that read's matches the player can join, and its status. Never a name.
        /// </summary>
        public static void FriendsAnswerKept(PlatformResult result, int joinable)
            => OutcomeLog.Write(
                FriendsArea,
                "read",
                "kept",
                OutcomeFact.Count("joinable", joinable),
                OutcomeFact.Status(result.Status));

        /// <summary>The lobby opened the platform's window of game invitations.</summary>
        public static void InviteWindowBegun() => OutcomeLog.Write(WindowArea, "show", "begun");

        /// <summary>
        /// The platform's window of game invitations closed, or could not open, with its status:
        /// <c>Canceled</c> when the player closed it without an invitation.
        /// </summary>
        public static void InviteWindowEnded(PlatformResult result)
            => OutcomeLog.Write(WindowArea, "show", "ended", OutcomeFact.Status(result.Status));

        /// <summary>
        /// The adapter accepted a pending invitation, or the accept failed, with the time of the call. The platform
        /// gives an accepted one again as an accepted invitation, whose own lines follow. Never a part of its address.
        /// </summary>
        public static void PendingAcceptEnded(XboxCallEnd end)
            => XboxCallOutcome.Write(InviteArea, "pending-accept", end);

        /// <summary>The question about a pending invitation opened, because a play runs.</summary>
        public static void PendingAsked() => OutcomeLog.Write(InviteArea, "pending", "asked");

        /// <summary>
        /// The player answered the question about a pending invitation:
        /// <c>join</c> accepts it, <c>stay</c> declines it.
        /// </summary>
        public static void PendingAnswered(PendingAnswer answer)
            => OutcomeLog.Write(
                InviteArea,
                "pending",
                "answered",
                OutcomeFact.Word("answer", OutcomeLog.WordOf(answer.ToString())));

        /// <summary>
        /// The question about a pending invitation closed with no answer, and the invitation is declined: why.
        /// </summary>
        public static void PendingQuestionClosed(PendingQuestionClose reason)
            => OutcomeLog.Write(
                InviteArea,
                "pending",
                "closed",
                OutcomeFact.Word("reason", OutcomeLog.WordOf(reason.ToString())));

#pragma warning disable CS8524 // A value outside the enumeration is not an end. A missing end still shows as CS8509.
        // A hand-over says who took the player; a refusal its reason;
        // a failure its end and its status or connection; an entry that refused its own end.
        private static (string Outcome, OutcomeFact[] Facts) JoinEndFacts(
            InviteJoinResult result,
            OutcomeFact elapsed) => result.End switch
        {
            InviteJoinEnd.HandedOver => ("handed-over", new[] { OutcomeFact.Word(
                "to",
                OutcomeLog.WordOf(result.Receiver.ToString())), elapsed }),
            InviteJoinEnd.EntryRefused => ("entry-refused", new[] { OutcomeFact.Name(
                "end",
                result.Entry.End.ToString()) }),
            InviteJoinEnd.Refused => Refused(result.Destination.Refusal.ToString(), elapsed),
            InviteJoinEnd.QuickMatchRefused => Refused(result.QuickMatchRefusal.ToString(), elapsed),
            InviteJoinEnd.AdmissionRefused => Refused(result.Refusal.Reason.ToString(), elapsed),
            InviteJoinEnd.ReceiverBusy => Refused(result.End.ToString(), elapsed),
            InviteJoinEnd.LobbyJoinFailed => Failed(
                result,
                elapsed,
                OutcomeFact.Status(result.Status),
                OutcomeFact.Name("join-failure", result.JoinFailure.ToString())),
            InviteJoinEnd.ServiceFailed => Failed(result, elapsed, OutcomeFact.Status(result.Status)),
            InviteJoinEnd.TimedOut => Failed(result, elapsed, OutcomeFact.Status(PlatformStatus.TimedOut)),
            InviteJoinEnd.NetworkLost => Failed(
                result,
                elapsed,
                OutcomeFact.Name("connection", result.Connection.Reason.ToString())),
            InviteJoinEnd.Offline => Failed(
                result,
                elapsed,
                OutcomeFact.Name("connectivity", result.Connectivity.ToString())),
            InviteJoinEnd.HostLeft => Failed(result, elapsed),
            InviteJoinEnd.Canceled => ("canceled", new[] { elapsed }),
            InviteJoinEnd.Retired => ("retired", Array.Empty<OutcomeFact>()),
        };
#pragma warning restore CS8524

        private static (string Outcome, OutcomeFact[] Facts) Refused(string refusal, OutcomeFact elapsed)
            => ("refused", new[] { OutcomeFact.Name("refusal", refusal), elapsed });

        private static (string Outcome, OutcomeFact[] Facts) Failed(
            InviteJoinResult result,
            OutcomeFact elapsed,
            params OutcomeFact[] detail)
        {
            var facts = new OutcomeFact[detail.Length + 2];
            facts[0] = OutcomeFact.Name("end", result.End.ToString());
            detail.CopyTo(facts, 1);
            facts[facts.Length - 1] = elapsed;
            return ("failed", facts);
        }

        private static OutcomeFact KindFact(JoinRequestKind kind)
            => OutcomeFact.Word("kind", OutcomeLog.WordOf(kind.ToString()));

        private static OutcomeFact WaitFact(InvitationWait wait)
            => OutcomeFact.Word("reason", OutcomeLog.WordOf(wait.ToString()));

        // The status of a start that failed, the events that carry the requests, and, when the deprecated events took
        // the place of the activation event, the status of that event's registration with the HRESULT of a refusal.
        private static OutcomeFact[] RegistrationFacts(JoinRequestsStart start)
        {
            var facts = new OutcomeFact[4];
            var count = 0;

            if (start.Result.Failed)
            {
                facts[count++] = OutcomeFact.Status(start.Result.Status);
            }

            if (start.Events != default)
            {
                facts[count++] = OutcomeFact.Word("events", OutcomeLog.WordOf(start.Events.ToString()));
            }

            if (start.Events == JoinRequestEvents.InvitationAndProtocol)
            {
                facts[count++] = OutcomeFact.Name("activation", start.Activation.Status.ToString());

                if (start.ActivationCode != 0)
                {
                    facts[count++] = OutcomeFact.Code(start.ActivationCode);
                }
            }

            Array.Resize(ref facts, count);
            return facts;
        }
    }
}
