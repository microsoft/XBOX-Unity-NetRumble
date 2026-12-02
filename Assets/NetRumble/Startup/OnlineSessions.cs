// The player's online sessions: the online flows and the shared cleanup that takes their work at suspend and quit.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;

namespace NetRumble.Startup
{
    /// <summary>
    /// The player's online sessions: the online flows of the game, such as Host Match, Join
    /// Match and Quick Match, and the shared cleanup that takes their work when they end. The
    /// suspend, the sign-out and the quit end them through this one owner, in one order.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each flow joins with a query and a command: whether it holds a match that a suspend would leave, and its retire.
    /// A retire ends the flow at once, whatever part of it runs, hands its lobbies, networks,
    /// tickets and requests to the shared cleanup, and starts no work of a service, so a suspend handler can call it.
    /// The online flows join when they come. Until then, no flow has joined, and nothing holds a match.
    /// </para>
    /// <para>
    /// A suspend retires every flow. The player hears after the resume that the match was
    /// left only when a flow held a match, such as a match network or a session that runs.
    /// An entry, or an opening before its match network, ends in silence: no match was left.
    /// </para>
    /// <para>
    /// After the retire, a suspend and a sign-out let the shared cleanup forget the player
    /// (<see cref="DetachPlayer"/>): the cleanup keeps its work, and only the hold of that work
    /// on the player's offline play ends. The quit does not: it waits while the cleanup still
    /// holds work of the player that it can end (<see cref="HasPlayerWork"/>), within the quit drain's deadline.
    /// </para>
    /// <para>
    /// The start-up makes the shared cleanup with the first online flow, so it can be missing.
    /// Use this class on the main thread only.
    /// </para>
    /// </remarks>
    internal sealed class OnlineSessions
    {
        private readonly List<(Func<bool> HoldsMatch, Action Retire)> _flows = new List<(Func<bool>, Action)>();
        private readonly MultiplayerCleanup? _cleanup;

        /// <param name="cleanup">The shared cleanup of the multiplayer services,
        /// or null while the game has no online flow.</param>
        public OnlineSessions(MultiplayerCleanup? cleanup) => _cleanup = cleanup;

        /// <summary>True while a flow holds a match that a suspend would leave.</summary>
        public bool HoldsMatch
        {
            get
            {
                foreach (var (holdsMatch, _) in _flows)
                {
                    if (holdsMatch())
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// True while the shared cleanup still holds work that the player's sessions handed over, and can still end it.
        /// </summary>
        public bool HasPlayerWork => _cleanup is { HasPlayerWork: true };

        /// <summary>Joins an online flow. The flows retire in the order in which they join.</summary>
        /// <param name="holdsMatch">True while the flow holds a match that a suspend would leave,
        /// such as a match network or a session that runs.</param>
        /// <param name="retire">Ends the flow at once and hands its work
        /// to the shared cleanup. It starts no work of a service.</param>
        public void AddFlow(Func<bool> holdsMatch, Action retire)
            => _flows.Add(
                (holdsMatch
                    ?? throw new ArgumentNullException(nameof(holdsMatch)), retire
                        ?? throw new ArgumentNullException(nameof(retire))));

        /// <summary>Retires every flow, in order. Each one hands its work to the shared cleanup.</summary>
        public void Retire()
        {
            foreach (var (_, retire) in _flows)
            {
                retire();
            }
        }

        /// <summary>
        /// Lets the shared cleanup forget the player: its work stays owed, but it no longer holds back offline play.
        /// </summary>
        public void DetachPlayer() => _cleanup?.DetachPlayer();

        /// <summary>
        /// The step of a suspend: every flow retires, and the shared cleanup forgets the player.
        /// It starts no wait. It says that a match ended only when a flow held one.
        /// </summary>
        public SuspendStepResult EndForSuspend()
        {
            var leftMatch = HoldsMatch;
            Retire();
            DetachPlayer();
            return leftMatch
                ? SuspendStepResult.MatchEnded("the online match ended, and the shared cleanup took its work")
                : SuspendStepResult.Done("no online match ran, and every online flow retired");
        }
    }
}
