// The invitations to the player's online session: the lobby opens the platform's invitation window, one at a time.
// Ported from Godot NetRumble lobby_screen.gd and activity_service.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Social;
using NetRumble.Screens.Online;

namespace NetRumble.Startup
{
    /// <summary>
    /// The invitations to the player's online session, for the empty slots of its lobby: the player can invite friends
    /// while the player's activity offers the session, and a slot opens the platform's window of game invitations.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The platform sends the way in that the activity offers,
    /// so the lobby offers invitations only while the activity offers the session:
    /// while it takes players and its lobby is not locked. Godot's lobby asks the same of its session.
    /// </para>
    /// <para>
    /// One window opens at a time: a press while the window is open does nothing.
    /// The player answers the window, so it has no deadline. Its lines say when it opened
    /// and how it closed, so a log reader sees a window that never closed. They name no player.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class SessionInvitations : ISessionInvitations
    {
        private readonly IInviteWindow _window;
        private readonly PlayerActivity _activity;
        private RequestId _open;

        /// <param name="window">The platform's window of game invitations.</param>
        /// <param name="activity">The player's activity, which offers the session that runs.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public SessionInvitations(IInviteWindow window, PlayerActivity activity)
        {
            _window = window ?? throw new ArgumentNullException(nameof(window));
            _activity = activity ?? throw new ArgumentNullException(nameof(activity));
            _window.Closed += OnClosed;
        }

        /// <inheritdoc />
        public bool CanInvite => _activity.IsInviteReady;

        /// <inheritdoc />
        public void Invite()
        {
            if (!CanInvite || !_open.IsNone)
            {
                return;
            }

            _open = _window.Show();
            InviteOutcomes.InviteWindowBegun();
        }

        private void OnClosed(RequestId request, PlatformResult result)
        {
            if (_open.IsNone || request != _open)
            {
                return;
            }

            _open = RequestId.None;
            InviteOutcomes.InviteWindowEnded(result);
        }
    }
}
