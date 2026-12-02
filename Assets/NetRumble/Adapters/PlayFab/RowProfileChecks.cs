// The checks of the Xbox ID claims of the rows of one leaderboard read, for View Profile.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Platform;
using NetRumble.Platform.Leaderboards;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// How the checks of the rows of one read ended, for the outcome lines: counts only, never an ID.
    /// </summary>
    public readonly struct ProfileChecksEnd
    {
        internal ProfileChecksEnd(int confirmed, int rejected, int failed)
        {
            Confirmed = confirmed;
            Rejected = rejected;
            Failed = failed;
        }

        /// <summary>
        /// The rows that got View Profile: the player's own row, and each claim that PlayFab confirmed.
        /// </summary>
        public int Confirmed { get; }

        /// <summary>The claims whose owner, as PlayFab answered, is not the row's player.</summary>
        public int Rejected { get; }

        /// <summary>
        /// The claims that could not be checked: the check could not start, or PlayFab gave no answer.
        /// </summary>
        public int Failed { get; }
    }

    /// <summary>
    /// The checks of the Xbox ID claims of the rows of one leaderboard read:
    /// a row gets View Profile only with an Xbox user ID that belongs to the row's player.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A row's claim is only what its player wrote with the score, so each claim is checked before use:
    /// the PlayFab adapter's <see cref="PlayerSignIn.XboxIdOwnerLookup"/> asks which title player account owns the
    /// claimed ID, and the claim holds only when that account is the row's entity. The player's own row needs no check:
    /// it takes the Xbox user of the sign-in. A row without a claim gets no View Profile.
    /// </para>
    /// <para>
    /// <b>The shared check.</b> The Party owner uses the same check, one at a time. So the checks start one at a time,
    /// a check that cannot start leaves its row without View Profile, and these checks release only a check that
    /// they started, in the sign-in session that started it: a sign-out or a new sign-in releases it in the PlayFab
    /// adapter, and ends these checks. They run only after <see cref="Check"/> names the read of the rows,
    /// and <see cref="Stop"/> ends the check that runs: the Leaderboards screen stops them when
    /// it reads again and when it closes. A check that PlayFab never answers ends with the visit.
    /// </para>
    /// <para>
    /// <b>Kept results.</b> The checks keep the result of each row of their rows: confirmed, rejected, failed,
    /// or not checked yet. <see cref="Keep"/> gives the same rows to a read that answers again with them,
    /// within the reader's wait. The checks of that read confirm the confirmed rows again with no call,
    /// count the rejected and the failed rows again, and check only the rows that are not checked yet,
    /// such as a row whose check a close of the screen stopped. So the rows of one answer cost at most one check each.
    /// </para>
    /// <para>
    /// Use it on the main thread only. <see cref="Confirmed"/> and <see cref="Ended"/> come from <see cref="Update"/>.
    /// </para>
    /// </remarks>
    internal sealed class RowProfileChecks
    {
        private readonly PlayerSignIn _signIn;
        private readonly EntityId[] _entities;
        private readonly XboxUserId[] _claims;
        private readonly RowCheck[] _results;
        private int _count;
        private RequestId _rowsRead;
        private RequestId _checking;
        private int _next;
        private int _checkedRow = -1;
        private EntityId _checkedBy;
        private int _confirmed;
        private int _rejected;
        private int _failed;

        /// <param name="signIn">The PlayFab sign-in, which gives the player's
        /// own entity and Xbox user, and the check of claims.</param>
        /// <param name="capacity">The most rows of one read.</param>
        public RowProfileChecks(PlayerSignIn signIn, int capacity)
        {
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _entities = new EntityId[capacity];
            _claims = new XboxUserId[capacity];
            _results = new RowCheck[capacity];
        }

        /// <summary>
        /// A row of the checked read has an Xbox user ID that belongs to its player:
        /// the read, the row's index, and the ID as a decimal number.
        /// </summary>
        public event Action<RequestId, int, string>? Confirmed;

        /// <summary>The checks of every row of a read ended, with their counts.</summary>
        public event Action<ProfileChecksEnd>? Ended;

        public LeaderboardProfileState State(RequestId read, int row)
        {
            if (read.IsNone || read != _rowsRead || row < 0 || row >= _count)
            {
                return LeaderboardProfileState.Unconfirmed;
            }

            return _results[row] switch
            {
                RowCheck.Confirmed => LeaderboardProfileState.Confirmed,
                RowCheck.Rejected or RowCheck.Failed => LeaderboardProfileState.Unconfirmed,
                _ => _claims[row].IsEmpty && !IsOwnRow(row)
                    ? LeaderboardProfileState.NoIdentity
                    : LeaderboardProfileState.Pending,
            };
        }

        /// <summary>
        /// Forgets the rows of the earlier read and ends its checks:
        /// the rows of <paramref name="read"/> follow with <see cref="Add"/>.
        /// </summary>
        public void Reset(RequestId read)
        {
            Stop();
            _rowsRead = read;
            _count = 0;
        }

        /// <summary>
        /// Gives the rows of the last read, with the results of their checks,
        /// to <paramref name="read"/>, which answers again with them, and ends the check that runs.
        /// </summary>
        public void Keep(RequestId read)
        {
            Stop();
            _rowsRead = read;
        }

        /// <summary>
        /// Keeps the entity and the claim of the next row of the read, in the order of its answer, not checked yet.
        /// </summary>
        public void Add(EntityId entity, XboxUserId claim)
        {
            if (_count == _entities.Length)
            {
                return;
            }

            _entities[_count] = entity;
            _claims[_count] = claim;
            _results[_count] = RowCheck.NotChecked;
            _count++;
        }

        /// <summary>
        /// Starts the checks of the rows of <paramref name="read"/>.
        /// Does nothing when the kept rows belong to another read.
        /// </summary>
        public void Check(RequestId read)
        {
            if (read.IsNone || read != _rowsRead)
            {
                return;
            }

            Stop();
            _checking = read;
            _next = 0;
            _confirmed = 0;
            _rejected = 0;
            _failed = 0;
        }

        /// <summary>
        /// Ends the checks. A check that runs and that these checks started is released; its answer is dropped.
        /// </summary>
        public void Stop()
        {
            if (_checkedRow >= 0 && OwnsCheck())
            {
                _signIn.XboxIdOwnerLookup.Release();
            }

            _checkedRow = -1;
            _checking = RequestId.None;
        }

        /// <summary>
        /// Takes the answer of the check that runs, and starts the next one.
        /// Call it once a frame, after the PlayFab adapter's pump.
        /// </summary>
        public void Update()
        {
            if (_checking.IsNone)
            {
                return;
            }

            if (_checkedRow >= 0 && !OwnsCheck())
            {
                // The PlayFab adapter released the check with the session that started it, so these checks end with no
                // line.
                _checkedRow = -1;
                _checking = RequestId.None;
                return;
            }

            if (_checkedRow >= 0 && !TakeAnswer())
            {
                return;
            }

            while (!_checking.IsNone && _next < _count)
            {
                var row = _next++;

                // A row that an earlier check of these rows ended keeps its result, with no call.
                switch (_results[row])
                {
                    case RowCheck.Confirmed:
                        Confirm(row, IsOwnRow(row) ? _signIn.XboxUserId : _claims[row]);
                        continue;
                    case RowCheck.Rejected:
                        _rejected++;
                        continue;
                    case RowCheck.Failed:
                        _failed++;
                        continue;
                }

                if (IsOwnRow(row))
                {
                    _results[row] = RowCheck.Confirmed;
                    Confirm(row, _signIn.XboxUserId);
                    continue;
                }

                if (_claims[row].IsEmpty)
                {
                    continue;
                }

                var lookup = _signIn.XboxIdOwnerLookup;
                var started = lookup.Start(_claims[row]);

                if (started.Failed)
                {
                    if (started.Code == KitErrorCode.PoolFull
                        || (started.Code == KitErrorCode.InvalidState && started.RetryMayHelp))
                    {
                        _next = row;
                        return;
                    }

                    _results[row] = RowCheck.Failed;
                    _failed++;
                    continue;
                }

                _checkedRow = row;
                _checkedBy = _signIn.EntityId;
                return;
            }

            // A handler of a confirmed row may have stopped the checks.
            if (_checking.IsNone)
            {
                return;
            }

            var end = new ProfileChecksEnd(_confirmed, _rejected, _failed);
            _checking = RequestId.None;
            Ended?.Invoke(end);
        }

        // The answer of this checks' own lookup, when it has come:
        // the owner of the claimed ID must be the row's entity.
        private bool TakeAnswer()
        {
            var lookup = _signIn.XboxIdOwnerLookup;

            if (!lookup.IsFinished)
            {
                return false;
            }

            var row = _checkedRow;
            KitResult answer = lookup.ReadOwner(out EntityId owner);
            lookup.Release();
            _checkedRow = -1;

            if (answer.Failed)
            {
                _results[row] = RowCheck.Failed;
                _failed++;
            }
            else if (!owner.IsEmpty && owner == _entities[row])
            {
                _results[row] = RowCheck.Confirmed;
                Confirm(row, _claims[row]);
            }
            else
            {
                _results[row] = RowCheck.Rejected;
                _rejected++;
            }

            return true;
        }

        // True while the sign-in session that started the running check lasts, so the check is still this one.
        private bool OwnsCheck() => !_checkedBy.IsEmpty && _checkedBy == _signIn.EntityId;

        private bool IsOwnRow(int row)
            => !_entities[row].IsEmpty && _entities[row] == _signIn.EntityId && !_signIn.XboxUserId.IsEmpty;

        private void Confirm(int row, XboxUserId xboxUserId)
        {
            _confirmed++;
            Confirmed?.Invoke(_checking, row, xboxUserId.CopyToString());
        }

        // The result of the check of one row.
        private enum RowCheck : byte
        {
            NotChecked = 0,
            Confirmed = 1,
            Rejected = 2,
            Failed = 3,
        }
    }
}
