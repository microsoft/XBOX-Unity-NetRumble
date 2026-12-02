using UnityEngine;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A component that creates a <see cref="KitRuntime"/> when it is enabled, and shuts it down when it is disabled.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use it in simple games instead of code that calls <see cref="KitRuntime.Create"/> and
    /// <see cref="KitRuntime.Shutdown"/>. The runtime pumps itself in Unity's player loop.
    /// Put the component on an object that lives as long as your game needs the PlayFab adapter,
    /// for example an object in your first scene that you keep with <c>Object.DontDestroyOnLoad</c>.
    /// </para>
    /// <para>
    /// Give it your settings asset and your GDK completion dispatcher,
    /// an asset of a class that derives from <see cref="GdkCompletionDispatcherAsset"/>.
    /// Without either one, the component creates no runtime, and the reason goes to the Unity console.
    /// The runtime keeps the dispatcher asset, and it calls it during its shutdown, also after Play Mode has stopped.
    /// </para>
    /// <para>
    /// Start the Xbox Gaming Runtime before the component is enabled.
    /// Stop it only after the runtime's <see cref="KitRuntime.State"/> is <see cref="KitRuntimeState.ShutDown"/>.
    /// When the start fails, the reason goes to the Unity console, and <see cref="Runtime"/> stays null.
    /// </para>
    /// <para>
    /// A listener or a subsystem may disable the component during the pump.
    /// Then the runtime shuts down right after the pump, in the same frame step.
    /// </para>
    /// </remarks>
    [AddComponentMenu(KitPackage.DisplayName + "/" + KitPackage.DisplayName + " Runtime")]
    [DisallowMultipleComponent]
    public sealed class KitRuntimeBehaviour : MonoBehaviour
    {
        [SerializeField]
        private KitSettings _settings;

        [SerializeField]
        private GdkCompletionDispatcherAsset _gdkCompletions;

        private KitRuntime _runtime;

        /// <summary>
        /// Gets the runtime, or null while the component is disabled or when the start failed.
        /// </summary>
        public KitRuntime Runtime => _runtime;

        private void OnEnable()
        {
            _ = KitRuntime.Create(_settings, _gdkCompletions, KitPumpMode.PlayerLoop, out _runtime);
        }

        private void OnDisable()
        {
            KitRuntime runtime = _runtime;
            _runtime = null;
            if (runtime != null)
            {
                runtime.RequestShutdown();
            }
        }
    }
}
