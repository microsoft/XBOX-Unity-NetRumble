#if !UNITY_EDITOR
using UnityEngine.LowLevel;
#endif

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Moves a shutdown that waits for native work forward once a frame, until the shutdown ends.
    // Until then, the runtime keeps its ownership: its slot, its host hooks and, in the Editor, the script reload lock.
    // In the Editor, it runs from EditorApplication.update. That event runs in Play Mode and in Edit Mode,
    // so the wait goes on after Play Mode has stopped, and the reload lock is freed when the work ends.
    // Each step first calls the game's GDK completion dispatcher (KitRuntime.PollNativeWork). The game's own dispatch
    // stops with Play Mode, so this call is what lets a GDK callback run after Play Mode has stopped. In a player,
    // it runs as the PlayFab adapter's step in the player loop. The pump's step left the loop when the shutdown began.
    // Its handler is a static method. In a player, a static field keeps the delegate of the step alive.
    // PlayModeReset stops it after a Play Mode session that left it behind. Use it on the main thread only.
    internal static class ShutdownDrain
    {
#if !UNITY_EDITOR
        private static readonly PlayerLoopSystem.UpdateFunction Step = OnFrame;
#endif

        // Starts the checks once a frame. A second call changes nothing.
        internal static KitResult Start()
        {
#if UNITY_EDITOR
            global::UnityEditor.EditorApplication.update -= OnFrame;
            global::UnityEditor.EditorApplication.update += OnFrame;
            return KitResult.Success;
#else
            PlayerLoopStep.Remove(Step);
            return PlayerLoopStep.Insert(Step);
#endif
        }

        internal static void Stop()
        {
#if UNITY_EDITOR
            global::UnityEditor.EditorApplication.update -= OnFrame;
#else
            PlayerLoopStep.Remove(Step);
#endif
        }

        private static void OnFrame()
        {
            KitRuntime live = RuntimeSlot.Live;
            if (live != null)
            {
                live.ContinueShutdown();
            }
        }
    }
}
