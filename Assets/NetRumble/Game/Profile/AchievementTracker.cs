// The local player's lifetime achievement counters, and the rules that turn them into a percent for each achievement.
// Ported from Godot NetRumble achievement_tracker.gd, and the merge of two copies from XBOX-MonoGame-NetRumble
// src/NetRumble.Game/Profile/AchievementStats.cs at ff49202 (MIT).
#nullable enable

using System;
using NetRumble.Core;

namespace NetRumble.Game.Profile
{
    /// <summary>
    /// The local player's lifetime counters of the 10 achievements, and Godot NetRumble's rules that turn the counters
    /// into a percent for each achievement. It announces each percent that rises with <see cref="ProgressChanged"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It knows nothing of the platform, the network or the saves. The play flow tells it what the local player did,
    /// on the device of that player, because only that device can unlock an achievement for the player:
    /// a host never counts for another player. Practice and online matches count for the same player, as in Godot.
    /// </para>
    /// <para>
    /// A one-shot achievement is at 100 percent from its first count.
    /// A counting achievement is the whole percent of its target, at most 100. The targets of the sets are
    /// the sizes of their enumerations, so a new weapon, buff or game mode moves its target, as in Godot.
    /// </para>
    /// <para>
    /// <see cref="ProgressChanged"/> comes only when a percent rises above the last percent that the tracker
    /// announced in this session, and never at 0 percent. <see cref="Resync"/> forgets the announced percents,
    /// so it announces each achievement above 0 percent again, for example when a player's counters load after a
    /// sign-in, as Godot does. The service keeps the highest percent, so an announcement again changes nothing there.
    /// </para>
    /// <para>
    /// <see cref="MergeFrom"/> adds another copy of the player's counters,
    /// such as the cloud copy of the saves, as MonoGame NetRumble merges its copies:
    /// each count takes the higher value, and each set takes the bits of both, so no counter goes down.
    /// Each percent that rises with it is announced, so the reports of the achievements follow the merged counters.
    /// </para>
    /// <para>Use it on the main thread only. A count allocates nothing.</para>
    /// </remarks>
    public sealed class AchievementTracker
    {
        private const int FirstId = (int)AchievementId.FirstMatch;
        private const int LastId = (int)AchievementId.Centurion;

        // The targets of the sets: one bit for each value of the enumeration.
        private static readonly int WeaponCount = Enum.GetValues(typeof(WeaponType)).Length;
        private static readonly int BuffCount = Enum.GetValues(typeof(BuffType)).Length;
        private static readonly int ModeCount = Enum.GetValues(typeof(GameModeType)).Length;

        // The last percent that the tracker announced in this session, by the value of the ID. 0: none yet.
        private readonly int[] _announced = new int[LastId + 1];

        private long _matchesCompleted;
        private long _wins;
        private long _flawlessWins;
        private long _kills;
        private long _deaths;
        private long _asteroidsDestroyed;
        private long _weaponsFired;
        private long _buffsCollected;
        private long _modesCompleted;

        // The deaths of the player in the match that runs, for the flawless win. Not saved: it describes one match.
        private int _matchDeaths;

        /// <summary>
        /// The percent of an achievement rose above the last percent that the tracker announced in this session, or
        /// <see cref="Resync"/> announces it again. The percent is 1 to 100; 100 unlocks the achievement.
        /// </summary>
        public event Action<AchievementId, int>? ProgressChanged;

        /// <summary>
        /// A match ended with its results, and the tracker has counted it, after the announcements of the percents
        /// that rose in it. A reporter of the achievements can try again then what it could not report earlier.
        /// </summary>
        public event Action? MatchCompleted;

        /// <summary>True when a counter changed after the last <see cref="Load"/> or <see cref="MarkSaved"/>.</summary>
        public bool HasUnsavedChanges { get; private set; }

        /// <summary>
        /// The head start of the counting achievements, or null. Set it before the first load.
        /// While it is set, each load takes zero counters in place of the player's
        /// and a merge takes nothing, so the saves keep only what play counted.
        /// </summary>
        public IAchievementHeadStart? HeadStart { get; set; }

        /// <summary>
        /// True when the counters are the player's own.
        /// False while a <see cref="HeadStart"/> replaces them, so no copy of them leaves the device.
        /// </summary>
        public bool HoldsPlayerCounters => HeadStart is null;

