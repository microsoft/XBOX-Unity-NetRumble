// The profile cards of the leaderboard rows with confirmed Xbox IDs, for one visit of the Leaderboards screen.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Social;

namespace NetRumble.Screens.Records
{
    /// <summary>
    /// The profile cards of the players of the leaderboard's rows for one visit of the Leaderboards screen:
    /// View Profile for each row whose Xbox ID the services confirmed for the row's player.
    /// </summary>
    /// <remarks>
    /// <para>
    /// After a read that worked, <see cref="Check"/> asks the reader to check the rows of that read, and keeps
    /// each row that the reader confirms. <see cref="Stop"/> ends the check that runs and forgets the rows here:
    /// the screen calls it when it reads again, and <see cref="Dispose"/> when it closes. The reader keeps the results
    /// of its checks for an answer that it gives again within the wait of its reads, so a later visit within that
    /// wait gets the same confirmed rows with no new check, and a visit after the wait checks the rows of a new read.
    /// </para>
    /// <para>
    /// The confirmed ID reaches only the shared name formatter and card adapter,
    /// never a label or a log. Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class LeaderboardProfiles : IDisposable
    {
        private readonly ILeaderboardReader _reader;
        private readonly IProfileCards _cards;
        private readonly Dictionary<int, string> _confirmed = new Dictionary<int, string>();
        private RequestId _read;

        /// <param name="reader">The leaderboard reader, which checks the rows of its reads.</param>
        /// <param name="cards">The platform's profile cards.</param>
        public LeaderboardProfiles(ILeaderboardReader reader, IProfileCards cards)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
            _cards = cards ?? throw new ArgumentNullException(nameof(cards));
            _reader.ProfileConfirmed += OnConfirmed;
        }

        public event Action<int>? LabelReady;

        public string PlayerName(ScreenText text, LeaderboardEntry entry, int row)
            => _confirmed.TryGetValue(row, out var id) ? text.PlayerName(entry, id) : text.PlayerName(entry);

        /// <summary>
        /// Starts the checks of the rows of <paramref name="read"/>,
        /// a read that worked, and forgets the rows of an earlier read.
        /// </summary>
        public void Check(RequestId read)
        {
            _confirmed.Clear();
            _read = read;
            _reader.CheckProfiles(read);
        }

        /// <summary>Ends the checks, and forgets the rows.</summary>
        public void Stop()
        {
            _reader.StopProfileChecks();
            _confirmed.Clear();
            _read = RequestId.None;
        }

        /// <summary>
        /// True when the row at <paramref name="row"/> of the read offers View Profile:
        /// its Xbox ID is confirmed, and the platform can show a card.
        /// </summary>
        public bool CanShow(int row) => _cards.IsAvailable && _confirmed.ContainsKey(row);

        public bool CardsAvailable => _cards.IsAvailable;

        public LeaderboardProfileState State(int row) => _reader.GetProfileState(_read, row);

        /// <summary>
        /// Opens the platform's profile card of the player of the row at <paramref name="row"/>.
        /// Does nothing for a row with no confirmed Xbox ID.
        /// </summary>
        public void Show(int row)
        {
            if (_cards.IsAvailable && _confirmed.TryGetValue(row, out var xboxUserId))
            {
                _cards.Show(xboxUserId);
            }
        }

        /// <summary>The end of the visit: the checks end, and the rows are forgotten.</summary>
        public void Dispose()
        {
            Stop();
            _reader.ProfileConfirmed -= OnConfirmed;
        }

        private void OnConfirmed(RequestId read, int row, string xboxUserId)
        {
            if (read == _read)
            {
                _confirmed[row] = xboxUserId;
                LabelReady?.Invoke(row);
            }
        }
    }
}
