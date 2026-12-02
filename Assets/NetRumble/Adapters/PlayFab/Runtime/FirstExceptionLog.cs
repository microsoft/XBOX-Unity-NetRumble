using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The state of a guard that catches the exceptions of the code that it calls, with its two reports.
    // Report writes the first exception as fixed text with its HRESULT, and it only counts each later one,
    // so a guard that runs once a frame cannot flood the console. ReportRepeated writes that count.
    // Each guard makes its own instance at setup, keeps its own messages and decides when to write the count.
    // It never forgets the first exception, so each guard writes at most one exception with its HRESULT in its life.
    // The guards of the game's text checks report on hot paths, so the two reports allocate nothing.
    // This is a class and not a struct, because a struct in a readonly field would change only a copy of itself.
    // Use it on the main thread only.
    internal sealed class FirstExceptionLog
    {
        private readonly KitLog _log;
        private bool _hasThrown;
        private long _unreportedThrows;

        // log: the log of the runtime, not null.
        internal FirstExceptionLog(KitLog log)
        {
            _log = log;
        }

        // True when Report got at least one exception.
        internal bool HasThrown => _hasThrown;

        // Writes the first exception as an error, with its HRESULT.
        // It counts each later exception, and it does not write it.
        [HotPath]
        internal void Report(string message, Exception exception)
        {
            if (_hasThrown)
            {
                _unreportedThrows++;
                return;
            }

            _hasThrown = true;
            _log.WriteException(LogLevel.Error, message, exception);
        }

        // Writes the number of the exceptions that Report counted since the last write,
        // as an error, and starts the count again. It writes nothing when that number is 0.
        [HotPath]
        internal void ReportRepeated(string message)
        {
            if (_unreportedThrows == 0)
            {
                return;
            }

            _log.Write(LogLevel.Error, message, _unreportedThrows);
            _unreportedThrows = 0;
        }
    }
}
