// The local player in the PlayFab adapter's Party: added before a sign-in's first network, removed only at the online
// exit. Ported from Godot NetRumble party_service.gd and chat_service.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The local player in the PlayFab adapter's Party (<see cref="PartyOwner"/>). The player must be in Party before a
    /// Party network starts, because the PlayFab adapter then makes the player's chat control, which the network
    /// connects.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The add.</b> <see cref="PlayFabPartyNetworks"/> asks for the player when a network is to start,
    /// inside the deadline of its request. The presence then adds the player who signed in with an Xbox user, once.
    /// The PlayFab adapter's Party owner needs Xbox services first (<see cref="XboxServicesHost"/>), for its privacy
    /// checks. When the PlayFab adapter took the player out for its own reason, such as a permission that the rules
    /// took back or a restart of the multiplayer services, the next network adds the player again.
    /// </para>
    /// <para>
    /// <b>The removal.</b> Only the online exit removes the player (<see cref="BeginRemoval"/>),
    /// before the PlayFab sign-out: Party then takes the player out of every network, and the PlayFab adapter cleans
    /// Party up. The PlayFab adapter's time limit for an operation of its Party owner bounds the removal.
    /// </para>
    /// <para>
    /// The start-up makes one presence for the PlayFab sign-in. <see cref="PlayFabPartyNetworks"/> moves its work
    /// forward once a frame. Use it on the main thread only. It writes no log line, and no result names a player.
    /// </para>
    /// </remarks>
    public sealed class PartyPresence
    {
        private readonly PartyOwner _owner;
        private readonly PlayerSignIn _signIn;
        private readonly XboxServicesHost _xboxServices;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private OperationHandle _add;
        private bool _hasAdd;
        private OperationHandle _removal;
        private bool _hasRemoval;
        private bool _removalWanted;

        // The request that started the add, and the add's failure, which goes to that request only.
        private RequestId _addFor;
        private PlatformResult _addFailure;
        private bool _hasAddFailure;

        /// <param name="owner">The PlayFab adapter's Party owner.</param>
        /// <param name="signIn">The PlayFab adapter's sign-in, with the player who signed in with an Xbox user.</param>
        /// <param name="xboxServices">The game's Xbox services, which the PlayFab adapter's privacy checks
        /// need.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public PartyPresence(PartyOwner owner, PlayerSignIn signIn, XboxServicesHost xboxServices)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _xboxServices = xboxServices ?? throw new ArgumentNullException(nameof(xboxServices));
        }

        /// <summary>
        /// True when the local player is out of Party: no player was added, or the removal has ended.
        /// False while the player is in Party, and while an add or a removal runs.
        /// </summary>
        public bool IsRemoved
        {
            get
            {
                _thread.Verify();
                var state = _owner.State;
                return !_removalWanted
                    && !_hasAdd
                    && !_hasRemoval
                    && (state == PartyOwnerState.NoLocalPlayer || state == PartyOwnerState.ShutDown);
            }
        }

        /// <summary>
        /// Starts to take the local player out of Party, for the online exit.
        /// The work starts in the next update of <see cref="PlayFabPartyNetworks"/>,
        /// so a caller may call it from inside any event. A second call does nothing.
        /// </summary>
        /// <remarks>
        /// Leave each network first, so that the other players see a normal leave. A network that still runs ends with
        /// <see cref="ConnectionEndReason.Failed"/>.
        /// </remarks>
        public void BeginRemoval()
        {
            _thread.Verify();
            _removalWanted = true;
        }

        /// <summary>
        /// Brings the local player into Party for <paramref name="request"/>. Ok when the player is ready,
        /// null while the player is not ready yet, and a failure when the add cannot happen or failed.
        /// </summary>
        internal PlatformResult? MakeReady(RequestId request)
        {
            if (_removalWanted)
            {
                return PlatformResult.Fail(PlatformStatus.Failed, "The local player leaves Party for the online exit.");
            }

            if (_hasAddFailure)
            {
                _hasAddFailure = false;

                // A failure of an add that another request started is old news: this request starts its own add.
                if (_addFor == request)
                {
                    return _addFailure;
                }
            }

            switch (_owner.State)
            {
                case PartyOwnerState.LocalPlayerReady:
                    return PlatformResult.Ok();

                // The PlayFab adapter adds the player, or it takes the player out for its own reason; the next state
                // decides.
                case PartyOwnerState.AddingLocalPlayer:
                case PartyOwnerState.RemovingLocalPlayer:
                    return null;

                case PartyOwnerState.NoLocalPlayer:
                    return StartAdd(request);

                default:
                    return PlatformResult.Fail(PlatformStatus.Unavailable, "The PlayFab adapter's Party shuts down.");
            }
        }

        /// <summary>
        /// Releases each operation that has ended, and starts the removal that the online exit asked for.
        /// </summary>
        internal void Update()
        {
            if (_hasAdd && _add.TryGetResult(out var added))
            {
                _ = _add.Release();
                _hasAdd = false;

                if (added.Failed)
                {
                    _addFailure = KitResults.ToPlatform("PartyOwner.AddXboxPlayer", added);
                    _hasAddFailure = true;
                }
            }

            if (_hasRemoval && _removal.TryGetResult(out _))
            {
                _ = _removal.Release();
                _hasRemoval = false;
            }

            if (_removalWanted && !_hasRemoval)
            {
                AdvanceRemoval();
            }
        }

        private PlatformResult? StartAdd(RequestId request)
        {
            if (_hasAdd)
            {
                return null;
            }

            if (!_xboxServices.IsRunning)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "Xbox services do not run, so the PlayFab adapter cannot add the player to Party.");
            }

            var started = _owner.AddXboxPlayer(_signIn, out var operation);

            if (started.Succeeded)
            {
                _add = operation;
                _hasAdd = true;
                _addFor = request;
                return null;
            }

            return KitResults.IsWorthRetry(started) ? null : KitResults.ToPlatform("PartyOwner.AddXboxPlayer", started);
        }

        private void AdvanceRemoval()
        {
            switch (_owner.State)
            {
                case PartyOwnerState.AddingLocalPlayer:
                case PartyOwnerState.LocalPlayerReady:
                    // A full pool refuses the removal for a moment: the next update tries again.
                    var started = _owner.RemoveLocalPlayer(out var operation);

                    if (started.Succeeded)
                    {
                        _removal = operation;
                        _hasRemoval = true;
                    }

                    return;

                // The PlayFab adapter takes the player out already, for its own reason.
                case PartyOwnerState.RemovingLocalPlayer:
                    return;

                default:
                    _removalWanted = false;
                    return;
            }
        }
    }
}
