// The PlayFab adapter's one connectivity gate. It reads the platform's connectivity hint through Unity's GDK package,
// and it says "offline" only when the hint is sure, so that a wrong hint never locks a player out of online play.

using System;
using Unity.Profiling;
using Gdk = global::Unity.XGamingRuntime;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The one connectivity gate of online play. It reads the platform's connectivity hint, and it fails open.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Check the gate before each kind of online play, for example before your game hosts or joins a match.
    /// <see cref="KitRuntime.Connectivity"/> gives the gate of the runtime,
    /// so the whole game uses one gate with one rule. The <see cref="Networking.PartyNetwork"/> of
    /// the PlayFab adapter uses the same gate before it creates or joins a network, and while it is in a network.
    /// </para>
    /// <para>
    /// The gate reads the hint of the Gaming Runtime through Unity's GDK package
    /// (<c>XNetworkingGetConnectivityHint</c>). The hint is about the whole device, and the GDK calls it a hint,
    /// not a test that a server can be reached. So the gate says "offline" only when the hint is sure: the network
    /// stack is not ready, or the hint says that the device has no connectivity at all. In every other case, also
    /// when the platform gives no answer, the gate lets the player try, and the online call reports its own failure.
    /// A false "offline" would lock a player with a working connection out of online play. A false "online" costs one
    /// failed attempt, which the game must handle anyway. Godot NetRumble and MonoGame NetRumble use the same rule.
    /// </para>
    /// <para>
    /// Each read asks the Gaming Runtime again, so the answer is always current.
    /// Unity's GDK package makes a new object for each read, so read the gate at control
    /// points and at a low rate, never each frame. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class ConnectivityGate
    {
        private static readonly ProfilerMarker HintMarker =
            new ProfilerMarker(KitMarkerNames.Gdk + "XNetworkingGetConnectivityHint");

        // The runtime makes the one gate at start-up, so that every feature and the game share it.
        internal ConnectivityGate()
        {
        }

        /// <summary>
        /// Tells whether a status counts as offline.
        /// </summary>
        /// <param name="status">The status.</param>
        /// <returns>
        /// True for <see cref="ConnectivityStatus.NoNetwork"/> and <see cref="ConnectivityStatus.NoInternet"/>.
        /// </returns>
        [HotPath]
        public static bool IsOffline(ConnectivityStatus status) =>
            status == ConnectivityStatus.NoNetwork || status == ConnectivityStatus.NoInternet;

        /// <summary>
        /// Reads the platform's connectivity hint now.
        /// </summary>
        /// <returns>
        /// The status. <see cref="ConnectivityStatus.Unknown"/> when the platform gives no answer,
        /// for example because the Gaming Runtime does not run or this computer has no Gaming Runtime.
        /// </returns>
        /// <remarks>
        /// Unity's GDK package makes a new object for each read.
        /// A measurement shows that garbage apart from the PlayFab adapter's.
        /// </remarks>
        [HotPath]
        public ConnectivityStatus ReadStatus()
        {
            HintMarker.Begin();
            try
            {
                int hresult = Gdk.SDK.XNetworkingGetConnectivityHint(out Gdk.XNetworkingConnectivityHint hint);
                if (hresult < 0 || hint is null)
                {
                    return ConnectivityStatus.Unknown;
                }

                return ToStatus(hint.NetworkInitialized, hint.ConnectivityLevel);
            }
            catch (DllNotFoundException)
            {
                // The Gaming Runtime library is not on this computer, so the platform cannot answer.
                return ConnectivityStatus.Unknown;
            }
            catch (EntryPointNotFoundException)
            {
                return ConnectivityStatus.Unknown;
            }
            finally
            {
                HintMarker.End();
            }
        }

        /// <summary>
        /// The gate: checks the connectivity hint now, before online play starts.
        /// </summary>
        /// <returns>
        /// Success, unless the hint is sure that the device is offline.
        /// Then <see cref="KitErrorCode.Offline"/>, and a retry may help when the connection comes back.
        /// </returns>
        /// <remarks>
        /// Read <see cref="ReadStatus"/> when you need to tell the player which kind of offline it is.
        /// </remarks>
        [HotPath]
        public KitResult CheckOnlinePlay() => IsOffline(ReadStatus())
            ? KitResult.Failure(KitErrorCode.Offline)
            : KitResult.Success;

        // The rule of the gate: offline only when the network stack is not ready, or when the level of
        // the hint is "none". An unknown level, local access only and limited access let the player try.
        [HotPath]
        private static ConnectivityStatus ToStatus(bool networkInitialized, Gdk.XNetworkingConnectivityLevelHint level)
        {
            if (!networkInitialized)
            {
                return ConnectivityStatus.NoNetwork;
            }

            return level == Gdk.XNetworkingConnectivityLevelHint.None
                ? ConnectivityStatus.NoInternet
                : ConnectivityStatus.Online;
        }
    }
}
