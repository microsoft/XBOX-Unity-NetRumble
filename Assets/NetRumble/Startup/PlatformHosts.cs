// The platform hosts of every sign-in: the Xbox Gaming Runtime, the XBOX user and the PlayFab adapter, in start and
// stop order.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// The platform hosts that every sign-in needs: the Xbox Gaming Runtime, the XBOX user and the PlayFab adapter.
    /// They start in the order that the PlayFab adapter asks for, and they stop in the reverse order.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The runtime starts first, because every GDK call needs it. The PlayFab adapter starts last,
    /// because it checks that the runtime runs, and its XBOX sign-in borrows the handle of the XBOX user. When the
    /// runtime or the PlayFab adapter cannot start, the log says why, and the caller goes on without XBOX or PlayFab
    /// services.
    /// </para>
    /// <para>
    /// <see cref="Stop()"/> stops the PlayFab adapter first. Only when its shutdown ends does it close
    /// the XBOX user and stop the runtime. In the Editor, that end can come after Play Mode.
    /// The runtime stops only when every GDK call has called back.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    public sealed class PlatformHosts
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private readonly KeptRuntimeExit _keptRuntimeExit = new KeptRuntimeExit(new WindowsProcessEnd());
#endif

        private PlatformHosts(
            GamingRuntimeHost runtime,
            IPackageIdentity packageIdentity,
            XboxUsers xboxUsers,
            PlayFabRuntimeHost playFab)
        {
            Runtime = runtime;
            PackageIdentity = packageIdentity;
            XboxUsers = xboxUsers;
            PlayFab = playFab;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // A Windows player whose stop keeps the runtime open ends its process at once after its own end, because
            // the end of the process could wait for the runtime's task queue with no limit. A shutdown of the PlayFab
            // adapter that keeps the XBOX side open keeps the runtime open too, because the runtime's stop never runs
            // then.
            runtime.StopReported += _keptRuntimeExit.Record;
            playFab.ShutdownEnded += _keptRuntimeExit.Record;
#endif
        }

        /// <summary>The Xbox Gaming Runtime.</summary>
        public GamingRuntimeHost Runtime { get; }

        /// <summary>Whether the PC process has the identity of an installed package.</summary>
        public IPackageIdentity PackageIdentity { get; }

        /// <summary>The XBOX user, which the online account adds.</summary>
        public XboxUsers XboxUsers { get; }

        /// <summary>The host of the PlayFab adapter, with the PlayFab sign-in.</summary>
        public PlayFabRuntimeHost PlayFab { get; }

        /// <summary>
        /// Starts the runtime, the XBOX user and the PlayFab adapter,
        /// for a scene that starts its own services (<see cref="OwnStartup"/>).
        /// </summary>
        public static PlatformHosts Start()
        {
            var hosts = Begin(development: null);
            hosts.StartPlayFab();
            return hosts;
        }

        /// <summary>
        /// Starts the runtime, and makes the XBOX user and the host of the PlayFab adapter.
        /// <see cref="StartPlayFab"/> starts the PlayFab adapter.
        /// </summary>
        internal static PlatformHosts Begin(IDevelopmentStartup? development)
        {
            // It does not start while an earlier Play Mode session still owns it, or while a runtime of
            // the PlayFab adapter still holds the process, and then this session has no XBOX or PlayFab services.
            var runtime = new GamingRuntimeHost(new PlayFabAdapterRuntimes());
            var runtimeStart = runtime.Start();
            PlatformOutcomes.GamingRuntimeStarted(runtimeStart, runtime.StartCode);
            var packageIdentity = new XboxPackageIdentity();
            PlatformOutcomes.PackageIdentityChecked(packageIdentity.State);

            // The stop can come after the owner of the hosts has gone,
            // in the Editor after Play Mode, so its line has a static writer.
            runtime.StopReported += PlatformOutcomes.GamingRuntimeStopReported;
            WarnNotStarted(
                runtimeStart,
                "the Xbox Gaming Runtime did not start, so no XBOX service works in this session.");
            development?.RuntimeStarted(runtime);

            var xboxUsers = new XboxUsers(runtime);
            var playFab = development?.CreatePlayFab(runtime, xboxUsers) ?? new PlayFabRuntimeHost(runtime, xboxUsers);
            return new PlatformHosts(runtime, packageIdentity, xboxUsers, playFab);
        }

        /// <summary>Starts the PlayFab adapter, which adds its own quit handler.</summary>
        internal void StartPlayFab()
        {
            var playFabStart = PlayFab.Start();
            PlatformOutcomes.PlayFabAdapterStarted(playFabStart, PlayFab.StartCode, PlayFab.StartKitError);
            WarnNotStarted(playFabStart, "The PlayFab adapter did not start, so no PlayFab service works in this "
                + "session.");
        }

        /// <summary>
        /// Runs the GDK callbacks that are ready, then updates the
        /// XBOX user and pumps the PlayFab adapter. Call it once a frame.
        /// </summary>
        public void Update()
        {
            Runtime.DispatchCompletions();
            XboxUsers.Update();
            PlayFab.Pump();
        }

        /// <summary>Stops the PlayFab adapter, and then the XBOX user and the runtime. Sign the player out
        /// first.</summary>
        public void Stop() => Stop(beforeXboxUserCloses: null);

        /// <param name="beforeXboxUserCloses">Ends the XBOX services of
        /// the caller after the PlayFab adapter's shutdown, or null.</param>
        internal void Stop(Action? beforeXboxUserCloses)
        {
            // The end of the PlayFab adapter's shutdown comes before the XBOX side stops, so its line comes first.
            PlayFab.ShutdownEnded += PlatformOutcomes.PlayFabAdapterShutdownEnded;
            PlayFab.Stop(() =>
            {
                beforeXboxUserCloses?.Invoke();
                StopXboxSide();
            });
        }

        private void StopXboxSide()
        {
            var heldUser = XboxUsers.CurrentUser is not null;
            XboxUsers.Dispose();
            PlatformOutcomes.XboxUserClosed(heldUser);

            // The host reports how its stop went: stopped, not running, waiting for GDK calls, or kept open.
            Runtime.Stop();
        }

        /// <summary>
        /// In a Windows player whose stop kept the Gaming Runtime open, ends the process at once, after its line.
        /// Elsewhere, it does nothing. Call it last in the owner's end, after <see cref="Stop()"/>.
        /// </summary>
        public void EndIfRuntimeKept()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            _keptRuntimeExit.EndIfKept();
#endif
        }

        /// <summary>
        /// Says in words that a service did not start. The outcome line before it
        /// has the status and the code. Neither holds the raw detail of the result.
        /// </summary>
        private static void WarnNotStarted(PlatformResult result, string notStarted)
        {
            if (result.Succeeded)
            {
                return;
            }

            // The caller goes on without the service, so the offline paths of development builds still work.
            var message = $"NetRumble start-up: {notStarted} Its status is {result.Status}.";

            if (result.Status == PlatformStatus.Unavailable)
            {
                Debug.LogWarning(message);
            }
            else
            {
                Debug.LogError(message);
            }
        }
    }
}
