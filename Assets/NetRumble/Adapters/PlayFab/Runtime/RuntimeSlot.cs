namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The one runtime of the process. Its field is the only static state of the lifecycle.
    // A runtime holds the slot from its start until its shutdown has ended, also while it waits for its native work.
    // So PlayModeReset never clears it: it shuts a runtime that the last Play Mode session left behind down instead.
    //
    // In the Editor, Unity's script reload lock goes with the slot: Claim locks the reload of the scripts,
    // and Release unlocks it. While a runtime holds the slot, a native callback can reach the scripts,
    // so Unity must not unload them. Unity 6000.3 Scripting API, EditorApplication.LockReloadAssemblies:
    // it "prevents loading of assemblies when it is inconvenient", and each lock "must be matched by
    // UnlockReloadAssemblies, otherwise scripts will never unload". The slot only changes from empty to full in
    // Claim and from full to empty in Release, so each lock gets exactly one unlock. Use it on the main thread only.
    internal static class RuntimeSlot
    {
        private static KitRuntime s_live;

        // The runtime that runs, or whose shutdown has not ended, or null.
        internal static KitRuntime Live => s_live;

        // Claims the empty slot. It fails with AlreadyExists when a runtime holds the slot.
        internal static KitResult Claim(KitRuntime runtime)
        {
            if (s_live != null)
            {
                return KitResult.Failure(KitErrorCode.AlreadyExists);
            }

            s_live = runtime;
#if UNITY_EDITOR
            global::UnityEditor.EditorApplication.LockReloadAssemblies();
#endif
            return KitResult.Success;
        }

        // Frees the slot when the runtime still holds it.
        internal static void Release(KitRuntime runtime)
        {
            if (!ReferenceEquals(s_live, runtime))
            {
                return;
            }

            s_live = null;
#if UNITY_EDITOR
            global::UnityEditor.EditorApplication.UnlockReloadAssemblies();
#endif
        }
    }
}
