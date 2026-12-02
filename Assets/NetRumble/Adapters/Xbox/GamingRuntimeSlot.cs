// Keeps one owner of the Xbox Gaming Runtime per process, so a later session never
// starts it while an earlier owns it. MonoGame NetRumble keeps one start of the
// runtime in the process in GameRuntimeHost.cs.
#nullable enable

using System;
using NetRumble.Platform;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The one owner of the Xbox Gaming Runtime in the process: the <see cref="GamingRuntimeHost"/> that started
    /// the runtime and has not stopped it yet.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In the Editor, each Play Mode session makes a new host, and Unity's GDK package stops the runtime first
    /// when it starts it. So a second start would stop the runtime under the work of an earlier session. That
    /// work can outlive Play Mode: when the shutdown of the PlayFab adapter passes its time limit, the PlayFab adapter
    /// keeps waiting for its native work in Edit Mode, and that work still uses the runtime and its task queue. So a
    /// host starts the runtime only while the slot is free, and it frees the slot only after it has stopped the
    /// runtime.
    /// </para>
    /// <para>
    /// The start-up stops the runtime only after the PlayFab adapter has shut down with success and the XBOX user has
    /// closed its handle, and the host stops it only after every GDK call of the game has called back. So the host
    /// owns the runtime until all of them have ended. When the PlayFab adapter cannot confirm that its native work has
    /// ended, or a GDK call of the game never calls back, the runtime stays open, and the host owns it until the
    /// process ends.
    /// </para>
    /// <para>
    /// The slot is the only static state of NetRumble, as the PlayFab adapter keeps its own runtime in one static slot.
    /// It must outlive a Play Mode session, also when domain reload is off, so nothing empties it when Play Mode
    /// starts. In the Editor, a mark in Unity's SessionState also outlives a script reload. When a reload removes
    /// the code of a host that still owns the runtime, only the mark is left, and no later session in that Editor
    /// starts the runtime again.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal static class GamingRuntimeSlot
    {
        private const string OwnedByEarlierSession =
            "An earlier session still owns the Xbox Gaming Runtime, so this session does not start it again. "
                + "That session stops it when the PlayFab adapter "
            + "has ended its shutdown and its GDK calls have called back, and the log then says so: "
                + "play again after that. When its log said that it keeps "
            + "the runtime open, restart the Editor.";

#if UNITY_EDITOR
        private const string OwnerGoneAfterScriptReload =
            "A script reload removed the code of an earlier session while it still owned the Xbox Gaming Runtime, "
                + "so this session does not start the "
            + "runtime again. Restart the Editor to use the XBOX services.";

        // A key of Unity's SessionState. The Editor keeps the value until it quits, also across script reloads.
        private const string OwnedKey = "NetRumble.Adapters.Xbox.GamingRuntimeSlot.Owned";
#endif

        private static GamingRuntimeHost? s_owner;

        /// <summary>Tells whether a host may start the runtime now.</summary>
        /// <returns>
        /// Ok when no host owns the runtime. Failed while a host of an earlier session owns it, or, in the Editor,
        /// when a script reload removed the code of such a host. The raw detail says what to do.
        /// </returns>
        internal static PlatformResult CheckFree()
        {
            if (s_owner is not null)
            {
                return PlatformResult.Fail(PlatformStatus.Failed, OwnedByEarlierSession);
            }

#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool(OwnedKey, false))
            {
                return PlatformResult.Fail(PlatformStatus.Failed, OwnerGoneAfterScriptReload);
            }
#endif

            return PlatformResult.Ok();
        }

        /// <summary>
        /// Makes the host the owner of the runtime. Call it right after the host has started the runtime.
        /// </summary>
        /// <exception cref="InvalidOperationException">Another host owns the runtime.</exception>
        internal static void Take(GamingRuntimeHost host)
        {
            if (s_owner is not null && !ReferenceEquals(s_owner, host))
            {
                throw new InvalidOperationException(
                    "Another Gaming Runtime host owns the runtime. Check the slot before the start.");
            }

            s_owner = host;
#if UNITY_EDITOR
            UnityEditor.SessionState.SetBool(OwnedKey, true);
#endif
        }

        /// <summary>
        /// Frees the slot when the host owns it. Call it right after the host has stopped the runtime.
        /// </summary>
        internal static void Free(GamingRuntimeHost host)
        {
            if (!ReferenceEquals(s_owner, host))
            {
                return;
            }

            s_owner = null;
#if UNITY_EDITOR
            UnityEditor.SessionState.EraseBool(OwnedKey);
#endif
        }
    }
}
