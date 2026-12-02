using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.CloudSaves
{
    // Every call that the player data makes into the PlayFab SDK, and every read of an SDK result.
    // They are the calls of MonoGame NetRumble's cloud tier of the saves at ff49202
    // (src/NetRumble.Platform.PlayFab/PlayFabGameSaveService.cs, lines 79-91 and 113-119): /Client/UpdateUserData
    // with one key and its value, and /Client/GetUserData with one key. The SDK has both calls on every platform:
    // the GDK 260404 header PFPlayerDataManagement.h declares PFPlayerDataManagementClientGetUserDataAsync (line 153)
    // and PFPlayerDataManagementClientUpdateUserDataAsync (line 496) outside its platform blocks, and the SDK offers
    // them on PFPlayerEntity with no condition (PlayFabAPI/APIs/PlayFabServices/Generated/PFPlayerDataManagement.cs,
    // lines 65 and 194). Each call runs inside its own profiler marker, so a measurement shows the SDK's garbage
    // apart from the PlayFab adapter's own. A call that throws gives SdkError with the HRESULT of the exception.
    // A failure that PlayFab reports keeps its HRESULT. The PlayFab adapter cannot tell from each HRESULT whether a
    // retry helps, so these failures say that a retry may help, except those that a retry does not fix: the title
    // blocks the call for game clients, or the title's limits refuse the data. Use it on the main thread only.
    internal sealed class UserDataCalls
    {
        // E_UNEXPECTED: the SDK reported success without its data.
        private const int MissingData = unchecked((int)0x8000FFFF);

        // E_FAIL: a call threw an exception without a failure HRESULT.
        private const int CallFailed = unchecked((int)0x80004005);

        // E_PF_API_NOT_ENABLED_FOR_GAME_CLIENT_ACCESS in the GDK 260404 header PFErrors.h, line 115.
        private const int ClientAccessNotEnabled = unchecked((int)0x89235472);

        // E_PF_KEY_LENGTH_EXCEEDED, E_PF_DATA_LENGTH_EXCEEDED and E_PF_TOO_MANY_KEYS in PFErrors.h, lines 167-169, and
        // E_PF_TOTAL_DATA_SIZE_EXCEEDED, line 208: the title's limits refuse the data, so the same write fails again.
        private const int KeyLengthExceeded = unchecked((int)0x892354A7);
        private const int DataLengthExceeded = unchecked((int)0x892354A8);
        private const int TooManyKeys = unchecked((int)0x892354A9);
        private const int TotalDataSizeExceeded = unchecked((int)0x892354D0);

        private static readonly ProfilerMarker ReadResultMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFResult.Result");
        private static readonly ProfilerMarker WriteMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFPlayerEntity.PlayerDataManagementClientUpdateUserDataAsync");
        private static readonly ProfilerMarker ReadMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFPlayerEntity.PlayerDataManagementClientGetUserDataAsync");

        // The request of a read names exactly one key, so the same array serves each read.
        // The SDK copies the request into native memory before the call returns
        // (InteropWrapper/PlayFabServices/Generated/PFPlayerDataManagement.cs,
        // lines 204-206), so the array is free again at once.
        private readonly string[] _keys = new string[1];

        // The one key and value of a write, which CreateDataMap copies into the map that the SDK takes.
        private readonly KeyValuePair<string, string>[] _pair = new KeyValuePair<string, string>[1];

        // Starts the write of one key of the player's user data.
        // PlayFab keeps the key as private, its default, because the request names no permission.
        [HotPath]
        internal KitResult Write(
            PF.PFPlayerEntity entity,
            string key,
            string value,
            out Task<PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult>> task)
        {
            task = null;
            var request = new PF.PFPlayerDataManagementClientUpdateUserDataRequest { Data = CreateDataMap(key, value) };
            WriteMarker.Begin();
            try
            {
                task = entity.PlayerDataManagementClientUpdateUserDataAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                WriteMarker.End();
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
        }

        // Starts the read of one key of the player's user data.
        // The request names no player, so PlayFab reads the data of the player who calls.
        [HotPath]
        internal KitResult Read(
            PF.PFPlayerEntity entity,
            string key,
            out Task<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>> task)
        {
            task = null;
            _keys[0] = key;
            var request = new PF.PFPlayerDataManagementGetUserDataRequest { Keys = _keys };
            ReadMarker.Begin();
            try
            {
                task = entity.PlayerDataManagementClientGetUserDataAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                ReadMarker.End();
                _keys[0] = null;
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
        }

        // Reads the outcome of a finished write.
        [HotPath]
        internal static KitResult ReadWrite(PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult> result)
        {
            if (result is null)
            {
                return KitResult.Failure(KitErrorCode.SdkError, MissingData, retryMayHelp: true);
            }

            int hresult;
            ReadResultMarker.Begin();
            try
            {
                hresult = result.HResult;
            }
            finally
            {
                ReadResultMarker.End();
            }

            return hresult < 0 ? ServiceFailure(hresult) : KitResult.Success;
        }

        // Copies the text of the asked key out of a finished read into the game's value.
        // An answer without the key leaves the value empty, and Exists false: the player never wrote the key.
        // The SDK built the map of the answer in its callback, before this read
        // (APIs/PlayFabServices/Generated/PFPlayerDataManagementTypes.cs, line 279). The PlayFab adapter reads it with
        // the map's own enumerator, a struct, and compares each key itself, so the read allocates nothing.
        [HotPath]
        internal static KitResult ReadValue(
            PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult> result,
            UserDataValue value)
        {
            if (result is null)
            {
                return KitResult.Failure(KitErrorCode.SdkError, MissingData, retryMayHelp: true);
            }

            int hresult;
            Dictionary<string, PF.PFUserDataRecord> data;
            ReadResultMarker.Begin();
            try
            {
                hresult = result.HResult;
                data = hresult < 0 ? null : result.Result.Data;
            }
            finally
            {
                ReadResultMarker.End();
            }

            if (hresult < 0)
            {
                return ServiceFailure(hresult);
            }

            value.Clear();
            if (data is null)
            {
                return KitResult.Success;
            }

            string key = value.Key;
            foreach (KeyValuePair<string, PF.PFUserDataRecord> entry in data)
            {
                if (string.Equals(entry.Key, key))
                {
                    return value.Fill(entry.Value.Value);
                }
            }

            return KitResult.Success;
        }

        // Creates the map of one key and its value that a write gives the SDK. The SDK takes the data of an update only
        // as a Dictionary<string, string> (APIs/PlayFabServices/Generated/PFPlayerDataManagementTypes.cs, line 433).
        // A Dictionary can grow, and the allocation gate cannot prove that a reused one never grows. So each write
        // creates its own map, and this method's name says so. The SDK copies the map into native memory before its
        // call returns (InteropWrapper/WrapperHelpers.cs, lines 147-162), so the adapter keeps no reference to it.
        private Dictionary<string, string> CreateDataMap(string key, string value)
        {
            _pair[0] = new KeyValuePair<string, string>(key, value);
            var map = new Dictionary<string, string>(_pair);
            _pair[0] = default;
            return map;
        }

        // A failure that PlayFab reported for a write or a read.
        private static KitResult ServiceFailure(int hresult)
        {
            switch (hresult)
            {
                case ClientAccessNotEnabled:
                    return KitResult.Failure(KitErrorCode.ClientAccessDenied, hresult, retryMayHelp: false);
                case KeyLengthExceeded:
                case DataLengthExceeded:
                case TooManyKeys:
                case TotalDataSizeExceeded:
                    return KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: false);
                default:
                    return KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: true);
            }
        }

        private static KitResult Failure(Exception exception) =>
            KitResult.Failure(
                KitErrorCode.SdkError,
                exception.HResult < 0 ? exception.HResult : CallFailed,
                retryMayHelp: false);
    }
}