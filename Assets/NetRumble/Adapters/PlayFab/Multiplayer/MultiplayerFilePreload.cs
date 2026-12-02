using System;
using System.Threading;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Multiplayer
{
    // Loads the native file of the PlayFab Multiplayer library on one background thread, once, so that the library's
    // first start on the main thread finds the file loaded. On a PC, the first open of that file waited in the kernel
    // for about 3 seconds in about half of the first launches of a newly copied player, and the start froze a frame for
    // that time. The load is one call that needs no start of the library (MultiplayerCalls.LoadNativeFile).
    // IL2CPP keeps each native library that it loaded, so the later start resolves its calls with no new load.
    //
    // The thread exists from the creation of the lobbies, and it waits until the game asks for the load.
    // Near the first main menu, a thread start waited in the kernel for about 3 seconds too,
    // so the main thread starts no thread when it asks. The thread writes only its state,
    // with Interlocked. Everything else, also the log, stays on the main thread.
    internal sealed class MultiplayerFilePreload
    {
        // The longest wait of a start of the library for the load.
        // Then the start goes on, and it can wait for the load itself.
        internal static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

        private const int Parked = 0;
        private const int Asked = 1;
        private const int Loaded = 2;
        private const int Failed = 3;
        private const int Stopped = 4;

        private readonly ManualResetEvent _wake;
        private readonly Thread _thread;

        // Parked, Asked, Loaded, Failed or Stopped. Both threads change it, with Interlocked only.
        private int _state;
        private int _failureHResult;

        // The main thread only.
        private bool _started;
        private MonotonicTime _waitEnd;

        // The lobbies make it at creation, which is the warm-up of their allocations:
        // the thread, its delegate and its event.
        internal MultiplayerFilePreload()
        {
            _wake = new ManualResetEvent(false);
            _thread = new Thread(Run) { IsBackground = true, Name = "The PlayFab adapter file load" };
        }

        // Starts the thread, which waits for Ask or Stop.
        // PlayerLobbies.Create calls it once, after the runtime took the lobbies.
        internal void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            _thread.Start();
        }

        // Asks for the load. Only the first call after Start does something;
        // later calls, and calls after Stop, do nothing.
        [HotPath]
        internal void Ask(MonotonicTime now)
        {
            if (_started && Interlocked.CompareExchange(ref _state, Asked, Parked) == Parked)
            {
                _waitEnd = now + WaitLimit;
                _wake.Set();
            }
        }

        // True while the asked load runs and the wait limit has not passed.
        [HotPath]
        internal bool IsLoading(MonotonicTime now) => Volatile.Read(ref _state) == Asked && now < _waitEnd;

        // True when the asked load still runs after the wait limit.
        [HotPath]
        internal bool IsLate(MonotonicTime now) => Volatile.Read(ref _state) == Asked && now >= _waitEnd;

        // True when the load failed. The start of the library then loads
        // the file itself, as before, and reports its own failure.
        [HotPath]
        internal bool HasFailed(out KitResult failure)
        {
            bool failed = Volatile.Read(ref _state) == Failed;
            failure = failed
                ? KitResult.Failure(KitErrorCode.SdkError, Volatile.Read(ref _failureHResult), retryMayHelp: false)
                : KitResult.Success;
            return failed;
        }

        // Ends a thread that still waits, at the shutdown of the lobbies.
        // A load that runs ends by itself, and a background thread does not keep the process alive.
        internal void Stop()
        {
            if (Interlocked.CompareExchange(ref _state, Stopped, Parked) == Parked && _started)
            {
                _wake.Set();
            }
        }

        // The background thread. Ask or Stop sets the event once,
        // and only before this thread reads the state, so it can close the event.
        private void Run()
        {
            _wake.WaitOne();
            _wake.Dispose();
            if (Volatile.Read(ref _state) != Asked)
            {
                return;
            }

            KitResult loaded = MultiplayerCalls.LoadNativeFile();
            if (loaded.Failed)
            {
                Volatile.Write(ref _failureHResult, loaded.HResult);
            }

            Interlocked.Exchange(ref _state, loaded.Succeeded ? Loaded : Failed);
        }
    }
}