// The invitations of the player's online session, from its lobby: if the player can invite now, and the invite window.
#nullable enable

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The invitations to the player's online session, as its lobby offers them:
    /// whether the player can invite friends now, and the platform's window that sends the invitations.
    /// </summary>
    /// <remarks>
    /// The start-up implements it. The platform sends the way in that the player's activity offers, so the player can
    /// invite friends only while the activity offers the session: while the session takes players, and its lobby is not
    /// locked. One window opens at a time. Use it on the main thread only.
    /// </remarks>
    public interface ISessionInvitations
    {
        /// <summary>True while the player can invite friends to the session. Allocates nothing.</summary>
        bool CanInvite { get; }

        /// <summary>
        /// Opens the platform's window that sends game invitations to the session. Does nothing unless
        /// <see cref="CanInvite"/>, and while a window that it opened is still open.
        /// </summary>
        void Invite();
    }
}
