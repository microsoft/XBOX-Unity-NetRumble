// The online exit of a player who signs out: the flows retire, the cleanup forgets the player, then each part ends.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform.Identity;

namespace NetRumble.Startup
{
    /// <summary>
    /// The online exit of a player who signs out. It retires the online flows, which hand their
    /// work to the shared cleanup, lets the shared cleanup forget the player, and then begins
    /// each part of the exit. The account signs the player out of PlayFab when every part has
    /// ended, or at the exit's time limit.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A part ends what the player still holds and what needs the sign-in, such as the Party
    /// exit: the leaves of the shared cleanup first, then the removal of the player
    /// from Party. Each part gives its own time limit. The parts run side by side, so the time
    /// limit of the exit is the longest of them. With no part, the exit has ended at once, and
    /// the account signs the player out at once.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class OnlineExitSteps : IOnlineExit
    {
        private readonly OnlineSessions _sessions;
        private readonly List<IOnlineExit> _parts = new List<IOnlineExit>();

        /// <param name="sessions">The player's online sessions, which retire first.</param>
        public OnlineExitSteps(OnlineSessions sessions)
            => _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));

        /// <inheritdoc />
        public TimeSpan TimeLimit
        {
            get
            {
                var limit = TimeSpan.Zero;

                foreach (var part in _parts)
                {
                    if (part.TimeLimit > limit)
                    {
                        limit = part.TimeLimit;
                    }
                }

                return limit;
            }
        }

        /// <inheritdoc />
        public bool HasEnded
        {
            get
            {
                foreach (var part in _parts)
                {
                    if (!part.HasEnded)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>
        /// Joins a part that ends what the player still holds after the retire, such as the Party exit.
        /// </summary>
        public void Add(IOnlineExit part) => _parts.Add(part ?? throw new ArgumentNullException(nameof(part)));

        /// <inheritdoc />
        public void Begin()
        {
            _sessions.Retire();
            _sessions.DetachPlayer();

            foreach (var part in _parts)
            {
                part.Begin();
            }
        }
    }
}
