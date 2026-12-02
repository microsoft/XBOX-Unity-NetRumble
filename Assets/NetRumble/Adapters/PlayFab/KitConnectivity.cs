// The device's connection for NetRumble, over the PlayFab adapter's connectivity gate: read once a second, with a
// change event. Ported from Godot NetRumble connectivity_service.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using UnityEngine;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The device's connection for NetRumble (<see cref="IConnectivity"/>), over the PlayFab adapter's one
    /// connectivity gate. So the menus, the online entry and the PlayFab adapter's Party network use one gate
    /// with one rule.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The rule.</b> The PlayFab adapter's gate says "offline" only when the platform's hint is sure: the
    /// network of the device is not ready, or the hint says that the device has no connection at all.
    /// In every other case, the player may try, and the online call reports its own failure. This
    /// adapter adds no rule of its own.
    /// </para>
    /// <para>
    /// <b>The rate.</b> Each read of the gate makes one object in Unity's GDK package, so the adapter
    /// reads it once a second, from its update, as the PlayFab adapter's Party network does. A change can come
    /// up to a second late. While the PlayFab adapter does not run, the status is Unknown, and the gate stays
    /// open.
    /// </para>
    /// <para>
    /// <b>The grace.</b> An established session ends only after some seconds of sure offline, so that
    /// a short drop does not end a match. The PlayFab adapter's Party network applies that grace, not this
    /// adapter, which only reads the gate.
    /// </para>
    /// <para>
    /// Call <see cref="Update"/> once a frame on the main thread, after the PlayFab adapter's pump.
    /// <see cref="IConnectivity.Changed"/> comes from it. The log says each change of the status.
    /// </para>
    /// </remarks>
    public sealed class KitConnectivity : IConnectivity
    {
        // One read a second, the rate at which the PlayFab adapter's Party network reads the same gate.
        private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);

        private readonly PlayFabRuntimeHost _playFab;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private ConnectivityStatus _status;
        private TimeSpan _nextRead;

        /// <param name="playFab">The host of the PlayFab adapter, whose gate this adapter reads.</param>
        public KitConnectivity(PlayFabRuntimeHost playFab)
            => _playFab = playFab ?? throw new ArgumentNullException(nameof(playFab));

        /// <inheritdoc />
        public event Action? Changed;

        /// <inheritdoc />
        public ConnectivityStatus Status => _status;

        /// <inheritdoc />
        public bool IsSurelyOffline
            => _status == ConnectivityStatus.NoNetwork || _status == ConnectivityStatus.NoInternet;

        /// <summary>Reads the gate once a second, and raises <see cref="Changed"/> when the status changed.</summary>
        /// <param name="now">The time since the game started, from a clock that never goes back.</param>
        public void Update(TimeSpan now)
        {
            _thread.Verify();

            if (now < _nextRead)
            {
                return;
            }

            _nextRead = now + ReadInterval;
            var status = _playFab.ReadConnectivity();

            if (status == _status)
            {
                return;
            }

            _status = status;
            Debug.Log($"NetRumble connectivity: the device's connection is now {status}.");
            Changed?.Invoke();
        }
    }
}
