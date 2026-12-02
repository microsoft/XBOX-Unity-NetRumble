// Tells the host of the Xbox Gaming Runtime whether a runtime of the PlayFab adapter still holds the process.
#nullable enable

using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.Xbox;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// Tells <see cref="GamingRuntimeHost"/> whether a runtime of the PlayFab adapter holds the process,
    /// so that the host neither starts nor stops the Xbox Gaming Runtime under it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A runtime of the PlayFab adapter holds the process from the start of <c>KitRuntime.Create</c> until its shutdown
    /// has ended, also while it waits for its native work after Play Mode, in a later Play Mode session,
    /// and after a failed create. While it does, it can still get callbacks through the Gaming Runtime.
    /// The PlayFab adapter asks the game to start and to stop the Gaming Runtime only while no runtime holds the
    /// process, and <c>KitRuntime.TryGetLiveRuntimeState</c> tells that, also to code that has no runtime object.
    /// </para>
    /// <para>
    /// The PlayFab adapter sees only the runtimes of the scripts that Unity has loaded now.
    /// After a script reload that did not honor the reload lock, it sees no runtime,
    /// although PlayFab services of the old one can stay started. The host's own mark in Unity's
    /// SessionState covers that case. The question allocates nothing. Ask it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class PlayFabAdapterRuntimes : IGamingRuntimeHolder
    {
        /// <inheritdoc />
        public bool HoldsRuntime => KitRuntime.TryGetLiveRuntimeState(out _);
    }
}
