// The console's source of the game's process events: Unity's XBOX life cycle events, for suspend, resume and constrain.
// Godot NetRumble takes the same events from its console engine in main.gd.
#nullable enable

using System;
using System.Diagnostics;
using NetRumble.Platform;
using UnityEngine;
using UnityEngine.WindowsGames;

namespace NetRumble.Startup
{
    /// <summary>
    /// The console's source of the platform's process events. Unity's console player takes the
    /// system's notices of the game life cycle, and raises them through <see cref="WindowsGamesPLM"/>:
    /// the suspend, the resume with the time suspended, and each change of the resources, which constrains the game.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unity holds the system's suspend until the game calls <see cref="WindowsGamesPLM.AmReadyToSuspendNow"/>,
    /// and the game has 1 s from the system's notice. So the handlers of <see cref="Suspending"/> run the steps of
    /// the suspend first, and this source makes the call after them, also when a step failed. No step starts a wait.
    /// </para>
    /// <para>
    /// Unity raises the events from its event queue, on the main thread, as Unity's manual of the console module and
    /// Microsoft's Unity sample of the game life cycle use them. Each event writes its outcome line with its thread
    /// (<see cref="LifecycleOutcomes"/>), so a run shows the thread. The source follows the events only from
    /// <see cref="Listen"/>, at the end of the start-up, so that an event finds every part of the suspend joined.
    /// </para>
    /// <para>
    /// Only a console player compiles this assembly, because <see cref="WindowsGamesPLM"/> is in Unity's console
    /// module. The source registers itself with <see cref="ConsoleLifecycles"/> before the first scene loads.
    /// </para>
    /// <para>Make it, start it and dispose of it on the main thread.</para>
    /// </remarks>
    internal sealed class ConsoleLifecycle : IConsoleLifecycle
    {
        // A longer time suspended changes no step, and a time span holds this one with no overflow.
        private static readonly TimeSpan LongestSuspend = TimeSpan.FromDays(3650);

        private readonly int _mainThreadId = Environment.CurrentManagedThreadId;
        private bool _constrained;
        private bool _listening;

        /// <summary>
        /// Reads whether the game starts constrained. It follows no event until <see cref="Listen"/>.
        /// </summary>
        public ConsoleLifecycle()
            => _constrained =
                WindowsGamesPLM.GetResourceAvailability() == WindowsGamesPLM.ResourceAvailability.Constrained;

        /// <inheritdoc />
        public event Action<SuspendKind>? Suspending;

        /// <inheritdoc />
        public event Action<TimeSpan>? Resumed;

        /// <inheritdoc />
        public event Action<bool>? ConstrainedChanged;

        /// <inheritdoc />
        public bool IsConstrained => _constrained;

        private bool OnMainThread => Environment.CurrentManagedThreadId == _mainThreadId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => ConsoleLifecycles.Register(() => new ConsoleLifecycle());

        /// <summary>
        /// Starts to follow Unity's events. Call it once,
        /// at the end of the start-up, after every part of the suspend has joined.
        /// </summary>
        public void Listen()
        {
            if (_listening)
            {
                return;
            }

            _listening = true;
            WindowsGamesPLM.OnApplicationSuspendingEvent += OnSuspending;
            WindowsGamesPLM.OnResumingEvent += OnResuming;
            WindowsGamesPLM.OnResourceAvailabilityChangedEvent += OnResourceAvailabilityChanged;
        }

        /// <summary>
        /// Stops following Unity's events, at the end of the game.
        /// With no listener, Unity ends a later suspend by itself.
        /// </summary>
        public void Dispose()
        {
            if (!_listening)
            {
                return;
            }

            _listening = false;
            WindowsGamesPLM.OnApplicationSuspendingEvent -= OnSuspending;
            WindowsGamesPLM.OnResumingEvent -= OnResuming;
            WindowsGamesPLM.OnResourceAvailabilityChangedEvent -= OnResourceAvailabilityChanged;
        }

        /// <summary>
        /// The time suspended that Unity gives: zero for a value that
        /// is not a time, and at most <see cref="LongestSuspend"/>.
        /// </summary>
        private static TimeSpan TimeSuspendedOf(double seconds)
            => seconds > 0d
                ? (seconds < LongestSuspend.TotalSeconds ? TimeSpan.FromSeconds(seconds) : LongestSuspend)
                : TimeSpan.Zero;

        /// <summary>
        /// Tells Unity that the console may suspend the game now, after the line of the time that the steps took.
        /// </summary>
        private static void ReadyToSuspend(Stopwatch sinceEvent)
        {
            try
            {
                LifecycleOutcomes.ConsoleSuspendReady(sinceEvent.Elapsed);
            }
            finally
            {
                // Unity holds the system's suspend until this call, so it comes also when a step or the line failed.
                WindowsGamesPLM.AmReadyToSuspendNow();
            }
        }

        /// <summary>Runs the steps of the suspend at once, and then lets the console suspend the game.</summary>
        /// <param name="midLoad">True when Unity's engine was in the middle of a load, so the event came late.</param>
        private void OnSuspending(bool midLoad)
        {
            var sinceEvent = Stopwatch.StartNew();

            try
            {
                LifecycleOutcomes.ConsoleSuspendReceived(midLoad, OnMainThread);
                Suspending?.Invoke(SuspendKind.Suspend);
            }
            finally
            {
                ReadyToSuspend(sinceEvent);
            }
        }

        /// <summary>
        /// Passes the resume on, with the time suspended. The steps of the resume run in the next update.
        /// </summary>
        private void OnResuming(double secondsSuspended)
        {
            LifecycleOutcomes.ConsoleEventReceived(ConsoleEvent.Resume, OnMainThread);
            Resumed?.Invoke(TimeSuspendedOf(secondsSuspended));
        }

        /// <summary>Passes a change of the constrain on. An event that repeats the state changes nothing.</summary>
        private void OnResourceAvailabilityChanged(bool amConstrained)
        {
            LifecycleOutcomes.ConsoleEventReceived(
                amConstrained ? ConsoleEvent.Constrain : ConsoleEvent.Unconstrain,
                OnMainThread);

            if (amConstrained == _constrained)
            {
                return;
            }

            _constrained = amConstrained;
            ConstrainedChanged?.Invoke(amConstrained);
        }
    }
}
