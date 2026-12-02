// The host's rules for a newcomer to its match network: admit it, let it wait, or turn it away with a reason.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

namespace NetRumble.Core.Net
{
    /// <summary>What a host's admission rules decide about one newcomer.</summary>
    /// <remarks>Zero is not a verdict, so an unset value never reads as one.</remarks>
    public enum AdmissionVerdict : byte
    {
        /// <summary>The newcomer joins the session now.</summary>
        Admit = 1,

        /// <summary>
        /// What the rules read about the newcomer is not known yet. The newcomer waits, and hears
        /// nothing more, until the session's owner asks the rules again.
        /// </summary>
        Wait = 2,

        /// <summary>The newcomer is turned away, with a reason.</summary>
        Refuse = 3,
    }

    /// <summary>
    /// What a host's admission rules decide about one newcomer: the verdict, and the reason of a refusal.
    /// </summary>
    public readonly struct Admission
    {
        private Admission(AdmissionVerdict verdict, JoinRefusalReason reason)
        {
            Verdict = verdict;
            Reason = reason;
        }

        /// <summary>The newcomer joins the session now.</summary>
        public static Admission Admit => new Admission(AdmissionVerdict.Admit, default);

        /// <summary>The newcomer waits until the rules can decide.</summary>
        public static Admission Wait => new Admission(AdmissionVerdict.Wait, default);

        /// <summary>The verdict.</summary>
        public AdmissionVerdict Verdict { get; }

        /// <summary>Why the newcomer is turned away. Read it only for <see cref="AdmissionVerdict.Refuse"/>.</summary>
        public JoinRefusalReason Reason { get; }

        /// <summary>The newcomer is turned away with <paramref name="reason"/>.</summary>
        public static Admission Refuse(JoinRefusalReason reason) => new Admission(AdmissionVerdict.Refuse, reason);
    }

    /// <summary>
    /// The host's rules for a newcomer to its match network. The host asks them once the newcomer
    /// passed the handshake, while the session takes players and has room.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The session that owns the network gives the rules, and they read that session's facts: for
    /// a Quick Match, its lobby and the newcomer's key in the network. A newcomer that must wait
    /// for those facts hears nothing more until the session asks the network to judge its waiting
    /// newcomers again (<see cref="PartyMatchNetwork.ReconsiderWaitingPeers"/>). A session that
    /// stops taking players turns each waiting newcomer away.
    /// </para>
    /// <para>
    /// A network without rules admits each newcomer that passes the handshake, as Host Match does.
    /// </para>
    /// </remarks>
    public interface IAdmissionRules
    {
        /// <summary>The verdict on the newcomer with this peer ID, which passed the handshake.</summary>
        Admission Judge(int peerId);
    }
}
