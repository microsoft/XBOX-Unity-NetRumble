// The leaderboard reader of a session without a leaderboard service: it answers each read with "unavailable".
#nullable enable

using System;
using System.Collections.Generic;

namespace NetRumble.Platform.Leaderboards
{
    /// <summary>
    /// The leaderboard reader of a session without a leaderboard service, such as a session in which the PlayFab
    /// adapter does not run. It answers each read with <see cref="PlatformStatus.Unavailable"/> and no entry,
    /// so the Leaderboards screen says that this build does not have the feature.
    /// </summary>
    /// <remarks>
    /// It keeps the rules of <see cref="ILeaderboardReader"/>: a read starts nothing in the call,
    /// and the answer comes once, from <see cref="Update"/>. Call <see cref="Update"/> once a frame on the main thread.
    /// A read that a handler starts during an answer gets its own answer in the next update.
    /// </remarks>
    public sealed class UnavailableLeaderboardReader : ILeaderboardReader
    {
        private readonly Queue<RequestId> _open = new Queue<RequestId>();
        private long _lastRequest;

        /// <inheritdoc />
        public event Action<RequestId, LeaderboardResult>? Completed;

        /// <inheritdoc />
        /// <remarks>No read works, so no entry is ever confirmed, and this event never comes.</remarks>
        public event Action<RequestId, int, string>? ProfileConfirmed
        {
            add { }
            remove { }
        }

        /// <inheritdoc />
        public RequestId ReadTop()
        {
            _lastRequest++;
            var request = new RequestId(_lastRequest);
            _open.Enqueue(request);
            return request;
        }

        /// <inheritdoc />
        /// <remarks>A read asks no service here, so it never waits.</remarks>
        public bool CanReadAgain => true;

        /// <inheritdoc />
        public void CheckProfiles(RequestId read)
        {
        }

        public LeaderboardProfileState GetProfileState(RequestId read, int row)
            => LeaderboardProfileState.Unconfirmed;

        /// <inheritdoc />
        public void StopProfileChecks()
        {
        }

        /// <summary>Answers each read that was open when the update began.</summary>
        public void Update()
        {
            for (var waiting = _open.Count; waiting > 0; waiting--)
            {
                Completed?.Invoke(_open.Dequeue(), LeaderboardResult.Failed(PlatformResult.Unavailable()));
            }
        }
    }
}
