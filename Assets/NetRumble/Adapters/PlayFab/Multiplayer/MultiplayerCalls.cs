using System;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PFMultiplayer = global::PlayFab.Multiplayer;
using PFMultiplayerInterop = global::PlayFab.InteropWrapper.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Multiplayer
{
    // Every call that MultiplayerLibrary makes into the PlayFab SDK's Multiplayer API.
    // Each one runs inside its own profiler marker, so a measurement shows the SDK's garbage apart
    // from the PlayFab adapter's own. A call that throws gives SdkError with the HRESULT of the exception.
    // The API is the SDK's PlayFabMultiplayer class, in APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs. LoadNativeFile,
    // for MultiplayerFilePreload, uses one function of the SDK's lower layer, which needs no start of the library.
    internal static class MultiplayerCalls
    {
        // E_FAIL: a call threw an exception without a failure HRESULT.
        private const int CallFailed = unchecked((int)0x80004005);

        private static readonly ProfilerMarker IsInitializedMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.IsInitialized");
        private static readonly ProfilerMarker InitializeMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.Initialize");
        private static readonly ProfilerMarker UninitializeMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.Uninitialize");
        private static readonly ProfilerMarker LogLevelMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.LogLevel");
        private static readonly ProfilerMarker ProcessLobbyStateChangesMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.ProcessLobbyStateChanges");
        private static readonly ProfilerMarker ProcessMatchmakingStateChangesMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.ProcessMatchmakingStateChanges");
        private static readonly ProfilerMarker ErrorCodeMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayerErrorArgs.Code");
        private static readonly ProfilerMarker LoadNativeFileMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFMultiplayer.PFMultiplayerGetErrorMessage");

        // Loads the native file of the library with a call that needs no start: the SDK's text of the HRESULT S_OK.
        // The SDK calls the same function after a failed start (APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs,
        // line 1141), and every Multiplayer call of the SDK names the same native library,
        // "PlayFabMultiplayer" (Interop/PlayFabMultiplayer/PFMultiplayerLibNames.cs, line 6). IL2CPP loads a native
        // library at the first call into it and keeps it (libil2cpp os/LibraryLoader.cpp, LoadDynamicLibrary),
        // so the library's later start finds the file loaded. MultiplayerFilePreload calls it on its own thread.
        // It reads and writes no state of the PlayFab adapter, and the text that the SDK makes is the only garbage,
        // once.
        internal static KitResult LoadNativeFile()
        {
            LoadNativeFileMarker.Begin();
            try
            {
                _ = PFMultiplayerInterop.PFMultiplayer.PFMultiplayerGetErrorMessage(0);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                LoadNativeFileMarker.End();
            }

            return KitResult.Success;
        }

        // Tells whether the SDK's Multiplayer library runs:
        // started by the PlayFab adapter, by the game, or by an earlier session.
        [HotPath]
        internal static KitResult IsInitialized(out bool initialized)
        {
            initialized = false;
            IsInitializedMarker.Begin();
            try
            {
                initialized = PFMultiplayer.PlayFabMultiplayer.IsInitialized;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                IsInitializedMarker.End();
            }

            return KitResult.Success;
        }

        // Starts the library for a title. The SDK throws when the native start fails, after it raised OnError with
        // the HRESULT (PlayFabMultiplayer.cs, lines 1135-1143). A missing native library throws DllNotFoundException.
        [HotPath]
        internal static KitResult Initialize(string titleId)
        {
            InitializeMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.Initialize(titleId);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                InitializeMarker.End();
            }

            return KitResult.Success;
        }

        // Stops the library. The SDK reclaims every lobby object at once (PlayFabMultiplayer.cs, lines 1173-1187).
        [HotPath]
        internal static KitResult Uninitialize()
        {
            UninitializeMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.Uninitialize();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                UninitializeMarker.End();
            }

            return KitResult.Success;
        }

        // Turns the SDK's own log off. The SDK writes an error to the Unity console for each failure,
        // with a new string, and the PlayFab adapter reports each failure in its own log instead.
        // Initialize sets the level to Minimal, so call it after Initialize.
        [HotPath]
        internal static KitResult TurnSdkLogOff()
        {
            LogLevelMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.LogLevel = PFMultiplayer.LogLevelType.None;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                LogLevelMarker.End();
            }

            return KitResult.Success;
        }

        // Raises the SDK's lobby events for the state changes that arrived
        // since the last call (PlayFabMultiplayer.cs, lines 1204-1410).
        [HotPath]
        internal static KitResult ProcessLobbyStateChanges()
        {
            ProcessLobbyStateChangesMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.ProcessLobbyStateChanges();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ProcessLobbyStateChangesMarker.End();
            }

            return KitResult.Success;
        }

        // Raises the SDK's matchmaking events for the state changes that arrived since the last call. After the
        // completion event of a ticket, the SDK destroys that ticket (PlayFabMultiplayer.cs, lines 1427-1488).
        [HotPath]
        internal static KitResult ProcessMatchmakingStateChanges()
        {
            ProcessMatchmakingStateChangesMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.ProcessMatchmakingStateChanges();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ProcessMatchmakingStateChangesMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static int ReadErrorCode(PFMultiplayer.PlayFabMultiplayerErrorArgs args)
        {
            if (args == null)
            {
                return CallFailed;
            }

            ErrorCodeMarker.Begin();
            try
            {
                return args.Code;
            }
            finally
            {
                ErrorCodeMarker.End();
            }
        }

        [HotPath]
        internal static KitResult SdkFailure(int hresult) => KitResult.Failure(
            KitErrorCode.SdkError,
            hresult < 0 ? hresult : CallFailed,
            retryMayHelp: true);

        [HotPath]
        internal static KitResult Failure(Exception exception) =>
            KitResult.Failure(
                KitErrorCode.SdkError,
                exception.HResult < 0 ? exception.HResult : CallFailed,
                retryMayHelp: false);
    }
}
