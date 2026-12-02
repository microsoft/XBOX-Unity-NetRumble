using System;
using Unity.Profiling;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Calls the game's GDK completion dispatcher for the runtime, on the main thread,
    // during the shutdown only. The dispatcher is game code, so this is a boundary:
    // an exception becomes fixed text with its HRESULT in the log. Only the first exception reaches the log,
    // so a shutdown that calls the dispatcher once a frame cannot flood the console.
    // ReportRepeatedFailures writes the number of the others. Its marker shows the dispatch apart in a measurement.
    internal sealed class GuardedGdkCompletions
    {
        private const string ThrewMessage =
            "The GDK completion dispatcher of the game threw an exception. "
                + "The PlayFab adapter keeps calling it, but GDK callbacks may not run.";
        private const string ThrewAgainMessage =
            "The GDK completion dispatcher of the game threw more exceptions. Their number:";

        private static readonly ProfilerMarker DispatchMarker =
            new ProfilerMarker(KitMarkerNames.Gdk + "CompletionDispatch");

        private readonly IGdkCompletionDispatcher _dispatcher;
        private readonly FirstExceptionLog _throws;

        // dispatcher: the game's dispatcher, not null. KitRuntime.Create checks it.
        internal GuardedGdkCompletions(IGdkCompletionDispatcher dispatcher, KitLog log)
        {
            _dispatcher = dispatcher;
            _throws = new FirstExceptionLog(log);
        }

        // True when the dispatcher has thrown at least once.
        internal bool HasThrown => _throws.HasThrown;

        // Runs the GDK completion callbacks that are ready now. A callback may call back into the PlayFab adapter.
        internal void Run()
        {
            DispatchMarker.Begin();
            try
            {
                _dispatcher.DispatchReadyCompletions();
            }
            catch (Exception exception)
            {
                _throws.Report(ThrewMessage, exception);
            }
            finally
            {
                DispatchMarker.End();
            }
        }

        // Writes the number of the exceptions that Run did not log.
        internal void ReportRepeatedFailures() => _throws.ReportRepeated(ThrewAgainMessage);
    }
}
