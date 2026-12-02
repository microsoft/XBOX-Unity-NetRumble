// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/MatchDirector.cs at ff49202 (MIT).
// Ported from Godot NetRumble match_director.gd.
#nullable enable

using System.Collections.Generic;
using NetRumble.Core.Net;

namespace NetRumble.Core
{
    public sealed partial class MatchDirector
    {
        private void CheckForMatchTimeLimitMet()
        {
            if (ElapsedMatchTime >= GameMode.TimeLimit)
            {
                CompleteMatch(MatchEndReason.TimeLimit);
            }
        }

        private void CheckForMatchScoreMet()
        {
            var target = GameMode.TargetScore;

            foreach (var player in _network.Players)
            {
                if (player.Score >= target)
                {
                    CompleteMatch(MatchEndReason.ScoreLimit);
                    return;
                }
            }
        }

        /// <summary>
        /// A match with a single player left has nobody to play against, so it ends rather
        /// than leaving the last player flying around an empty world. Offline play is exempt:
        /// it is a legitimate one-player session.
        /// </summary>
        private void CheckForLastPlayerStanding()
        {
            if (!_isAuthority || _network.IsOffline)
            {
                return;
            }

            if (MatchState.HasMatchState(MatchState.MatchComplete) || _network.Players.Count > 1)
            {
                return;
            }

            CompleteMatch(MatchEndReason.LastPlayerStanding);
        }

        /// <summary>
        /// A client only has a match for as long as the host is there to run it, so the
        /// host's own departure is the one peer loss a client acts on itself.
        /// </summary>
        private void CheckForAuthorityLeft(int peerId)
        {
            if (_network.IsOffline || peerId != MatchPeers.HostPeerId)
            {
                return;
            }

            if (MatchState.HasMatchState(MatchState.MatchComplete))
            {
                return;
            }

            CompleteMatch(MatchEndReason.HostLeft);
        }

        private void CompleteMatch(MatchEndReason reason)
        {
            if (MatchState.HasMatchState(MatchState.MatchComplete))
            {
                return;
            }

            SetMatchState(MatchState.MatchComplete);

            var ranked = _network.PlayersByScore();
            var standings = new List<MatchStanding>(ranked.Count);

            for (var i = 0; i < ranked.Count; i++)
            {
                standings.Add(new MatchStanding(
                    ranked[i].PeerId,
                    ranked[i].DisplayName,
                    ranked[i].Score,
                    i + 1));
            }

            var result = new MatchResult(reason, GameMode.DisplayName, ElapsedMatchTime, standings);

            _network.BroadcastMatchCompleted(result);

            // BroadcastMatchCompleted only reaches clients, so the host announces its own
            // completion here.
            MatchCompleted?.Invoke(result);
        }
    }
}
