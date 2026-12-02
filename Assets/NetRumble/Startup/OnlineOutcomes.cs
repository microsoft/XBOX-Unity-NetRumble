// The outcome lines of online play: Host Match and Join Match, the session, chat, cleanup, gamertags and the exit.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Screens.Online;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the results and events of online play into outcome lines,
    /// through <see cref="OutcomeLog"/>. Each method writes the line of one result or event.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each line names its end, its step or its status with the name of the value in the code, as the outcome and in an
    /// <c>end=</c> fact, so a log reader can tell every end from the others, for example <c>LobbyUnconfirmed</c> or
    /// <c>HostLeft</c>.
    /// </para>
    /// <para>
    /// A line never holds a join code, the version or the build of another player, an ID,
    /// a gamertag, a player's text, or the raw detail of a result. The results of the flows keep
    /// such values only for the screens, and these methods read only the names of their values,
    /// their codes and counts.
    /// </para>
    /// </remarks>
    internal static class OnlineOutcomes
    {
        private const string StartupArea = "startup";
        internal const string OnlineArea = "online";
        internal const string ChatArea = "chat";
        private const string ProfilesArea = "profiles";
        private const string ExitArea = "online-exit";
        private const string ShutdownArea = "shutdown";

        private const string Worked = "worked";
        private const string Failed = "failed";

        /// <summary>The start of the multiplayer side of the PlayFab adapter.</summary>
        public static void MultiplayerStarted(PlayFabMultiplayerStart start)
        {
            if (start.Result.Succeeded)
            {
                OutcomeLog.Write(StartupArea, "multiplayer", Worked);
                return;
            }

            if (start.KitError is { } kitError)
            {
                OutcomeLog.Write(
                    StartupArea,
                    "multiplayer",
                    Failed,
                    OutcomeFact.Status(start.Result.Status),
                    OutcomeFact.Name("kit", kitError),
                    OutcomeFact.Code(start.Code));
                return;
            }

            OutcomeLog.Write(StartupArea, "multiplayer", Failed, OutcomeFact.Status(start.Result.Status));
        }

        /// <summary>The start of XBOX services with the title's SCID.</summary>
        public static void XboxServicesStarted(PlatformResult result)
            => WriteResult(StartupArea, "xbox-services", result);

        /// <summary>
        /// The cleanup of XBOX services at the end, after the PlayFab adapter's shutdown.
        /// A cleanup that worked gives its time, from its start to its answer;
        /// a cleanup that failed gives the HRESULT that decided it; a cleanup that the game skipped has none.
        /// </summary>
        public static void XboxServicesCleanedUp(PlatformResult result, int code, TimeSpan duration)
        {
            if (result.Succeeded)
            {
                OutcomeLog.Write(ShutdownArea, "xbox-services", Worked, OutcomeFact.Milliseconds(duration));
                return;
            }

            if (code == 0)
            {
                WriteResult(ShutdownArea, "xbox-services", result);
                return;
            }

            OutcomeLog.Write(
                ShutdownArea,
                "xbox-services",
                Failed,
                OutcomeFact.Status(result.Status),
                OutcomeFact.Code(code));
        }

        /// <summary>
        /// The player's choice of Host Match or Join Match started no attempt: online play does not run in this session
        /// (<c>no-online-play</c>), or an attempt or another entry runs (<c>attempt-runs</c>). No entry line follows.
        /// </summary>
        public static void AttemptNotStarted(OpeningKind flow, OnlineAttemptRefusal refusal)
            => AttemptNotStarted(
                FlowWord(flow),
                refusal == OnlineAttemptRefusal.NoOnlinePlay ? "no-online-play" : "attempt-runs");

        /// <summary>
        /// The player's choice of an online flow started no attempt, for the reason <paramref name="reason"/>.
        /// No entry line follows. <paramref name="flow"/> is the word of the flow, such as <c>quick-match</c>.
        /// </summary>
        public static void AttemptNotStarted(string flow, string reason)
            => OutcomeLog.Write(
                OnlineArea,
                "attempt",
                "not-started",
                OutcomeFact.Word("flow", flow),
                OutcomeFact.Word("reason", reason));

        /// <summary>
        /// The end of an online entry, with the flow that it opens: the device's connection, each privilege that
        /// the entry checked with its window, and the readiness of the shared cleanup when the entry checked it.
        /// An entry that ended without the player's sign-in to the online service adds the status of that sign-in last.
        /// </summary>
        public static void EntryEnded(OpeningKind flow, OnlineEntryResult result) => EntryEnded(FlowWord(flow), result);

        /// <summary>
        /// The end of an online entry, as <see cref="EntryEnded(OpeningKind, OnlineEntryResult)"/> writes it,
        /// for the flow whose word is <paramref name="flow"/>, such as <c>quick-match</c>.
        /// </summary>
        public static void EntryEnded(string flow, OnlineEntryResult result)
        {
            var facts = new List<OutcomeFact>(10)
            {
                OutcomeFact.Word("flow", flow),
                OutcomeFact.Name("end", result.End.ToString()),
                OutcomeFact.Name("connectivity", result.Connectivity.ToString()),
            };

            AddPrivilege(facts, "multiplayer", result.Multiplayer);
            AddPrivilege(facts, "communications", result.Communications);

            if (result.Cleanup != default)
            {
                facts.Add(OutcomeFact.Name("cleanup", result.Cleanup.ToString()));
            }

            if (result.End == OnlineEntryEnd.NoOnlineSignIn)
            {
                facts.Add(OutcomeFact.Name("online-sign-in", result.OnlineSignInFailure.ToString()));
            }

            OutcomeLog.Write(OnlineArea, "entry", OutcomeLog.WordOf(result.End.ToString()), facts.ToArray());
        }

        /// <summary>
        /// The end of an opening of Host Match or Join Match. A success says that the session runs. A failure
        /// gives the facts of its end only: never the code, and never the version or the build of the other side.
        /// </summary>
        public static void OpeningEnded(OpeningResult result)
        {
            var facts = new List<OutcomeFact>(4)
            {
                OutcomeFact.Word("kind", result.Kind == OpeningKind.Host ? "host" : "join"),
                OutcomeFact.Name("end", result.End.ToString()),
            };

            switch (result.End)
            {
                case OpeningEnd.ServiceFailed:
                    facts.Add(OutcomeFact.Status(result.Status));
                    break;
                case OpeningEnd.JoinFailed:
                    facts.Add(OutcomeFact.Status(result.Status));
                    facts.Add(OutcomeFact.Name("join-failure", result.JoinFailure.ToString()));
                    break;
                case OpeningEnd.Incompatible:
                    facts.Add(OutcomeFact.Name("compatibility", result.Check.Compatibility.ToString()));
                    break;
                case OpeningEnd.Refused:
                    facts.Add(OutcomeFact.Name("refusal", result.Refusal.Reason.ToString()));
                    break;
                case OpeningEnd.NetworkLost:
                    facts.Add(OutcomeFact.Name("connection", result.Connection.Reason.ToString()));
                    if (result.Connection.HasFailureCode)
                    {
                        facts.Add(OutcomeFact.PartyError(result.Connection.FailureCode));
                        facts.Add(OutcomeFact.PartyReason(result.Connection.FailureWasDisconnected));
                    }
                    break;
                case OpeningEnd.Offline:
                    facts.Add(OutcomeFact.Name("connectivity", result.Connectivity.ToString()));
                    break;
            }

            OutcomeLog.Write(OnlineArea, "opening", OutcomeLog.WordOf(result.End.ToString()), facts.ToArray());
        }

        public static void LobbyCallFailed(LobbyCallFailure failure)
            => OutcomeLog.Write(
                OnlineArea,
                "lobby-call",
                "kit-failed",
                OutcomeFact.Name("request", failure.Request),
                OutcomeFact.Name("kit", failure.KitError),
                OutcomeFact.Code(failure.Code));

        /// <summary>
        /// The hosted session moved to another step, such as the lobby, the lock of a match or the match.
        /// </summary>
        public static void SessionStepChanged(OpeningKind role, HostedSessionStep step)
            => OutcomeLog.Write(
                OnlineArea,
                "session-step",
                OutcomeLog.WordOf(step.ToString()),
                RoleFact(role),
                OutcomeFact.Name("step", step.ToString()));

        /// <summary>The roster of the session's network changed: how many players it has now.</summary>
        public static void RosterChanged(OpeningKind role, int players)
            => OutcomeLog.Write(
                OnlineArea,
                "session-roster",
                "changed",
                RoleFact(role),
                OutcomeFact.Count("players", players));

        /// <summary>
        /// The session committed to a match, which starts now:
        /// its round, and the number of players that it starts with.
        /// </summary>
        public static void MatchCommitted(OpeningKind role, MatchStart start)
            => OutcomeLog.Write(
                OnlineArea,
                "match",
                "committed",
                RoleFact(role),
                OutcomeFact.Count("round", start.Round),
                OutcomeFact.Count("players", PlayersOf(start)));

        /// <summary>
        /// The end of a hosted session, with the name of its end, such as <c>LobbyUnconfirmed</c> or <c>HostLeft</c>.
        /// </summary>
        public static void SessionEnded(OpeningKind role, HostedSessionResult result)
        {
            if (result.End == HostedSessionEnd.ConnectionLost)
            {
                var facts = new List<OutcomeFact>(5)
                {
                    RoleFact(role),
                    OutcomeFact.Name("end", result.End.ToString()),
                    OutcomeFact.Name("connection", result.Connection.Reason.ToString()),
                };
                if (result.Connection.HasFailureCode)
                {
                    facts.Add(OutcomeFact.PartyError(result.Connection.FailureCode));
                    facts.Add(OutcomeFact.PartyReason(result.Connection.FailureWasDisconnected));
                }

                OutcomeLog.Write(OnlineArea, "session", OutcomeLog.WordOf(result.End.ToString()), facts.ToArray());
                return;
            }

            OutcomeLog.Write(
                OnlineArea,
                "session",
                OutcomeLog.WordOf(result.End.ToString()),
                RoleFact(role),
                OutcomeFact.Name("end", result.End.ToString()));
        }

        /// <summary>The end of a send of typed text that started. Never the text.</summary>
        public static void ChatSendEnded(ChatSendEnd end) => WriteChatSend("send", end);

        /// <summary>The chat's refusal to start a send of typed text. Never the text.</summary>
        public static void ChatSendRefused(ChatSendEnd refusal) => WriteChatSend("send-refused", refusal);

        /// <summary>
        /// The chat's refusal to open the chat entry of a match, with its reason. Never a text or a name.
        /// </summary>
        public static void ChatEntryRefused(ChatSendEnd refusal) => WriteChatSend("entry-refused", refusal);

        public static void MissingVoiceMark(int row, MissingVoiceMarkReason reason)
            => OutcomeLog.Write(ChatArea, "roster-voice", "no-mark", OutcomeFact.Count(
                "row",
                row), OutcomeFact.Word("reason", reason switch
            {
                MissingVoiceMarkReason.ChatNotAllowed => "chat-not-allowed",
                MissingVoiceMarkReason.NoPeerMapping => "no-peer-mapping",
                MissingVoiceMarkReason.PlayerUnknown => "player-unknown",
                MissingVoiceMarkReason.NoRemoteInput => "no-remote-input",
                _ => "voice-unknown",
            }));

        /// <summary>
        /// The readiness of the shared cleanup changed: whether earlier online work still stands in the way.
        /// </summary>
        public static void CleanupReadinessChanged(CleanupReadiness readiness, RestartRequiredReason reason)
        {
            if (readiness == CleanupReadiness.RestartRequired)
            {
                OutcomeLog.Write(
                    OnlineArea,
                    "cleanup",
                    OutcomeLog.WordOf(readiness.ToString()),
                    OutcomeFact.Name("readiness", readiness.ToString()),
                    OutcomeFact.Name("reason", reason.ToString()));
                return;
            }

            OutcomeLog.Write(
                OnlineArea,
                "cleanup",
                OutcomeLog.WordOf(readiness.ToString()),
                OutcomeFact.Name("readiness", readiness.ToString()));
        }

        /// <summary>The PlayFab adapter took a restart of the multiplayer services that the shared cleanup asked
        /// for.</summary>
        public static void RestartBegan() => OutcomeLog.Write(OnlineArea, "restart", "begun");

        /// <summary>
        /// A restart of the multiplayer services ended: confirmed,
        /// with the count of confirmed restarts since the game started, or failed,
        /// with the PlayFab adapter's code and the HRESULT. How long it took, from the shared cleanup's request.
        /// </summary>
        public static void RestartEnded(MultiplayerRestartEnd end)
        {
            if (end.Confirmed)
            {
                OutcomeLog.Write(
                    OnlineArea,
                    "restart",
                    Worked,
                    OutcomeFact.Count("epoch", end.RecoveryEpoch),
                    OutcomeFact.Milliseconds(end.Duration));
                return;
            }

            OutcomeLog.Write(
                OnlineArea,
                "restart",
                Failed,
                OutcomeFact.Name("kit", end.KitError ?? "None"),
                OutcomeFact.Code(end.Code),
                OutcomeFact.Milliseconds(end.Duration));
        }

        /// <summary>
        /// A read of gamertags ended: the counts since the game started,
        /// and the code of that read. Never an ID or a name.
        /// </summary>
        public static void ProfileBatchEnded(ProfileBatchCounts counts)
            => OutcomeLog.Write(
                ProfilesArea,
                "batch",
                "ended",
                OutcomeFact.Count("started", counts.Started),
                OutcomeFact.Count("ended", counts.Ended),
                OutcomeFact.Count("names", counts.NamesKept),
                OutcomeFact.Code(counts.LastCode));

        /// <summary>The Party part of the online exit began.</summary>
        public static void PartyExitBegan() => OutcomeLog.Write(ExitArea, "party", "begun");

        /// <summary>
        /// The Party part of the online exit ended: whether the networks and the lobbies ended within
        /// the limit of the leaves, how many reads of gamertags were still open, and how long it took.
        /// </summary>
        public static void PartyExitEnded(PartyExitEnd end)
            => OutcomeLog.Write(
                ExitArea,
                "party",
                "ended",
                OutcomeFact.Word("networks", end.LeavesEnded ? "left" : "cut"),
                OutcomeFact.Word("lobbies", end.LobbiesLeft ? "left" : "cut"),
                OutcomeFact.Count("profile-batches-open", end.OpenProfileBatches),
                OutcomeFact.Milliseconds(end.Duration));

        /// <summary>
        /// The PlayFab sign-in ended while the Party part of the online exit still ran:
        /// the account stopped its wait at the exit's time limit and signed the player
        /// out before the removal from Party ended. How long the Party part had run.
        /// </summary>
        public static void PartyExitCut(TimeSpan duration)
            => OutcomeLog.Write(ExitArea, "party", "cut", OutcomeFact.Milliseconds(duration));

        private static OutcomeFact RoleFact(OpeningKind role)
            => OutcomeFact.Word("role", role == OpeningKind.Host ? "host" : "guest");

        // The first match of a Quick Match starts with its chosen players;
        // every other match, with the players of its network.
        internal static int PlayersOf(MatchStart start)
            => start.Players.Count > 0 ? start.Players.Count : start.Network.Players.Count;

        private static string FlowWord(OpeningKind flow) => flow == OpeningKind.Host ? "host-match" : "join-match";

        // A send's end or refusal, or a refusal of the chat entry: its status, and for chat that the privilege stopped,
        // the reason of the denial, or CheckFailed for a check of the privilege that failed.
        private static void WriteChatSend(string step, ChatSendEnd end)
        {
            if (end.Status == ChatSendStatus.ChatStopped)
            {
                var restriction = end.Restriction.Outcome == PrivilegeOutcome.CheckFailed
                    ? end.Restriction.Outcome.ToString()
                    : end.Restriction.DenyReason.ToString();
                OutcomeLog.Write(
                    ChatArea,
                    step,
                    OutcomeLog.WordOf(end.Status.ToString()),
                    OutcomeFact.Name("end", end.Status.ToString()),
                    OutcomeFact.Name("restriction", restriction));
                return;
            }

            OutcomeLog.Write(
                ChatArea,
                step,
                OutcomeLog.WordOf(end.Status.ToString()),
                OutcomeFact.Name("end", end.Status.ToString()));
        }

        private static void AddPrivilege(List<OutcomeFact> facts, string privilege, PrivilegeAnswer answer)
        {
            if (answer.Check.Outcome == default)
            {
                return;
            }

            facts.Add(OutcomeFact.Name(privilege, answer.Check.Outcome.ToString()));

            if (answer.Check.Outcome == PrivilegeOutcome.Denied)
            {
                facts.Add(OutcomeFact.Name(privilege + "-deny", answer.Check.DenyReason.ToString()));
            }

            if (answer.Window != PrivilegeWindow.NotShown)
            {
                facts.Add(OutcomeFact.Name(privilege + "-window", answer.Window.ToString()));
            }
        }

        private static void WriteResult(string area, string step, PlatformResult result)
        {
            if (result.Succeeded)
            {
                OutcomeLog.Write(area, step, Worked);
                return;
            }

            OutcomeLog.Write(area, step, Failed, OutcomeFact.Status(result.Status));
        }
    }

    internal sealed class VoiceDeviceOutcomeTracker
    {
        private const int MaxLinesPerDeviceSession = 8;

        private bool _sessionActive;
        private ChatVoiceDeviceState _lastInput;
        private ChatVoiceDeviceState _lastOutput;
        private int _inputLines;
        private int _outputLines;

        internal void Update(IMatchChat? chat)
        {
            if (chat is null || !chat.HasLocalVoiceSession)
            {
                _sessionActive = false;
                _lastInput = default;
                _lastOutput = default;
                _inputLines = 0;
                _outputLines = 0;
                return;
            }

            if (!_sessionActive)
            {
                _sessionActive = true;
                _lastInput = default;
                _lastOutput = default;
                _inputLines = 0;
                _outputLines = 0;
            }

            WriteIfChanged("voice-input", chat.LocalVoiceInputDeviceState, ref _lastInput, ref _inputLines);
            WriteIfChanged("voice-output", chat.LocalVoiceOutputDeviceState, ref _lastOutput, ref _outputLines);
        }

        private static void WriteIfChanged(
            string step,
            ChatVoiceDeviceState current,
            ref ChatVoiceDeviceState previous,
            ref int lines)
        {
            if (current.Status == ChatVoiceDeviceStatus.Unknown)
            {
                previous = current;
                return;
            }

            bool changed = current.Status != previous.Status || current.PartyErrorCode != previous.PartyErrorCode;
            if (!changed)
            {
                return;
            }

            previous = current;
            if (lines >= MaxLinesPerDeviceSession)
            {
                return;
            }

            lines++;
            string outcome = WordOf(current.Status);
            if (current.Status == ChatVoiceDeviceStatus.Ready)
            {
                OutcomeLog.Write("chat", step, outcome);
            }
            else
            {
                OutcomeLog.Write("chat", step, outcome, OutcomeFact.PartyError(current.PartyErrorCode));
            }
        }

        private static string WordOf(ChatVoiceDeviceStatus status) => status switch
        {
            ChatVoiceDeviceStatus.Ready => "ready",
            ChatVoiceDeviceStatus.NotSelected => "not-selected",
            ChatVoiceDeviceStatus.NotFound => "not-found",
            ChatVoiceDeviceStatus.ConsentDenied => "consent-denied",
            ChatVoiceDeviceStatus.UnsupportedFormat => "unsupported-format",
            ChatVoiceDeviceStatus.InUse => "in-use",
            ChatVoiceDeviceStatus.Failed => "failed",
            _ => "unknown",
        };
    }
}
