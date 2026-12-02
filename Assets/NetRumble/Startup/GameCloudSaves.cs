// The cloud copy of the player's saves for the start-up: PlayFab user data when KitFeatures.PlayerData is on.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab;
using NetRumble.Game.Profile;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;

namespace NetRumble.Startup
{
    /// <summary>
    /// The cloud copy of the player's settings, match history and achievement counters for the start-up:
    /// PlayFab user data when NetRumble's settings asset turns <c>KitFeatures.PlayerData</c> on, and no copy otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The copy is off by default: the settings asset leaves the flag off,
    /// and the XBOX saves alone keep the player's data, as in Godot NetRumble.
    /// MonoGame NetRumble selects its PlayFab tier with a build property; NetRumble for Unity selects it with the
    /// flag of the feature in its one settings asset of the PlayFab adapter, so every build compiles the copy's code.
    /// </para>
    /// <para>
    /// The start writes its outcome line, and when the copy runs, each request of
    /// PlayFab and each step of the copy write theirs (<see cref="CloudSaveOutcomes"/>).
    /// Call <see cref="Update"/> once a frame on the main thread, after the PlayFab adapter's pump and the sign-in
    /// services.
    /// </para>
    /// </remarks>
    internal sealed class GameCloudSaves : IDisposable
    {
        private readonly PlayFabCloudSaves? _cloud;
        private readonly CloudSaveSync? _sync;

        private GameCloudSaves(PlayFabCloudSaves? cloud, CloudSaveSync? sync)
        {
            _cloud = cloud;
            _sync = sync;
        }

        /// <summary>
        /// Starts the cloud copy after the PlayFab adapter, the sign-in services and the stores of
        /// the player's saves that keep a copy, or no copy, and writes the line of the start.
        /// </summary>
        /// <param name="playFab">The host of the PlayFab adapter, after its start.</param>
        /// <param name="onlineSignIn">The player's sign-in to PlayFab, which the copy needs and never starts.</param>
        /// <param name="connectivity">The device's connection.</param>
        /// <param name="signedInPlayer">Gives the signed-in player of the game, or null.</param>
        /// <param name="saves">The stores of the player's saves that keep a copy,
        /// such as the settings, in the order of their reads.</param>
        public static GameCloudSaves Start(
            PlayFabRuntimeHost playFab,
            IOnlineSignIn onlineSignIn,
            IConnectivity connectivity,
            Func<PlatformUser?> signedInPlayer,
            IReadOnlyList<ICloudCopiedSave> saves)
        {
            var started = PlayFabCloudSaves.Start(playFab, onlineSignIn, connectivity, out var cloud);
            CloudSaveOutcomes.Started(started);

            if (cloud is null)
            {
                return new GameCloudSaves(null, null);
            }

            cloud.Ended += CloudSaveOutcomes.RequestEnded;
            var sync = new CloudSaveSync(cloud, onlineSignIn, signedInPlayer, saves);
            sync.CopyEnded += CloudSaveOutcomes.CopyEnded;
            return new GameCloudSaves(cloud, sync);
        }

        /// <summary>
        /// The main menu has opened for <paramref name="player"/>, after the loads of the settings and of the
        /// achievement counters, so the copy of this sign-in starts. Later calls for the same player do nothing.
        /// </summary>
        public void PlayerReady(PlatformUser player) => _sync?.Begin(player);

        /// <summary>
        /// Starts the next step of the copy, then moves the request of PlayFab forward,
        /// so a request starts in the frame that makes it.
        /// </summary>
        public void Update()
        {
            _sync?.Update();
            _cloud?.Update();
        }

        /// <summary>The end of the game: a request that runs goes on in PlayFab, and its answer is dropped.</summary>
        public void Dispose()
        {
            _sync?.Dispose();
            _cloud?.Dispose();
        }
    }
}
