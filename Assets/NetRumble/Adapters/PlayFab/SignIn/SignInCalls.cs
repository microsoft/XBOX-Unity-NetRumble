using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using Gdk = global::Unity.XGamingRuntime;
using PF = global::PlayFab;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    // Every call that the sign-in makes into the PlayFab SDK and into Unity's GDK package, and every read of an SDK
    // result. Each one runs inside its own profiler marker, so a measurement shows the garbage of the SDK and of the
    // GDK package apart from the PlayFab adapter's own. A call that throws gives SdkError with the HRESULT of the
    // exception. A failure that PlayFab reports gives SdkError with its HRESULT. The PlayFab adapter cannot tell from
    // each HRESULT whether a retry helps, so these failures say that a retry may help. One answer is known:
    // a sign-in that found no account, and could create none, gives NotFound, which a retry does not change.
    // The SDK has its Xbox sign-in only with MICROSOFT_GDK_SUPPORT, which Unity's GDK tools set when "Build
    // for GDK" is on (the SDK's PlayFabAPI/APIs/PlayFabCore/PFAuthentication.cs, lines 37-52 and 185-208,
    // and PFAuthenticationTypes.cs, lines 4 and 77). Without it, the Xbox calls here return FeatureUnavailable,
    // so the PlayFab adapter compiles in every project. An Xbox sign-in and its refresh ask PlayFab to create a missing
    // account only when the game's AccountCreation allows it.
    internal static class SignInCalls
    {
        // E_UNEXPECTED: the SDK reported success without its data.
        private const int MissingData = unchecked((int)0x8000FFFF);

        // E_FAIL: a call threw an exception without a failure HRESULT.
        private const int CallFailed = unchecked((int)0x80004005);

        // E_PF_ACCOUNT_NOT_FOUND in the GDK 260404 header PFErrors.h, line 35.
        // PlayFab answers it when the user has no account in the title and the request does not ask PlayFab
        // to create one (the SDK's PlayFabAPI/APIs/PlayFabCore/PFAuthenticationTypes.cs, lines 13-18).
        private const int AccountNotFound = unchecked((int)0x89235422);

        private static readonly ProfilerMarker XUserGetIdMarker = new ProfilerMarker(KitMarkerNames.Gdk + "XUserGetId");
        private static readonly ProfilerMarker SandboxIdMarker =
            new ProfilerMarker(KitMarkerNames.Gdk + "XSystemGetXboxLiveSandboxId");
        private static readonly ProfilerMarker ReadResultMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFResult.Result");
        private static readonly ProfilerMarker GetEntityKeyMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.GetEntityKey");
        private static readonly ProfilerMarker DisposeEntityMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.Dispose");
        private static readonly ProfilerMarker GetTitlePlayersMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.AccountManagementGetTitlePlayersFromXboxLiveIDsAsync");
        private static readonly ProfilerMarker SetDisplayNameMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFEntity.AccountManagementSetDisplayNameAsync");
#if MICROSOFT_GDK_SUPPORT
        private static readonly ProfilerMarker SignInWithXboxUserMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFServiceConfig.AuthenticationLoginWithXUserAsync");
        private static readonly ProfilerMarker RefreshWithXboxUserMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFPlayerEntity.AuthenticationReLoginWithXUserAsync");
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly ProfilerMarker AddUserMarker = new ProfilerMarker(KitMarkerNames.Gdk + "XUserAddAsync");
        private static readonly ProfilerMarker CloseUserMarker =
            new ProfilerMarker(KitMarkerNames.Gdk + "XUserCloseHandle");
        private static readonly ProfilerMarker GetGamertagMarker =
            new ProfilerMarker(KitMarkerNames.Gdk + "XUserGetGamertag");
#endif

        // Success when this build has the SDK's Xbox sign-in, and FeatureUnavailable when "Build for GDK" is off.
        [HotPath]
        internal static KitResult CheckXboxSignInBuilt()
        {
#if MICROSOFT_GDK_SUPPORT
            return KitResult.Success;
#else
            return KitResult.Failure(KitErrorCode.FeatureUnavailable);
#endif
        }

        [HotPath]
        internal static KitResult GetXboxUserId(XUserHandle user, out XboxUserId xboxUserId)
        {
            xboxUserId = default;
            int hresult;
            ulong xuid;
            XUserGetIdMarker.Begin();
            try
            {
                hresult = Gdk.SDK.XUserGetId(user, out xuid);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                XUserGetIdMarker.End();
            }

            return hresult < 0 ? SdkFailure(hresult) : XboxUserId.FromValue(xuid, out xboxUserId);
        }

        // The SDK duplicates the user handle when the call starts (the public PlayFab C SDK,
        // PlayFab/PlayFabCSdk at 1d292fe, Source/PlayFabCore/Source/Authentication/PFAuthentication_Xbox.cpp,
        // line 163).
        [HotPath]
        internal static KitResult SignInWithXboxUser(
            PF.PFServiceConfig serviceConfig,
            XUserHandle user,
            AccountCreation accountCreation,
            out Task<PF.PFResult<PF.PFPlayerEntity>> task)
        {
            task = null;
#if MICROSOFT_GDK_SUPPORT
            SignInWithXboxUserMarker.Begin();
            try
            {
                var request = new PF.PFAuthenticationLoginWithXUserRequest { CreateAccount =
                    CreatesAccount(accountCreation), UserHandle = user.Handle };
                task = serviceConfig.AuthenticationLoginWithXUserAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                SignInWithXboxUserMarker.End();
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
#else
            return KitResult.Failure(KitErrorCode.FeatureUnavailable);
#endif
        }

        // The SDK signs the same entity in again with the user, and it replaces the entity token in place.
        // The refresh asks for the account creation of the sign-in,
        // so it never creates an account that the sign-in could not create.
        [HotPath]
        internal static KitResult RefreshWithXboxUser(
            PF.PFPlayerEntity entity,
            XUserHandle user,
            AccountCreation accountCreation,
            out Task<PF.PFResult> task)
        {
            task = null;
#if MICROSOFT_GDK_SUPPORT
            RefreshWithXboxUserMarker.Begin();
            try
            {
                var request = new PF.PFAuthenticationLoginWithXUserRequest { CreateAccount =
                    CreatesAccount(accountCreation), UserHandle = user.Handle };
                task = entity.AuthenticationReLoginWithXUserAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                RefreshWithXboxUserMarker.End();
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
#else
            return KitResult.Failure(KitErrorCode.FeatureUnavailable);
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        // The value of CreateAccount in the SDK's request of an Xbox sign-in.
        [HotPath]
        private static bool CreatesAccount(AccountCreation accountCreation) => accountCreation
            == AccountCreation.CreateWhenMissing;
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Starts the GDK's add of the default user, the user who started the game, without a window.
        // It is the only add of the GDK's simplified user model, as Godot NetRumble uses it:
        // Microsoft Learn ("XUserAddAsync", gdk-2604) asks such games to use only AddDefaultUserSilently,
        // and the GDK refuses AddDefaultUserAllowingUI there with E_INVALIDARG. Success: the GDK runs the completion,
        // or it ran it already, also for a call that did not start (com.unity.microsoft.gdk 1.7.0,
        // Runtime/XAsyncExtensions.cs, lines 1588-1604). A failure: the call threw, so no completion comes.
        [HotPath]
        internal static KitResult StartAddDefaultUser(Gdk.XUserAddCompleted completed)
        {
            AddUserMarker.Begin();
            try
            {
                _ = Gdk.SDK.XUserAddAsync(Gdk.XUserAddOptions.AddDefaultUserSilently, completed);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                AddUserMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        internal static void CloseUser(XUserHandle user)
        {
            CloseUserMarker.Begin();
            try
            {
                Gdk.SDK.XUserCloseHandle(user);
            }
            finally
            {
                CloseUserMarker.End();
            }
        }

        // The classic gamertag of the user. It is the gamertag that Godot NetRumble publishes as the display name.
        // It holds only ASCII letters, digits, commas and spaces, at most 15 of them (Microsoft Learn,
        // "Classic gamertags", gdk-2604). Unity's GDK package makes a new string builder and a new
        // string for it (com.unity.microsoft.gdk 1.7.0, Runtime/XExtensions.cs, lines 185-218).
        [HotPath]
        internal static KitResult GetGamertag(XUserHandle user, out string gamertag)
        {
            gamertag = null;
            int hresult;
            string read;
            GetGamertagMarker.Begin();
            try
            {
                hresult = Gdk.SDK.XUserGetGamertag(user, Gdk.XUserGamertagComponent.Classic, out read);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                GetGamertagMarker.End();
            }

            if (hresult < 0)
            {
                return SdkFailure(hresult);
            }

            if (string.IsNullOrEmpty(read))
            {
                return SdkFailure(MissingData);
            }

            gamertag = read;
            return KitResult.Success;
        }
#endif

        // Reads the entity of a finished sign-in. A sign-in that found no account, and could create none,
        // gives NotFound with the HRESULT of PlayFab and no retry hint: a retry gets the same answer.
        [HotPath]
        internal static KitResult ReadSignIn(PF.PFResult<PF.PFPlayerEntity> result, out PF.PFPlayerEntity entity)
        {
            entity = null;
            if (result is null)
            {
                return SdkFailure(MissingData);
            }

            int hresult;
            PF.PFPlayerEntity player;
            ReadResultMarker.Begin();
            try
            {
                hresult = result.HResult;
                player = hresult < 0 ? null : result.Result;
            }
            finally
            {
                ReadResultMarker.End();
            }

            if (hresult == AccountNotFound)
            {
                return KitResult.Failure(KitErrorCode.NotFound, hresult, retryMayHelp: false);
            }

            if (hresult < 0)
            {
                return SdkFailure(hresult);
            }

            if (player is null)
            {
                return SdkFailure(MissingData);
            }

            entity = player;
            return KitResult.Success;
        }

        // Reads the outcome of a finished call whose answer the sign-in needs
        // only as an HRESULT: a refresh, or a change of the display name.
        [HotPath]
        internal static KitResult ReadOutcome(PF.PFResult result)
        {
            if (result is null)
            {
                return SdkFailure(MissingData);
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

            return hresult < 0 ? SdkFailure(hresult) : KitResult.Success;
        }

        // The ID of the entity. The SDK makes the strings of the key, and the PlayFab adapter keeps only the ID as a
        // value.
        [HotPath]
        internal static KitResult GetEntityId(PF.PFEntity entity, out EntityId entityId)
        {
            entityId = default;
            int hresult;
            string id;
            GetEntityKeyMarker.Begin();
            try
            {
                PF.PFResult<PF.PFEntityKey> key = entity.GetEntityKey();
                hresult = key.HResult;
                id = hresult < 0 ? null : key.Result.Id;
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                GetEntityKeyMarker.End();
            }

            if (hresult < 0)
            {
                return SdkFailure(hresult);
            }

            return string.IsNullOrEmpty(id) ? SdkFailure(MissingData) : EntityId.FromText(id, out entityId);
        }

        // Closes the native handle of the entity. A PlayFab call that runs with the entity ends normally, because each
        // call takes its own reference to the entity when it starts (the public PlayFab C SDK, PlayFab/PlayFabCSdk
        // at 1d292fe: Source/PlayFabCore/Source/Api/PFEntity.cpp, line 31; PFAuthentication_Xbox.cpp, line 235;
        // Source/PlayFabServices/Source/Generated/PFAccountManagement.cpp, line 3807).
        [HotPath]
        internal static KitResult CloseEntity(PF.PFEntity entity)
        {
            if (entity is null)
            {
                return KitResult.Success;
            }

            DisposeEntityMarker.Begin();
            try
            {
                entity.Dispose();
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                DisposeEntityMarker.End();
            }

            return KitResult.Success;
        }

        // The Xbox sandbox of the PC. The check of Xbox ID claims sends it as the sandbox of the players' Xbox tokens.
        [HotPath]
        internal static KitResult GetSandboxId(out string sandboxId)
        {
            sandboxId = null;
            int hresult;
            string read;
            SandboxIdMarker.Begin();
            try
            {
                hresult = Gdk.SDK.XSystemGetXboxLiveSandboxId(out read);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                SandboxIdMarker.End();
            }

            if (hresult < 0)
            {
                return SdkFailure(hresult);
            }

            if (string.IsNullOrEmpty(read))
            {
                return SdkFailure(MissingData);
            }

            sandboxId = read;
            return KitResult.Success;
        }

        // The native request needs the sandbox: the GDK 260404 header PFAccountManagementTypes.h,
        // line 3466, does not mark it optional. The SDK copies the request into native memory
        // before the call returns (InteropWrapper/PlayFabServices/Generated/PFAccountManagement.cs,
        // lines 5751-5753), so the caller may reuse its array of XUIDs at once.
        [HotPath]
        internal static KitResult GetTitlePlayersFromXboxLiveIds(
            PF.PFEntity entity,
            string sandboxId,
            string[] xboxLiveIds,
            out Task<PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse>> task)
        {
            task = null;
            var request = new PF.PFAccountManagementGetTitlePlayersFromXboxLiveIDsRequest
            {
                Sandbox = sandboxId,
                XboxLiveIds = xboxLiveIds
            };
            GetTitlePlayersMarker.Begin();
            try
            {
                task = entity.AccountManagementGetTitlePlayersFromXboxLiveIDsAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                GetTitlePlayersMarker.End();
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
        }

        // The request names no entity, so PlayFab changes the name of the entity that makes the call:
        // the signed-in player's title player account (the GDK 260404 header PFAccountManagementTypes.h,
        // lines 3526-3529). Godot NetRumble names the entity. Without it, the SDK copies no entity key,
        // and the PlayFab adapter needs no read of the key, which makes the key's strings. The SDK copies the request
        // into native memory before the call returns (InteropWrapper/PlayFabServices/Generated/PFAccountManagement.cs,
        // lines 5817-5821), so the PlayFab adapter keeps no reference to the name.
        [HotPath]
        internal static KitResult SetDisplayName(
            PF.PFEntity entity,
            string displayName,
            out Task<PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse>> task)
        {
            task = null;
            var request = new PF.PFAccountManagementSetDisplayNameRequest { DisplayName = displayName };
            SetDisplayNameMarker.Begin();
            try
            {
                task = entity.AccountManagementSetDisplayNameAsync(request);
            }
            catch (Exception exception)
            {
                return Failure(exception);
            }
            finally
            {
                SetDisplayNameMarker.End();
            }

            return task is null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
        }

        // Reads the title player account that owns the XUID.
        // The owner is empty when no account of the title owns it. A missing entry,
        // or an entry without a title player account, means no owner. A failure gives an empty owner too.
        [HotPath]
        internal static KitResult ReadOwner(
            PF.PFResult<PF.PFAccountManagementGetTitlePlayersFromProviderIDsResponse> result,
            string xboxUserIdText,
            out EntityId owner)
        {
            owner = default;
            if (result is null)
            {
                return SdkFailure(MissingData);
            }

            int hresult;
            Dictionary<string, PF.PFEntityLineage> accounts;
            ReadResultMarker.Begin();
            try
            {
                hresult = result.HResult;
                accounts = hresult < 0 ? null : result.Result.TitlePlayerAccounts;
            }
            finally
            {
                ReadResultMarker.End();
            }

            if (hresult < 0)
            {
                return SdkFailure(hresult);
            }

            if (accounts is null)
            {
                return KitResult.Success;
            }

            foreach (KeyValuePair<string, PF.PFEntityLineage> account in accounts)
            {
                if (!string.Equals(account.Key, xboxUserIdText))
                {
                    continue;
                }

                string titlePlayerAccountId = account.Value.TitlePlayerAccountId;
                return string.IsNullOrEmpty(titlePlayerAccountId)
                    ? KitResult.Success
                    : EntityId.FromText(titlePlayerAccountId, out owner);
            }

            return KitResult.Success;
        }

        private static KitResult SdkFailure(int hresult)
            => KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: true);

        private static KitResult Failure(Exception exception) =>
            KitResult.Failure(
                KitErrorCode.SdkError,
                exception.HResult < 0 ? exception.HResult : CallFailed,
                retryMayHelp: false);
    }
}
