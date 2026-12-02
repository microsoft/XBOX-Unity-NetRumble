// NetRumble's names of the other players: the gamertag of each player whose Xbox ID the PlayFab adapter confirmed.
// Ported from Godot NetRumble profile_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// NetRumble's names of the other players (<see cref="IPlayerNames"/>) over the Xbox
    /// IDs that the PlayFab adapter confirmed (<see cref="PartyOwner.TryGetVerifiedXboxUserId"/>)
    /// and the profiles of XBOX services (<see cref="XboxProfiles"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Confirmed IDs only.</b> The PlayFab adapter checks each player's claim of an Xbox ID with PlayFab: the claim
    /// holds only when the PlayFab account that owns the Xbox ID is the entity that Party authenticated for the player.
    /// The adapter gives an Xbox ID and a gamertag only for a confirmed ID. Until then it gives nothing,
    /// so the screens show a neutral numbered label, and a name that a player claims never shows.
    /// </para>
    /// <para>
    /// <b>The players.</b> Each update reads the players of the PlayFab adapter's Party network,
    /// asks <see cref="XboxProfiles"/> once for each newly confirmed ID, and forgets each player who left the network.
    /// <see cref="NamesChanged"/> tells when an ID or a gamertag came or went. A read of a name allocates nothing.
    /// </para>
    /// <para>
    /// <b>The account.</b> When the local player is out of Party, for example after the online exit,
    /// the adapter forgets every player, and <see cref="XboxProfiles"/> forgets its gamertags,
    /// because it read them with that account's services context.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one, and calls <see cref="Update"/> once a frame, after the PlayFab adapter's
    /// pump. Use it on the main thread only. It writes no log line: an Xbox ID and a gamertag name a player.
    /// </para>
    /// </remarks>
    public sealed class PlayFabPlayerNames : IPlayerNames
    {
        private readonly PartyOwner _owner;
        private readonly PartyNetwork _network;
        private readonly XboxProfiles _profiles;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly List<Player> _players = new List<Player>();
        private int _profilesVersion;
        private bool _hasLocalPlayer;
        private bool _changed;
        private bool _updating;

        /// <param name="owner">The PlayFab adapter's Party owner, which confirms the Xbox ID of each player.</param>
        /// <param name="network">The PlayFab adapter's Party network, whose players are the players of the
        /// session.</param>
        /// <param name="profiles">The profiles of XBOX services, which give the gamertag of a confirmed ID.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public PlayFabPlayerNames(PartyOwner owner, PartyNetwork network, XboxProfiles profiles)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            _profilesVersion = profiles.Version;
        }

        /// <inheritdoc />
        public event Action? NamesChanged;

        /// <inheritdoc />
        public bool TryGetGamertag(PlayerKey player, [MaybeNullWhen(false)] out string gamertag)
        {
            _thread.Verify();

            if (Find(player) is { IsConfirmed: true } found && _profiles.TryGetGamertag(found.XboxUserId, out gamertag))
            {
                return true;
            }

            gamertag = null;
            return false;
        }

        /// <inheritdoc />
        public bool TryGetXboxUserId(PlayerKey player, [MaybeNullWhen(false)] out string xboxUserId)
        {
            _thread.Verify();

            if (Find(player) is { IsConfirmed: true } found)
            {
                xboxUserId = found.XboxUserIdText;
                return true;
            }

            xboxUserId = null;
            return false;
        }

        /// <summary>
        /// Reads the players of the Party network and their confirmed IDs,
        /// moves the reads of XBOX services forward, and raises <see cref="NamesChanged"/>
        /// once when anything changed. Call it once a frame, after the PlayFab adapter's pump.
        /// </summary>
        /// <exception cref="InvalidOperationException">A handler of <see cref="NamesChanged"/> called it.</exception>
        public void Update()
        {
            _thread.Verify();

            if (_updating)
            {
                throw new InvalidOperationException("A handler of the names called their update.");
            }

            _updating = true;

            try
            {
                var state = _owner.State;

                if (state == PartyOwnerState.LocalPlayerReady)
                {
                    _hasLocalPlayer = true;
                    ReadPlayers();
                }
                else if (state == PartyOwnerState.NoLocalPlayer || state == PartyOwnerState.ShutDown)
                {
                    ForgetAccount();
                }

                // After the players, so a new confirmed ID starts its read in this frame.
                _profiles.Update();

                if (_profiles.Version != _profilesVersion)
                {
                    _profilesVersion = _profiles.Version;
                    _changed = true;
                }

                if (_changed)
                {
                    _changed = false;
                    NamesChanged?.Invoke();
                }
            }
            finally
            {
                _updating = false;
            }
        }

        // Finds a player of the network by its key. Allocates nothing.
        private Player? Find(PlayerKey player)
        {
            if (!PlayFabKeys.TryGetEntity(player, out var entity))
            {
                return null;
            }

            return FindEntity(entity);
        }

        private Player? FindEntity(in EntityId entity)
        {
            foreach (var player in _players)
            {
                if (player.Entity == entity)
                {
                    return player;
                }
            }

            return null;
        }

        // Follows the players of the network: each new confirmed ID
        // goes to the profiles once, and each player who left goes.
        private void ReadPlayers()
        {
            foreach (var player in _players)
            {
                player.IsInNetwork = false;
            }

            var count = _network.RemotePlayerCount;

            for (var index = 0; index < count; index++)
            {
                if (_network.GetRemotePlayer(index, out var remote).Failed)
                {
                    continue;
                }

                var player = FindEntity(remote.Entity);

                if (player is null)
                {
                    player = new Player(remote.Entity);
                    _players.Add(player);
                }

                player.IsInNetwork = true;

                if (!player.IsConfirmed
                    && _owner.TryGetVerifiedXboxUserId(remote.Entity, out var xboxUserId)
                    && xboxUserId.Value != 0)
                {
                    player.Confirm(xboxUserId.Value);
                    _profiles.Request(xboxUserId.Value);
                    _changed = true;
                }
            }

            for (var index = _players.Count - 1; index >= 0; index--)
            {
                if (!_players[index].IsInNetwork)
                {
                    _changed |= _players[index].IsConfirmed;
                    _players.RemoveAt(index);
                }
            }
        }

        // The local player left Party: the names that its account read go, once.
        private void ForgetAccount()
        {
            if (!_hasLocalPlayer)
            {
                return;
            }

            _hasLocalPlayer = false;

            foreach (var player in _players)
            {
                _changed |= player.IsConfirmed;
            }

            _players.Clear();
            _profiles.Clear();
        }

        /// <summary>One player of the Party network, and its confirmed Xbox ID once the PlayFab adapter confirmed
        /// it.</summary>
        private sealed class Player
        {
            public Player(in EntityId entity)
            {
                Entity = entity;
            }

            public EntityId Entity { get; }

            public bool IsInNetwork { get; set; }

            public bool IsConfirmed { get; private set; }

            public ulong XboxUserId { get; private set; }

            // The confirmed ID as a decimal number, made once. It names a player: never write it to a log.
            public string XboxUserIdText { get; private set; } = string.Empty;

            public void Confirm(ulong xboxUserId)
            {
                IsConfirmed = true;
                XboxUserId = xboxUserId;
                XboxUserIdText = xboxUserId.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
