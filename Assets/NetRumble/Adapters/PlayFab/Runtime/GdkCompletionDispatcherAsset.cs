using UnityEngine;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A GDK completion dispatcher that is an asset,
    /// so that the <see cref="KitRuntimeBehaviour"/> component can reference it.
    /// </summary>
    /// <remarks>
    /// Derive a class from it in your game, and create one asset of that class in your project.
    /// The asset stays valid after Play Mode stops, so the runtime can still call it while its
    /// shutdown waits in Edit Mode. <see cref="IGdkCompletionDispatcher"/> gives the rules.
    /// </remarks>
    public abstract class GdkCompletionDispatcherAsset : ScriptableObject, IGdkCompletionDispatcher
    {
        /// <summary>
        /// Runs the GDK completion callbacks that are ready now. It never waits.
        /// </summary>
        public abstract void DispatchReadyCompletions();
    }
}
