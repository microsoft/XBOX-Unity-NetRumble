using System;
using System.Threading.Tasks;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Owns PlayFab services for the runtime: it starts them, and it makes the service configuration of the title.
    // It refuses services that something else started,
    // because it closes only the services that it started. The runtime closes it only when every
    // subsystem reports IsShutDown and every SDK task has ended, so package handles close first.
    // The close disposes the service configuration, and then it starts PFServices.UninitializeAsync.
    // The public SDK API cannot cancel that call. For the call, the SDK keeps a native callback,
    // a GC handle and a native block (the SDK's InteropWrapper/AsyncHelpers.cs, lines 70-88). Its callback first
    // completes the Task (InteropWrapper/PlayFabServices/PFServices.cs, line 69, called at AsyncHelpers.cs line 109),
    // and only then frees the handle and the block and returns to native code (AsyncHelpers.cs, lines 118-119).
    // So the end of the Task shows that the SDK has set the result, not that its callback has returned. No public SDK
    // API shows when the callback has returned. This is a limitation of the SDK: the package documentation lists it.
    // The runtime waits for the Task to end, and nothing here drops it. Each call into the SDK runs inside its
    // own profiler marker, so a measurement shows the SDK's garbage apart. Use it on the main thread only.
    internal sealed class PlayFabServices
    {
        private const string EndpointPrefix = "https://";
        private const string EndpointSuffix = ".playfabapi.com";
        private const string AlreadyStartedText =
            "PlayFab services or PlayFab Core were started already, by the game or by an earlier session. "
                + "The PlayFab adapter must start them itself, so it did not start.";
#if UNITY_EDITOR
        // A script reload that does not honor the reload lock can leave the services of the last session started.
        // Only the source of the public PlayFab C SDK shows this, so the text says "can".
        private const string AlreadyStartedMessage =
            AlreadyStartedText
                + " If Unity reloaded the scripts while the PlayFab adapter still ran, KitRuntime.Create can fail "
                + "until you restart the Editor.";
#else
        private const string AlreadyStartedMessage = AlreadyStartedText;
#endif
        private const string NotStartedMessage = "PlayFab services did not start.";
        private const string NoServiceConfigMessage =
            "The PlayFab adapter could not make the service configuration of the title.";
        private const string CloseFailedMessage = "PlayFab services did not close.";
        private const string ServiceConfigNotDisposedMessage = "The PlayFab adapter could not dispose a service "
            + "configuration.";

        private static readonly ProfilerMarker InitializeMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFServices.Initialize");
        private static readonly ProfilerMarker CreateServiceConfigMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFCore.CreateServiceConfig");
        private static readonly ProfilerMarker DisposeServiceConfigMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFServiceConfig.Dispose");
        private static readonly ProfilerMarker UninitializeMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFServices.UninitializeAsync");
        private static readonly ProfilerMarker ResultMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PFResult.HResult");

        private readonly KitLog _log;
        private readonly KitDiagnostics _diagnostics;
        private PF.PFServiceConfig _serviceConfig;
        private Task<PF.PFResult> _closing;
        private KitResult _closeResult;
        private ServicesState _state;

        // diagnostics: the diagnostics of the settings, for the outcome of a failed close.
        internal PlayFabServices(KitLog log, KitDiagnostics diagnostics)
        {
            _log = log;
            _diagnostics = diagnostics;
        }

        // True when the close has ended, with its outcome in CloseResult. Until then, PlayFab services are open,
        // or the SDK's callback for their close can still run.
        internal bool IsClosed => _state == ServicesState.Closed;

        // The outcome of the close, once it has ended: success after a confirmed close, or when the PlayFab adapter
        // never started the services, and a failure when the SDK could not close them or when the close could not
        // start.
        internal KitResult CloseResult => _closeResult;

        // The service configuration of the title, for the sign-in with an Xbox user.
        // It is null before Start succeeds and after the close begins.
        internal PF.PFServiceConfig ServiceConfig => _serviceConfig;

        // Starts PlayFab services and makes the service configuration of the title.
        // After a failure, close it: it closes only what it started.
        internal KitResult Start(string titleId)
        {
            if (_state != ServicesState.NotStarted)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitResult started = StartServices();
            if (started.Failed)
            {
                _log.Write(LogLevel.Error, NotStartedMessage, in started);
                return started;
            }

            _state = ServicesState.Running;
            KitResult configured = MakeServiceConfig(titleId, out _serviceConfig);
            if (configured.Failed)
            {
                _log.Write(LogLevel.Error, NoServiceConfigMessage, in configured);
            }

            return configured;
        }

        // Starts the close. It disposes the service configuration, then it starts PFServices.UninitializeAsync.
        internal void BeginClose()
        {
            if (_state == ServicesState.NotStarted)
            {
                // The PlayFab adapter did not start the services, so it closes nothing.
                EndClose(KitResult.Success);
                return;
            }

            if (_state != ServicesState.Running)
            {
                return;
            }

            DisposeServiceConfig(ref _serviceConfig);
            KitResult started = StartUninitialize(out Task<PF.PFResult> closing);
            if (started.Failed)
            {
                EndClose(started);
                return;
            }

            _closing = closing;
            _state = ServicesState.Closing;
        }

        // Reads the end of the close, once its Task has ended. It is not a hot path: see SdkTaskOutcome.
        internal void UpdateClose()
        {
            if (_state != ServicesState.Closing || !_closing.IsCompleted)
            {
                return;
            }

            KitResult outcome = SdkTaskOutcome.Read(_closing, _diagnostics, out PF.PFResult result);
            _closing = null;
            if (outcome.Succeeded)
            {
                int hresult = HResultOf(result);
                outcome = hresult < 0
                    ? KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: false)
                    : KitResult.Success;
            }

            EndClose(outcome);
        }

        private static bool IsAlreadyStarted(int hresult) =>
            hresult == PF.HRESULT.E_PF_SERVICES_ALREADY_INITIALIZED
                || hresult == PF.HRESULT.E_PF_CORE_ALREADY_INITIALIZED;

        private static KitResult SdkFailure(Exception exception) =>
            KitResult.Failure(KitErrorCode.SdkError, exception.HResult, retryMayHelp: false);

        private static int HResultOf(PF.PFResult result)
        {
            ResultMarker.Begin();
            int hresult = result.HResult;
            ResultMarker.End();
            return hresult;
        }

        private void EndClose(KitResult outcome)
        {
            _closeResult = outcome;
            _state = ServicesState.Closed;
            if (outcome.Failed)
            {
                _log.Write(LogLevel.Error, CloseFailedMessage, in outcome);
            }
        }

        private KitResult StartServices()
        {
            int hresult;
            InitializeMarker.Begin();
            try
            {
                hresult = PF.PFServices.Initialize().HResult;
            }
            catch (Exception exception)
            {
                return SdkFailure(exception);
            }
            finally
            {
                InitializeMarker.End();
            }

            // The PlayFab adapter did not start these services,
            // so it must not close them later: another owner may still use them.
            if (IsAlreadyStarted(hresult))
            {
                _log.Write(LogLevel.Error, AlreadyStartedMessage);
                return KitResult.Failure(KitErrorCode.InvalidState, hresult, retryMayHelp: false);
            }

            return hresult < 0
                ? KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: false)
                : KitResult.Success;
        }

        // Makes the service configuration of a title. The service configuration is null after a failure.
        private static KitResult MakeServiceConfig(string titleId, out PF.PFServiceConfig serviceConfig)
        {
            serviceConfig = null;
            int hresult;
            PF.PFServiceConfig created;
            CreateServiceConfigMarker.Begin();
            try
            {
                PF.PFResult<PF.PFServiceConfig> result =
                    PF.PFCore.CreateServiceConfig(EndpointPrefix + titleId + EndpointSuffix, titleId);
                hresult = result.HResult;
                created = result.Result;
            }
            catch (Exception exception)
            {
                return SdkFailure(exception);
            }
            finally
            {
                CreateServiceConfigMarker.End();
            }

            if (hresult < 0 || created == null)
            {
                return KitResult.Failure(KitErrorCode.SdkError, hresult, retryMayHelp: false);
            }

            serviceConfig = created;
            return KitResult.Success;
        }

        private void DisposeServiceConfig(ref PF.PFServiceConfig field)
        {
            PF.PFServiceConfig serviceConfig = field;
            field = null;
            if (serviceConfig == null)
            {
                return;
            }

            DisposeServiceConfigMarker.Begin();
            try
            {
                serviceConfig.Dispose();
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, ServiceConfigNotDisposedMessage, exception);
            }
            finally
            {
                DisposeServiceConfigMarker.End();
            }
        }

        private KitResult StartUninitialize(out Task<PF.PFResult> closing)
        {
            closing = null;
            UninitializeMarker.Begin();
            try
            {
                closing = PF.PFServices.UninitializeAsync();
            }
            catch (Exception exception)
            {
                return SdkFailure(exception);
            }
            finally
            {
                UninitializeMarker.End();
            }

            return closing == null ? KitResult.Failure(KitErrorCode.InternalError) : KitResult.Success;
        }

        private enum ServicesState
        {
            NotStarted = 0,
            Running = 1,
            Closing = 2,
            Closed = 3,
        }
    }
}
