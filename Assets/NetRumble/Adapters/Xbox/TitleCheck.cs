// Checks that the game runs as its configured title, and in development builds in its configured sandbox.
#nullable enable

using System;
using NetRumble.Platform;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>The part of the title check that a failed check names. The part never comes with its value.</summary>
    public enum TitleCheckPart : byte
    {
        /// <summary>The check passed, or it could not run, because the Gaming Runtime does not run.</summary>
        None = 0,

        /// <summary>The game configuration could not be read.</summary>
        Configuration = 1,

        /// <summary>The running title: the Gaming Runtime runs another title, or it cannot give the title.</summary>
        Title = 2,

        /// <summary>
        /// The sandbox of the device: the configuration does not list it, or the Gaming Runtime cannot give it.
        /// Only the Editor and development builds compare the sandbox.
        /// </summary>
        Sandbox = 3,
    }

    /// <summary>
    /// The result of one title check, with the part that failed and the code of a failed GDK call, so that the start-up
    /// can write its outcome line without the raw detail of the result.
    /// </summary>
    public readonly struct TitleCheckResult
    {
        internal TitleCheckResult(PlatformResult result, TitleCheckPart part, int code)
        {
            Result = result;
            Part = part;
            Code = code;
        }

        /// <summary>The result of the check.</summary>
        public PlatformResult Result { get; }

        /// <summary>The part that failed, or None.</summary>
        public TitleCheckPart Part { get; }

        /// <summary>The HRESULT of the GDK call that failed, or 0 when no GDK call failed.</summary>
        public int Code { get; }
    }

    /// <summary>
    /// Checks that the game runs as the title that the game configuration names, and in the Editor
    /// and development builds, on a device in a sandbox that the configuration names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A wrong title or sandbox is a common cause of failed sign-ins. In a sandbox that the title
    /// is not in, the platform can even close the game when it asks the player to sign in. So run
    /// this check before the first XBOX call of a sign-in. It gives a status that names the
    /// cause: <see cref="PlatformStatus.WrongSandbox"/> for the sandbox, and
    /// <see cref="PlatformStatus.NoPackageIdentity"/> for the title and for a game
    /// configuration that cannot be read.
    /// </para>
    /// <para>
    /// The check reads the game configuration once, when it is made. The title cannot change
    /// while the game runs, but the sandbox can, because it is set outside the game. So each
    /// check asks the Gaming Runtime again: for the title, and in the Editor and development
    /// builds for the sandbox. The check also gives the SCID of the configuration to the XBOX
    /// saves, so that the configuration has one reader, and the place where it found the
    /// configuration to the start-up's outcome line (<see cref="ConfigPlace"/>).
    /// </para>
    /// <para>
    /// No build names a title or a sandbox in a result or in <see cref="ToString"/>, so no log
    /// line can hold one. A failed check names only the part that differs
    /// (<see cref="TitleCheckPart"/>), and the code of a failed GDK call.
    /// </para>
    /// <para>
    /// Only the Editor and development builds compare the sandbox (<see cref="ComparesSandbox"/>).
    /// There the check passes only in a sandbox that the configuration lists, so a test device in
    /// another sandbox gets a clear message before any XBOX call. A release build compares only
    /// the title, because the certification lab installs and launches the package in sandboxes
    /// of its own, which the configuration of a test title does not list.
    /// </para>
    /// <para>Use the check on the main thread only.</para>
    /// </remarks>
    public sealed class TitleCheck
    {
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly GamingRuntimeHost _runtime;
        private readonly GameConfig? _config;
        private readonly PlatformResult _readResult;

        private TitleCheck(
            GamingRuntimeHost runtime,
            GameConfig? config,
            PlatformResult readResult,
            GameConfigPlace configPlace)
        {
            _runtime = runtime;
            _config = config;
            _readResult = readResult;
            ConfigPlace = configPlace;
        }

        /// <summary>
        /// True when this build compares the sandbox of the device: in the Editor and in development builds. A release
        /// build compares only the title.
        /// </summary>
        public static bool ComparesSandbox => UnityEngine.Debug.isDebugBuild;

        /// <summary>
        /// The sandbox of the title: the first sandbox that the game configuration names. The
        /// message for a wrong sandbox names it. Null when the check did not read the
        /// configuration, and in a release build, which never ends a check with WrongSandbox.
        /// </summary>
        public string? TitleSandbox => ComparesSandbox ? _config?.FirstSandbox : null;

        /// <summary>
        /// The SCID of the title: the service configuration ID that the game configuration names.
        /// The XBOX saves need it. Null when the check did not read the configuration, or when the
        /// configuration names no SCID.
        /// </summary>
        public string? Scid => _config?.Scid;

        /// <summary>
        /// Where the check found the game configuration, for the start-up's outcome line: NotRead when
        /// the Gaming Runtime does not run, and None when no place holds the file.
        /// </summary>
        public GameConfigPlace ConfigPlace { get; }

        /// <summary>
        /// Makes the check, and reads the game configuration that the Gaming Runtime uses. Make it
        /// after the start of <paramref name="runtime"/>. Without a running Gaming Runtime, it
        /// reads nothing, and every check ends with Unavailable.
        /// </summary>
        public static TitleCheck ReadGameConfig(GamingRuntimeHost runtime)
        {
            if (runtime is null)
            {
                throw new ArgumentNullException(nameof(runtime));
            }

            if (!runtime.IsRunning)
            {
                return new TitleCheck(runtime, null, NotRunning(), GameConfigPlace.NotRead);
            }

            return GameConfig.TryFind(out GameConfigPlace place, out var config, out var problem)
                ? new TitleCheck(runtime, config, PlatformResult.Ok(), place)
                : new TitleCheck(runtime, null, PlatformResult.Fail(PlatformStatus.NoPackageIdentity, problem), place);
        }

        /// <summary>
        /// Compares the running title, and in the Editor and development builds the sandbox of
        /// this device, with the game configuration. Run it before the first XBOX call of a sign-in.
        /// </summary>
        /// <returns>
        /// Ok when what this build compares matches. NoPackageIdentity when the configuration
        /// could not be read, or when the Gaming Runtime cannot give the title or runs another
        /// title. Unavailable when the Gaming Runtime does not run. In the Editor and development
        /// builds only: WrongSandbox when this device is in a sandbox that the configuration does
        /// not name, and Failed when the Gaming Runtime cannot give the sandbox.
        /// </returns>
        public PlatformResult Check() => Compare().Result;

        /// <summary>
        /// The same check as <see cref="Check"/>, with the part that failed and the code of a failed GDK call, for the
        /// start-up's outcome line.
        /// </summary>
        public TitleCheckResult Compare()
        {
            _thread.Verify();

            if (!_runtime.IsRunning)
            {
                return new TitleCheckResult(NotRunning(), TitleCheckPart.None, 0);
            }

            if (_config is null)
            {
                return new TitleCheckResult(_readResult, TitleCheckPart.Configuration, 0);
            }

#if MICROSOFT_GDK_SUPPORT
            int titleResult = Gdk.SDK.XGameGetXboxTitleId(out uint runningTitle);

            if (Gdk.HR.FAILED(titleResult))
            {
                return Failed(
                    PlatformStatus.NoPackageIdentity,
                    TitleCheckPart.Title,
                    titleResult,
                    GdkCallText.Describe("XGameGetXboxTitleId", titleResult));
            }

            if (runningTitle != _config.TitleId)
            {
                return Failed(
                    PlatformStatus.NoPackageIdentity,
                    TitleCheckPart.Title,
                    0,
                    "The Gaming Runtime runs another title than the game configuration names.");
            }

            if (!ComparesSandbox)
            {
                return new TitleCheckResult(PlatformResult.Ok(), TitleCheckPart.None, 0);
            }

            int sandboxResult = Gdk.SDK.XSystemGetXboxLiveSandboxId(out string sandbox);

            if (Gdk.HR.FAILED(sandboxResult))
            {
                return Failed(
                    PlatformStatus.Failed,
                    TitleCheckPart.Sandbox,
                    sandboxResult,
                    GdkCallText.Describe("XSystemGetXboxLiveSandboxId", sandboxResult));
            }

            return _config.Lists(sandbox)
                ? new TitleCheckResult(PlatformResult.Ok(), TitleCheckPart.None, 0)
                : Failed(
                    PlatformStatus.WrongSandbox,
                    TitleCheckPart.Sandbox,
                    0,
                    "This device is in a sandbox that the game configuration does not name.");
#else
            return new TitleCheckResult(NotRunning(), TitleCheckPart.None, 0);
#endif
        }

        /// <summary>The game configuration, for the log. It names no title and no sandbox, in any build.</summary>
        public override string ToString() => _config is null ? "no game configuration" : "the game configuration";

        private static PlatformResult NotRunning()
            => PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "The Gaming Runtime does not run, so nothing can give the running title and sandbox.");

#if MICROSOFT_GDK_SUPPORT
        private static TitleCheckResult Failed(PlatformStatus status, TitleCheckPart part, int code, string detail)
            => new TitleCheckResult(PlatformResult.Fail(status, detail), part, code);
#endif
    }
}
