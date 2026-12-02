// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/OfflineMatchNetwork.cs at ff49202 (MIT).
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Tuning;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// A single-player <see cref="IMatchNetwork"/>: the local player and the practice bots are
    /// the only peers, every broadcast is dropped, and no inbound event ever fires.
    /// </summary>
    /// <remarks>
    /// This is what makes a practice match playable with no transport at all. It reports
    /// <see cref="IsHost"/> as <c>true</c> so the director runs the full authoritative state
    /// machine, and <see cref="IsOffline"/> as <c>true</c> so the last-player-standing rule
    /// does not end a legitimate one-player session.
    /// </remarks>
    public sealed class OfflineMatchNetwork : IMatchNetwork
    {
        private static readonly IReadOnlyList<string> BotNames = Array.AsReadOnly(new[]
        {
            "Vega", "Rigel", "Altair", "Mira", "Antares", "Deneb", "Polaris",
        });

        private readonly PlayerRoster _players = new PlayerRoster();

        /// <summary>Creates an offline session containing a single local player.</summary>
        /// <param name="localPlayer">
        /// The local player. Its <see cref="PlayerState.PeerId"/> is forced to
        /// <see cref="MatchPeers.HostPeerId"/> and it is marked as local and in-game, because an
        /// offline session has no lobby handshake to do that.
        /// </param>
        public OfflineMatchNetwork(PlayerState localPlayer)
        {
            if (localPlayer is null)
            {
                throw new ArgumentNullException(nameof(localPlayer));
            }

            localPlayer.PeerId = MatchPeers.HostPeerId;
            localPlayer.IsLocalPlayer = true;
            localPlayer.InGame = true;

            LocalPlayer = localPlayer;
            _players.Set(localPlayer);
        }

#pragma warning disable CS0067 // Offline sessions never raise inbound network events.

        /// <inheritdoc />
        public event Action<MatchState>? MatchStateChanged;

        /// <inheritdoc />
        public event Action<int>? CountdownChanged;

        /// <inheritdoc />
        public event Action<float>? MatchClockReceived;

        /// <inheritdoc />
        public event Action<MatchResult>? MatchCompletedReceived;

        /// <inheritdoc />
        public event Action? MatchCanceledReceived;

        /// <inheritdoc />
        public event Action<int, int, int>? ScoreUpdatedReceived;

        /// <inheritdoc />
        public event Action<int, Vector2, Vector2, bool, int>? ShipInputReceived;

        /// <inheritdoc />
        public event Action<int>? PlayerLeft;

        /// <inheritdoc />
        public event Action? RosterChanged;

        /// <inheritdoc />
        public event Action<ConnectionEnd>? ConnectionLost;

#pragma warning restore CS0067

        /// <inheritdoc />
        public bool IsHost => true;

        /// <inheritdoc />
        public bool IsOffline => true;

        /// <inheritdoc />
        public int LocalPeerId => MatchPeers.HostPeerId;

        /// <inheritdoc />
        public PlayerRoster Players => _players;

        /// <inheritdoc />
        public PlayerState? LocalPlayer { get; }

        /// <inheritdoc />
        /// <remarks>An offline match replicates nothing.</remarks>
        public WorldChannel? WorldChannel => null;

        /// <summary>How many AI opponents are in the roster.</summary>
        public int BotCount
        {
            get
            {
                var count = 0;

                foreach (var player in _players)
                {
                    if (player.IsBot)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// Roster order: the human first, then bots by descending peer id. Bot ids count
        /// downwards from <see cref="MatchPeers.BotPeerIdBase"/>, so descending puts the
        /// first-added bot at the top of the list and keeps the lobby rows from reshuffling.
        /// </remarks>
        public IReadOnlyList<PlayerState> SortedPlayers()
        {
            var sorted = new List<PlayerState>(_players);
            sorted.Sort(RosterOrder.Instance);
            return sorted;
        }

        /// <inheritdoc />
        public IReadOnlyList<PlayerState> PlayersByScore()
        {
            var ranked = new List<PlayerState>(_players);
            ranked.Sort(ScoreOrder.Instance);
            return ranked;
        }

        /// <summary>Every AI opponent currently in the roster, in <see cref="SortedPlayers"/> order.</summary>
        public IReadOnlyList<PlayerState> BotPlayers()
        {
            var bots = new List<PlayerState>();

            foreach (var player in _players)
            {
                if (player.IsBot)
                {
                    bots.Add(player);
                }
            }

            bots.Sort(static (a, b) => b.PeerId.CompareTo(a.PeerId));
            return bots;
        }

        /// <summary>
        /// Brings the roster's bot count to <paramref name="count"/>, adding or removing NPC
        /// opponents as needed.
        /// </summary>
        /// <remarks>
        /// Bots are created ready and in-game. Both flags gate the match start, and a bot has
        /// nothing to ready up or load, so leaving them false would hang the practice match.
        /// </remarks>
        public void SyncPracticeBots(int count)
        {
            var wanted = Math.Clamp(count, 0, MatchPeers.MaxPracticeBots);
            var existing = BotPlayers();

            for (var index = wanted; index < existing.Count; index++)
            {
                _players.Remove(existing[index].PeerId);
            }

            for (var index = existing.Count; index < wanted; index++)
            {
                var state = new PlayerState
                {
                    PeerId = MatchPeers.BotPeerIdBase - index,
                    DisplayName = BotDisplayName(index),
                    IsBot = true,
                    IsReady = true,
                    InGame = true,
                    ShipStyleId = index % 4,
                };

                state.ShipColorId = FreeShipColor();
                _players.Set(state);
            }
        }

        /// <inheritdoc />
        public void SetMatchState(MatchState state)
        {
        }

        /// <inheritdoc />
        /// <remarks>
        /// The roster is the same object across matches, so the local player would otherwise
        /// start a second practice match holding the first one's score. Bots stay ready and
        /// in-game, and the local player stays in-game: an offline session has nobody to
        /// report loading to, so clearing that flag would hang the next match.
        /// </remarks>
        public void ResetForNextMatch()
        {
            foreach (var player in _players)
            {
                player.Score = 0;
                player.ShipId = 0;

                if (!player.IsBot)
                {
                    player.IsReady = false;
                }
            }
        }

        /// <inheritdoc />
        public void BroadcastCountdown(int secondsRemaining)
        {
        }

        /// <inheritdoc />
        public void BroadcastMatchClock(float elapsed)
        {
        }

        /// <inheritdoc />
        public void BroadcastScoreUpdated(int peerId, int score, int delta)
        {
        }

        /// <inheritdoc />
        public void BroadcastMatchCompleted(MatchResult result)
        {
        }

        /// <inheritdoc />
        public void BroadcastMatchCanceled()
        {
        }

        /// <inheritdoc />
        /// <remarks>
        /// A one-player session has nobody to send its ready state to, so this only keeps
        /// <see cref="LocalPlayer"/> itself correct.
        /// </remarks>
        public void PublishLocalReady(bool ready)
        {
            if (LocalPlayer is { } local)
            {
                local.IsReady = ready;
            }
        }

        /// <inheritdoc />
        public void PublishLocalAppearance(int colorId, int styleId)
        {
            if (LocalPlayer is { } local)
            {
                local.ShipColorId = colorId;
                local.ShipStyleId = styleId;
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// The local player starts in-game offline, so this only keeps the flag true for a
        /// caller that reports loading in every kind of match.
        /// </remarks>
        public void PublishLocalLoaded()
        {
            if (LocalPlayer is { } local)
            {
                local.InGame = true;
            }
        }

        private static string BotDisplayName(int index)
            => index < BotNames.Count ? BotNames[index] : $"Bot {index + 1}";

        /// <summary>
        /// Picks a hull colour nobody in the roster is using yet, so the player can always
        /// tell which ship is theirs. Falls back to a wrap-around once the palette runs out.
        /// </summary>
        private int FreeShipColor()
        {
            var paletteSize = Math.Max(TuningLibrary.Palette.Size, 1);

            for (var colorId = 0; colorId < paletteSize; colorId++)
            {
                if (!IsColorTaken(colorId))
                {
                    return colorId;
                }
            }

            return _players.Count % paletteSize;
        }

        private bool IsColorTaken(int colorId)
        {
            foreach (var player in _players)
            {
                if (player.ShipColorId == colorId)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
