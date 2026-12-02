using System;
using Unity.Profiling;
using Gdk = global::Unity.XGamingRuntime;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Checks that the game has started the Xbox Gaming Runtime. The PlayFab adapter never starts or stops it,
    // because the game owns it. Neither the PlayFab SDK nor Unity's GDK package can tell whether the runtime runs.
    // They only start and stop it: the SDK's PlayFabAPI/APIs/XGameRuntime.cs, lines 38 and 58, and the GDK package's
    // Runtime/XGameRuntimeInit.cs, lines 43 and 125. XGameRuntimeIsFeatureAvailable needs a running runtime first (the
    // GDK header XGameRuntimeFeature.h, line 40). So the check makes the narrowest call that the runtime must answer:
    // XGameGetXboxTitleId (the GDK package's Runtime/XGame.cs, line 10), which only reads the title ID
    // of the game's configuration. E_GAMERUNTIME_NOT_INITIALIZED means that the runtime does not run.
    // Every other answer comes from a running runtime, also an error such as a configuration without an Xbox title ID.
    internal static class GamingRuntimeCheck
    {
        private static readonly ProfilerMarker TitleIdMarker =
            new ProfilerMarker(KitMarkerNames.Gdk + "XGameGetXboxTitleId");

        internal static KitResult CheckRunning()
        {
            int hresult = ReadTitleIdResult();
            if (hresult == Gdk.HR.E_GAMERUNTIME_NOT_INITIALIZED || hresult == Gdk.HR.E_GAMERUNTIME_DLL_NOT_FOUND)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, hresult, retryMayHelp: true);
            }

            return KitResult.Success;
        }

        private static int ReadTitleIdResult()
        {
            TitleIdMarker.Begin();
            try
            {
                return Gdk.SDK.XGameGetXboxTitleId(out uint _);
            }
            catch (DllNotFoundException)
            {
                // The Gaming Runtime library is not on this computer.
                return Gdk.HR.E_GAMERUNTIME_DLL_NOT_FOUND;
            }
            catch (EntryPointNotFoundException)
            {
                return Gdk.HR.E_GAMERUNTIME_DLL_NOT_FOUND;
            }
            finally
            {
                TitleIdMarker.End();
            }
        }
    }
}
