// One pending invitation of the platform, as the game sees it: its two answers, never its address.
// Ported from Godot NetRumble activity_service.gd and MonoGame NetRumble
// GameCoreActivityService.cs.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// One pending invitation of the platform: an invitation that reached the player,
    /// which the player has not accepted in the platform's window. The game answers it once.
    /// <see cref="Accept"/> accepts it on the platform, which then gives it again as an accepted invitation
    /// (<see cref="IJoinRequests.Requested"/>). <see cref="Decline"/> forgets it, and nothing else happens.
    /// </summary>
    /// <remarks>
    /// The adapter makes it with the accept of the platform. The invitation's address stays inside that accept,
    /// so the game never sees it, and a declined invitation lets the address go.
    /// Only the first answer counts. Use it on the main thread only.
    /// </remarks>
    public sealed class PendingInvitation
    {
        private Action? _accept;

        /// <param name="accept">Accepts the invitation on the platform. The invitation calls it at most once.</param>
        /// <exception cref="ArgumentNullException"><paramref name="accept"/> is null.</exception>
        public PendingInvitation(Action accept)
        {
            _accept = accept ?? throw new ArgumentNullException(nameof(accept));
        }

        /// <summary>Accepts the invitation on the platform. Does nothing after the first answer.</summary>
        public void Accept()
        {
            var accept = _accept;
            _accept = null;
            accept?.Invoke();
        }

        /// <summary>
        /// Declines the invitation, with no call of the platform. Does nothing after the first answer.
        /// </summary>
        public void Decline() => _accept = null;
    }
}
