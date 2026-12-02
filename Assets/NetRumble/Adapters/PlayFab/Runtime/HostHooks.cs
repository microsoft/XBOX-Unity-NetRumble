using UnityEngine;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Connects the live runtime to the events of its host. The runtime subscribes when it claims the slot,
    // and it unsubscribes when its shutdown has ended. Each handler is a static method,
    // so Subscribe can never add it twice, and PlayModeReset can remove it after a
    // Play Mode session that ended without a shutdown. Use it on the main thread only.
    //
    // What Unity offers, from the Unity 6000.3 Scripting API and Manual:
    // - Application.wantsToQuit, in a player: "Returns false and the quit process cancels."
    //   The Editor ignores its return value when Play Mode stops, and it ignores Application.Quit.
    //   So the Editor uses EditorApplication.wantsToQuit: "Return false and quit process will cancel."
    //   Unity asks the handlers one at a time, and it stops at the first one that refuses. In a player, the order is
    //   the order in which they subscribed (UnityCsReference: Application.Internal_ApplicationWantsToQuit walks the
    //   invocation list; EditorApplication.Internal_EditorApplicationWantsToQuit walks its handlers the same way).
    // - Application.quitting: raised "when the quitting process cannot be cancelled", and when Play Mode
    //   stops in the Editor. It is not raised when the player is forced to quit, or when it crashes.
    // - AssemblyReloadEvents.beforeAssemblyReload: raised just before Unity reloads the scripts.
    //   It cannot hold the reload back. RuntimeSlot holds Unity's script reload lock for that,
    //   so this handler runs with a live runtime only on a reload path that does not honor the lock.
    // - Unity reloads the scripts when Play Mode starts and when scripts change, not when Play Mode stops
    //   (Manual: "Details of disabling domain and scene reload" and "Enter Play mode with domain reload disabled").
    //   So after Play Mode stops, ShutdownDrain waits for native work in Edit Mode, while the reload lock holds.
    internal static class HostHooks
    {
#if UNITY_EDITOR
        private const string PlayModeStoppedMessage =
            "Play Mode stopped, but native work of the PlayFab adapter still runs. "
                + "The PlayFab adapter keeps waiting for it in Edit Mode, and Unity reloads the scripts only after the "
                + "work ends.";
        private const string ScriptsReloadMessage =
            "Unity reloads the scripts, but native work of the PlayFab adapter still runs. "
                + "A late native callback can reach code that is gone. Restart the Editor if it stops responding.";
        private const string EditorQuitsMessage =
            "The Editor quits, but native work of the PlayFab adapter still runs. "
                + "A late native callback can reach code that is gone.";
        private const string EditorMayQuitMessage =
            "The PlayFab adapter has ended its native work. You can quit the Editor now.";
        private const string EditorQuitWaitPassedMessage =
            "KitRuntime.QuitWaitLimitSeconds passed, but native work of the PlayFab adapter still runs. "
                + "The PlayFab adapter no longer holds back a quit of the Editor. "
                + "A late native callback can reach code that is gone.";
#else
        private const string PlayerQuitsMessage =
            "The game quits, but native work of the PlayFab adapter still runs. "
                + "A late native callback can reach code that is gone.";
        private const string PlayerQuitWaitPassedMessage =
            "KitRuntime.QuitWaitLimitSeconds passed, but native work of the PlayFab adapter still runs. "
                + "The PlayFab adapter lets the quit go on. A late native callback can reach code that is gone.";
#endif

        internal static void Subscribe()
        {
            Unsubscribe();
#if UNITY_EDITOR
            Application.quitting += OnPlayModeStopping;
            global::UnityEditor.EditorApplication.wantsToQuit += OnWantsToQuit;
            global::UnityEditor.EditorApplication.quitting += OnEditorQuitting;
            global::UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += OnScriptsReloading;
#else
            Application.wantsToQuit += OnWantsToQuit;
            Application.quitting += OnPlayerQuitting;
#endif
        }

        internal static void Unsubscribe()
        {
#if UNITY_EDITOR
            Application.quitting -= OnPlayModeStopping;
            global::UnityEditor.EditorApplication.wantsToQuit -= OnWantsToQuit;
            global::UnityEditor.EditorApplication.quitting -= OnEditorQuitting;
            global::UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= OnScriptsReloading;
#else
            Application.wantsToQuit -= OnWantsToQuit;
            Application.quitting -= OnPlayerQuitting;
#endif
        }

        // Gives back a quit that the runtime held back, after its native work has ended.
        internal static void QuitAfterNativeWork()
        {
#if UNITY_EDITOR
            // The Editor quits only when the developer asks again,
            // so its own quit steps run, such as the prompt to save changed scenes.
            UnityLogSink.WriteNow(LogLevel.Warning, EditorMayQuitMessage);
#else
            Application.Quit();
#endif
        }

        // Gives back a quit that the runtime held back for
        // KitRuntime.QuitWaitLimitSeconds, although its native work still runs.
        internal static void QuitDespiteNativeWork()
        {
#if UNITY_EDITOR
            UnityLogSink.WriteNow(LogLevel.Error, EditorQuitWaitPassedMessage);
#else
            UnityLogSink.WriteNow(LogLevel.Error, PlayerQuitWaitPassedMessage);
            Application.Quit();
#endif
        }

        private static bool OnWantsToQuit()
        {
            KitRuntime live = RuntimeSlot.Live;
            if (live == null)
            {
                return true;
            }

            live.PrepareForQuit();
            return live.MayQuit;
        }

#if UNITY_EDITOR
        private static void OnPlayModeStopping() => ShutDownLive(LogLevel.Warning, PlayModeStoppedMessage);

        private static void OnEditorQuitting() => ShutDownLive(LogLevel.Error, EditorQuitsMessage);

        private static void OnScriptsReloading() => ShutDownLive(LogLevel.Error, ScriptsReloadMessage);
#else
        private static void OnPlayerQuitting() => ShutDownLive(LogLevel.Error, PlayerQuitsMessage);
#endif

        // The shutdown logs its own outcome. The message says what native work that still runs means for this event.
        private static void ShutDownLive(LogLevel level, string stillRunningMessage)
        {
            KitRuntime live = RuntimeSlot.Live;
            if (live != null)
            {
                live.ShutdownForHost(level, stillRunningMessage);
            }
        }
    }
}