        /// <summary>The counters now, as one value, for the save.</summary>
        public AchievementCounters Counters => new AchievementCounters
        {
            MatchesCompleted = _matchesCompleted,
            Wins = _wins,
            FlawlessWins = _flawlessWins,
            Kills = _kills,
            Deaths = _deaths,
            AsteroidsDestroyed = _asteroidsDestroyed,
            WeaponsFired = _weaponsFired,
            BuffsCollected = _buffsCollected,
            ModesCompleted = _modesCompleted,
        };

        /// <summary>
        /// Takes the counters of a player, in place of the counters that the tracker had.
        /// A negative count becomes 0, and a set keeps only the bits of its enumeration.
        /// The match that runs and the announced percents start again, so nothing of an earlier player stays.
        /// </summary>
        public void Load(AchievementCounters counters)
        {
            if (HeadStart is not null)
            {
                counters = default;
            }

            _matchesCompleted = Count(counters.MatchesCompleted);
            _wins = Count(counters.Wins);
            _flawlessWins = Count(counters.FlawlessWins);
            _kills = Count(counters.Kills);
            _deaths = Count(counters.Deaths);
            _asteroidsDestroyed = Count(counters.AsteroidsDestroyed);
            _weaponsFired = Set(counters.WeaponsFired, WeaponCount);
            _buffsCollected = Set(counters.BuffsCollected, BuffCount);
            _modesCompleted = Set(counters.ModesCompleted, ModeCount);
            _matchDeaths = 0;
            Array.Clear(_announced, 0, _announced.Length);
            HasUnsavedChanges = false;
        }

        /// <summary>
        /// Takes zero counters, for a player with no counters yet or when no player's counters could be read.
        /// </summary>
        public void Clear() => Load(default);

        /// <summary>Says that the save holds the counters now.</summary>
        public void MarkSaved() => HasUnsavedChanges = false;

        /// <summary>Announces each achievement above 0 percent again, with <see cref="ProgressChanged"/>.</summary>
        public void Resync()
        {
            Array.Clear(_announced, 0, _announced.Length);
            Publish();
        }

        /// <summary>
        /// Adds the counters of another copy of this player's counters, such as the cloud copy of the saves:
        /// each count takes the higher of the two values, and each set takes the bits of both, so no counter goes down.
        /// A negative count and a bit outside its enumeration add nothing, as in <see cref="Load"/>.
        /// Each percent that rises is announced with <see cref="ProgressChanged"/>,
        /// and the counters then wait for their write, as after a count of play.
        /// </summary>
        /// <returns>True when a counter rose.</returns>
        public bool MergeFrom(AchievementCounters other)
        {
            if (HeadStart is not null)
            {
                return false;
            }

            var rose = Raise(ref _matchesCompleted, other.MatchesCompleted)
                | Raise(ref _wins, other.Wins)
                | Raise(ref _flawlessWins, other.FlawlessWins)
                | Raise(ref _kills, other.Kills)
                | Raise(ref _deaths, other.Deaths)
                | Raise(ref _asteroidsDestroyed, other.AsteroidsDestroyed)
                | Join(ref _weaponsFired, Set(other.WeaponsFired, WeaponCount))
                | Join(ref _buffsCollected, Set(other.BuffsCollected, BuffCount))
                | Join(ref _modesCompleted, Set(other.ModesCompleted, ModeCount));

            if (rose)
            {
                Changed();
            }

            return rose;
        }

        /// <summary>
        /// A new match runs. It starts the count of the deaths of this match, and it changes no lifetime counter.
        /// </summary>
        public void BeginMatch() => _matchDeaths = 0;

        /// <summary>The player destroyed an enemy ship.</summary>
        public void NoteKill()
        {
            _kills++;
            Changed();
        }

        /// <summary>The player's ship was destroyed.</summary>
        public void NoteDeath()
        {
            _deaths++;
            _matchDeaths++;
            Changed();
        }

        /// <summary>The player fired a weapon. Only a weapon type that the set does not hold yet changes it.</summary>
        public void NoteWeaponFired(WeaponType weapon)
        {
            if (TryAdd(ref _weaponsFired, (int)weapon, WeaponCount))
            {
                Changed();
            }
        }

        /// <summary>The player collected a buff. Only a buff type that the set does not hold yet changes it.</summary>
        public void NoteBuffCollected(BuffType buff)
        {
            if (TryAdd(ref _buffsCollected, (int)buff, BuffCount))
            {
                Changed();
            }
        }

        /// <summary>A shot of the player broke an asteroid.</summary>
        public void NoteAsteroidDestroyed()
        {
            _asteroidsDestroyed++;
            Changed();
        }

