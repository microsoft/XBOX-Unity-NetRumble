// What the platform says about the device's connection, and when it changes. Every online entry and session reads it.
// Ported from Godot NetRumble connectivity_service.gd and net_manager.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>What the platform says about the device's connection.</summary>
    /// <remarks>
    /// The platform gives a hint about the whole device. It is not a test that a service can be
    /// reached. So only <see cref="NoNetwork"/> and <see cref="NoInternet"/> count as offline. Every
    /// other value lets the player try, and the online call reports its own failure. Zero is
    /// <see cref="Unknown"/>, so an unset value lets the player try too.
    /// </remarks>
    public enum ConnectivityStatus : byte
    {
        /// <summary>
        /// The platform gave no answer, for example because the services under the seam do not run. The player may try.
        /// </summary>
        Unknown = 0,

        /// <summary>
        /// The platform does not say that the device is offline. This includes local access and
        /// limited access, because the hint is least sure in these cases. The player may try.
        /// </summary>
        Online = 1,

        /// <summary>The network of the device is not ready. The device is offline.</summary>
        NoNetwork = 2,

        /// <summary>The device has no connection at all. The device is offline.</summary>
        NoInternet = 3,
    }

    /// <summary>
    /// NetRumble's seam for the device's connection: one gate for every online entry and every online
    /// session, which says "offline" only when the platform is sure.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter will implement it over the connectivity gate of
    /// the PlayFab adapter, so the game, the PlayFab adapter's Party network and the menus use one gate with one rule.
    /// </para>
    /// <para>
    /// <b>Fail open.</b> A false "offline" would lock a player with a working connection out of online
    /// play. A false "online" costs one failed attempt, which the game handles anyway. So the gate says
    /// "offline" only for <see cref="ConnectivityStatus.NoNetwork"/> and
    /// <see cref="ConnectivityStatus.NoInternet"/>.
    /// </para>
    /// <para>
    /// <b>How the game uses it.</b> An online entry reads the gate before any other work, and it refuses
    /// a device that is surely offline. An opening that is still under way, such as a host or a join
    /// that has not reached its lobby, ends at once when the device becomes surely offline. An
    /// established session does not end at once: it gets a grace of a few seconds, which the Party
    /// network applies, so that a short drop does not end a match.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Read every member on the game's main thread. The adapter raises
    /// <see cref="Changed"/> there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IConnectivity
    {
        /// <summary>The latest status that the adapter read. Allocates nothing.</summary>
        ConnectivityStatus Status { get; }

        /// <summary>
        /// True only when <see cref="Status"/> is <see cref="ConnectivityStatus.NoNetwork"/> or
        /// <see cref="ConnectivityStatus.NoInternet"/>: the platform is sure that the device is offline.
        /// </summary>
        bool IsSurelyOffline { get; }

        /// <summary>
        /// <see cref="Status"/> changed. Raised once for each change, from the adapter's update. Read the
        /// status again in the handler.
        /// </summary>
        event Action? Changed;
    }
}
