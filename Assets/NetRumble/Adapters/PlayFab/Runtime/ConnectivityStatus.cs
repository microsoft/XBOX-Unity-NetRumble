// What the platform's connectivity hint says about this device, as the PlayFab adapter's connectivity gate reads it.

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// What the platform's connectivity hint says about the device, as <see cref="ConnectivityGate"/> reads it.
    /// </summary>
    /// <remarks>
    /// The hint is about the whole device, not about PlayFab. A device that the hint calls online can still
    /// fail to reach PlayFab. Only <see cref="NoNetwork"/> and <see cref="NoInternet"/> count as offline.
    /// The gate fails open, so every other value lets the player try.
    /// </remarks>
    public enum ConnectivityStatus
    {
        /// <summary>
        /// The platform gave no answer, for example because the
        /// Gaming Runtime does not run. The gate lets the player try.
        /// </summary>
        Unknown = 0,

        /// <summary>
        /// The hint does not say that the device is offline. This includes local access only,
        /// and access that is limited or not known, because the hint is least sure in these cases.
        /// </summary>
        Online = 1,

        /// <summary>
        /// The network stack of the device is not ready. The device is offline.
        /// </summary>
        NoNetwork = 2,

        /// <summary>
        /// The hint says that the device has no connectivity at all. The device is offline.
        /// </summary>
        NoInternet = 3,
    }
}