        /// <summary>
        /// The player finished a match. A first place with 2 or more players is a win, and a win with no death of
        /// the player in the match is a flawless win. A match with 3 or more human players completes its game mode.
        /// </summary>
        /// <param name="mode">The game mode of the match.</param>
        /// <param name="placement">The player's place, from 1.</param>
        /// <param name="playerCount">The players of the results, bots too.</param>
        /// <param name="humanCount">The players who are not bots.</param>
        public void NoteMatchCompleted(GameModeType mode, int placement, int playerCount, int humanCount)
        {
            _matchesCompleted++;

            if (placement == 1 && playerCount >= AchievementConst.WinMinPlayers)
            {
                _wins++;

                if (_matchDeaths == 0)
                {
                    _flawlessWins++;
                }
            }

            if (humanCount >= AchievementConst.FullHouseMinHumans)
            {
                TryAdd(ref _modesCompleted, (int)mode, ModeCount);
            }

            _matchDeaths = 0;
            Changed();
            MatchCompleted?.Invoke();
        }

        /// <summary>
        /// The percent of <paramref name="id"/> now, from 0 to 100. A counting achievement adds
        /// the <see cref="HeadStart"/> to its counter; a one-shot achievement never reads it.
        /// </summary>
        public int PercentFor(AchievementId id)
        {
            var headStart = HeadStart?.For(Counters) ?? default;

            return id switch
            {
                AchievementId.FirstMatch => Milestone(_matchesCompleted),
                AchievementId.FirstDeath => Milestone(_deaths),
                AchievementId.FirstKill => Milestone(_kills),
                AchievementId.MatchWon => Milestone(_wins),
                AchievementId.FlawlessWin => Milestone(_flawlessWins),
                AchievementId.AllWeapons => Ratio(BitCount(_weaponsFired | headStart.WeaponsFired), WeaponCount),
                AchievementId.AllBuffs => Ratio(BitCount(_buffsCollected | headStart.BuffsCollected), BuffCount),
                AchievementId.Asteroids => Ratio(
                    _asteroidsDestroyed + headStart.AsteroidsDestroyed,
                    AchievementConst.AsteroidTarget),
                AchievementId.AllModes => Ratio(BitCount(_modesCompleted | headStart.ModesCompleted), ModeCount),
                AchievementId.Centurion => Ratio(_kills + headStart.Kills, AchievementConst.KillTarget),
                _ => 0,
            };
        }

        private void Changed()
        {
            HasUnsavedChanges = true;
            Publish();
        }

        // Announces each achievement whose percent rose above the last percent announced,
        // in the order of the IDs. Nothing at 0 percent: it says nothing that
        // the service does not assume, and it would be 10 reports at each start.
        private void Publish()
        {
            for (var value = FirstId; value <= LastId; value++)
            {
                var id = (AchievementId)value;
                var percent = PercentFor(id);

                if (percent <= 0 || _announced[value] >= percent)
                {
                    continue;
                }

                _announced[value] = percent;
                ProgressChanged?.Invoke(id, percent);
            }
        }

        // Adds the bit of a value to a set, and returns true when the set did not hold it.
        private static bool TryAdd(ref long set, int value, int count)
        {
            if (value < 0 || value >= count)
            {
                return false;
            }

            var added = set | (1L << value);

            if (added == set)
            {
                return false;
            }

            set = added;
            return true;
        }

        // Takes the higher of two counts, and returns true when the count rose.
        // A negative count is lower than every count.
        private static bool Raise(ref long count, long other)
        {
            if (other <= count)
            {
                return false;
            }

            count = other;
            return true;
        }

        // Adds the bits of another set, and returns true when the set grew.
        private static bool Join(ref long set, long other)
        {
            var joined = set | other;

            if (joined == set)
            {
                return false;
            }

            set = joined;
            return true;
        }

        // A one-shot achievement: any count completes it.
        private static int Milestone(long count) => count > 0 ? 100 : 0;

        // The whole percent of the target, from 0 to 100.
        private static int Ratio(long count, int target)
        {
            if (target <= 0 || count <= 0)
            {
                return 0;
            }

            return count >= target ? 100 : (int)(count * 100 / target);
        }

        // The number of bits of a set: the progress of a collection is how many of its values the player has.
        private static int BitCount(long set)
        {
            var count = 0;

            while (set != 0)
            {
                set &= set - 1;
                count++;
            }

            return count;
        }

        private static long Count(long value) => value > 0 ? value : 0;

        private static long Set(long value, int count) => value > 0 ? value & ((1L << count) - 1) : 0;
    }
}
