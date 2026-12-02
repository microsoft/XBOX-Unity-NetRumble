// What a hosted session tells the diagnostics at each lobby check: what it saw and what decided, in counts and words.
#nullable enable

using NetRumble.Core.Matchmaking;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// What one check of a hosted session's lobby found: the host's own check, or a guest's check of its host.
    /// </summary>
    /// <remarks>Zero is not a check, so an unset value never reads as one.</remarks>
    public enum HostCheck : byte
    {
        /// <summary>The host: it still owns its lobby.</summary>
        HostOwns = 1,

        /// <summary>
        /// The host: the lobby shows another owner, or none.
        /// The session ends with <see cref="HostedSessionEnd.LobbyLost"/>.
        /// </summary>
        HostNotOwner,

        /// <summary>The lobby cannot be read.</summary>
        LobbyUnread,

        /// <summary>A guest: peer 1 is the pinned host, and the lobby still shows it as its owner.</summary>
        Proven,

        /// <summary>A guest: the lobby shows no owner.</summary>
        OwnerNone,

        /// <summary>A guest: the lobby shows another owner than the pinned host.</summary>
        OwnerChanged,

        /// <summary>A guest: the network does not know the key of peer 1.</summary>
        HostKeyUnknown,

        /// <summary>A guest: peer 1 is another player than the pinned host.</summary>
        HostKeyChanged,

        /// <summary>
        /// The host: the lobby shows another owner, or none, while a match runs.
        /// The match goes on over Party, and the session ends with <see cref="HostedSessionEnd.LobbyLost"/>
        /// when the host is back in its lobby and still does not own it.
        /// </summary>
        HostNotOwnerInMatch,

        /// <summary>
        /// A guest: the lobby shows another owner than the pinned host,
        /// or none, while a match runs, and peer 1 is still the pinned host.
        /// The match goes on over Party, and the guest judges its lobby again when it is back in it.
        /// </summary>
        OwnerMovedInMatch,
    }

    /// <summary>What one check of a hosted session's lobby read and found, in the session's step, and when.</summary>
    public readonly struct HostedLobbyRecord
    {
        /// <param name="isHost">True on the host of the session.</param>
        /// <param name="step">The session's step.</param>
        /// <param name="facts">What the lobby showed.
        /// A hosted lobby has no marks of a match, so the counts of marks are 0.</param>
        /// <param name="check">What the check found.</param>
        /// <param name="sessionMilliseconds">The time since the session began.</param>
        public HostedLobbyRecord(
            bool isHost,
            HostedSessionStep step,
            MatchLobbyFacts facts,
            HostCheck check,
            long sessionMilliseconds)
        {
            IsHost = isHost;
            Step = step;
            Facts = facts;
            Check = check;
            SessionMilliseconds = sessionMilliseconds;
        }

        /// <summary>True on the host of the session.</summary>
        public bool IsHost { get; }

        /// <summary>The session's step.</summary>
        public HostedSessionStep Step { get; }

        /// <summary>
        /// What the lobby showed: its owner against the host that the session knows,
        /// and its members' connections to the lobby's notifications.
        /// </summary>
        public MatchLobbyFacts Facts { get; }

        /// <summary>What the check found.</summary>
        public HostCheck Check { get; }

        /// <summary>The time since the session began.</summary>
        public long SessionMilliseconds { get; }
    }

    /// <summary>
    /// Where a hosted session tells what each check of its lobby read and found,
    /// so that a run of a development build shows which check ended a session.
    /// </summary>
    /// <remarks>
    /// The game's rules do no I/O, so the start-up implements this interface and decides where the facts go.
    /// <see cref="NullHostedSessionDiagnostics"/> drops them. A check comes at a change of the session's lobby,
    /// never in each frame, and a record holds counts, words and times only, never a key, an ID or a text.
    /// </remarks>
    public interface IHostedSessionDiagnostics
    {
        /// <summary>A hosted session checked its lobby.</summary>
        void LobbyChecked(in HostedLobbyRecord check);
    }

    /// <summary>The diagnostics of a build that keeps none: each call does nothing.</summary>
    public sealed class NullHostedSessionDiagnostics : IHostedSessionDiagnostics
    {
        /// <summary>The one instance. It holds no state.</summary>
        public static readonly NullHostedSessionDiagnostics Instance = new NullHostedSessionDiagnostics();

        private NullHostedSessionDiagnostics()
        {
        }

        /// <inheritdoc />
        public void LobbyChecked(in HostedLobbyRecord check)
        {
        }
    }
}
