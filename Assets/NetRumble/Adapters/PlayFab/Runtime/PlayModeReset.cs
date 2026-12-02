using UnityEngine;
using UnityEngine.Scripting;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Resets the static state of the runtime when Play Mode starts. With domain reload off, Unity keeps static fields,
    // event handlers and the player loop from the last session. A runtime that the last session did not finish shutting
    // down gets its shutdown here, before anything else of the PlayFab adapter runs. While it still waits for its
    // native work, it keeps the slot, so no second runtime can start, and ShutdownDrain goes on checking the work once
    // a frame.
    internal static class PlayModeReset
    {
        private const string StaleRuntimeMessage =
            "The last Play Mode session left a PlayFab adapter runtime that did not finish its shutdown. "
                + "The PlayFab adapter shuts it down now.";
        private const string StillWaitingMessage =
            "The PlayFab adapter runtime of the last Play Mode session still waits for its native work, "
                + "so a new runtime cannot start yet. "
                + "It keeps waiting once a frame, and KitRuntime.Create waits for it again.";

        // Unity calls it before the first scene loads,
        // also when domain reload is off. Preserve keeps it in stripped builds.
        [Preserve]
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            KitRuntime stale = RuntimeSlot.Live;
            if (stale != null)
            {
                UnityLogSink.WriteNow(LogLevel.Warning, StaleRuntimeMessage);
                _ = stale.Shutdown();
                if (stale.State == KitRuntimeState.ShuttingDown)
                {
                    UnityLogSink.WriteNow(LogLevel.Error, StillWaitingMessage);
                }
            }

            if (RuntimeSlot.Live == null)
            {
                HostHooks.Unsubscribe();
                ShutdownDrain.Stop();
                PlayerLoopStep.RemoveAll();
            }
        }
    }
}
