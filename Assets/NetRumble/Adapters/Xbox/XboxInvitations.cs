// The game's requests to join from XBOX: accepted invitations and protocol activations, each address read once.
// Ported from Godot NetRumble activity_service.gd and MonoGame NetRumble
// GameCoreActivityService.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Social;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The events that carry the requests to join to the game, after the start of <see cref="XboxInvitations"/>.
    /// </summary>
    /// <remarks>
    /// Zero is not a choice of events, so an unset value never reads as one: it means that no event carries a request.
    /// </remarks>
    public enum JoinRequestEvents : byte
    {
        /// <summary>
        /// The activation event of the GDK, through the game's own binding:
        /// the accepted invitations, the pending invitations and the protocol activations.
        /// </summary>
        Activation = 1,

        /// <summary>
        /// The deprecated events of accepted invitations and of protocol activations that Unity's GDK package wraps. No
        /// pending invitation comes.
        /// </summary>
        InvitationAndProtocol = 2,
    }

    /// <summary>
    /// The start of the registrations for the requests to join, for the start-up's outcome line:
    /// whether requests can come, through which events, and why the activation event
    /// did not hold when the deprecated events took its place. It holds no address.
    /// </summary>
    public readonly struct JoinRequestsStart
    {
        private JoinRequestsStart(
            PlatformResult result,
            JoinRequestEvents events,
            PlatformResult activation,
            int activationCode)
        {
            Result = result;
            Events = events;
            Activation = activation;
            ActivationCode = activationCode;
        }

        /// <summary>
        /// Ok when the registrations hold. Unavailable in a build without the GDK, or while the Gaming Runtime does
        /// not run. Failed when the GDK refused one of the deprecated registrations; the other one still holds.
        /// </summary>
        public PlatformResult Result { get; }

        /// <summary>The events that carry the requests, or zero when the adapter registered for none.</summary>
        public JoinRequestEvents Events { get; }

        /// <summary>
        /// The registration for the activation event: Ok when it holds. Unavailable when the
        /// player's GDK library has no such event, and when the adapter registered for nothing.
        /// Failed when the GDK refused it, with <see cref="ActivationCode"/>.
        /// </summary>
        public PlatformResult Activation { get; }

        /// <summary>The HRESULT of a refused registration for the activation event, or 0.</summary>
        public int ActivationCode { get; }

        internal static JoinRequestsStart Unregistered(PlatformResult result)
            => new JoinRequestsStart(result, default, PlatformResult.Unavailable(), 0);

        internal static JoinRequestsStart ThroughActivation()
            => new JoinRequestsStart(PlatformResult.Ok(), JoinRequestEvents.Activation, PlatformResult.Ok(), 0);

        internal static JoinRequestsStart ThroughInvitationAndProtocol(
            PlatformResult result,
            PlatformResult activation,
            int activationCode)
            => new JoinRequestsStart(result, JoinRequestEvents.InvitationAndProtocol, activation, activationCode);
    }

    /// <summary>
    /// NetRumble's requests to join from XBOX (<see cref="IJoinRequests"/>): an invitation that the
    /// player accepted, and a join that the platform starts, through the activation event of the GDK.
    /// It also gives the game each pending invitation, which the game accepts or declines.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The start.</b> The start-up calls <see cref="Start"/> after the Gaming
    /// Runtime has started and before the first screen, so a request that started the
    /// game reaches the game too. The registrations hold until <see cref="Stop"/>.
    /// </para>
    /// <para>
    /// <b>The events.</b> Unity's GDK package 1.7.0 wraps only the invitation and activation calls that the GDK
    /// of April 2026 marks deprecated, and no call of pending invitations. So the adapter first registers for
    /// the activation event of the GDK through a binding of the game's own (<see cref="GameActivationEvents"/>),
    /// which gives the accepted and the pending invitations and the protocol activations.
    /// When the player's GDK library has no such event, or the GDK refuses the registration,
    /// the adapter registers for the deprecated events of the package, as before, and no pending invitation comes.
    /// <see cref="JoinRequestsStart"/> tells the start-up which events hold.
    /// </para>
    /// <para>
    /// <b>Pending invitations.</b> The platform gives an invitation that the player has not accepted yet as pending.
    /// The adapter makes no request of it: it raises <see cref="PendingReceived"/> with a
    /// <see cref="PendingInvitation"/>, which keeps the address inside the adapter's accept.
    /// The start-up answers it, as Godot and MonoGame do: at once, or after the player's answer while a play runs.
    /// An accept goes to the platform on the main thread, and the platform then gives the
    /// invitation again as an accepted invitation, which takes the same way as every other one.
    /// <see cref="PendingAcceptEnded"/> gives the end of each accept, for its line. A failed accept drops the
    /// invitation, as Godot does, and an invitation with no address gets that end at once, with no question.
    /// </para>
    /// <para>
    /// <b>Threads.</b> The platform can call back on a thread that the game does not own:
    /// the activation event and the protocol activations come on the process task queue.
    /// So a callback only keeps the address, under a lock, and <see cref="Update"/> reads each
    /// address once on the main thread and raises its event there, in the order of arrival.
    /// </para>
    /// <para>
    /// <b>One read.</b> <see cref="JoinAddress"/> reads the address of each request:
    /// the connection string of the match, decoded once, or the player whose match the address names.
    /// An address that asks for no join that the game can make raises <see cref="AddressRefused"/>
    /// with its problem and kind only, so the start-up can write one line with no value.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK calls. In every other build, and while the
    /// Gaming Runtime does not run, <see cref="Start"/> gives <see cref="PlatformStatus.Unavailable"/> and no
    /// request comes. An address holds a way into a match and IDs that name players, so the class never writes it,
    /// keeps it only until the next update, and never shows it in a result. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxInvitations : IJoinRequests
    {
        private readonly GamingRuntimeHost _runtime;
        private readonly IMonotonicClock _clock;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly AddressMailbox _mailbox = new AddressMailbox();
        private bool _started;
        private bool _stopped;
#if MICROSOFT_GDK_SUPPORT
        private GameActivationEvents? _activation;
        private Gdk.XGameInviteRegistrationToken? _invitations;
        private Gdk.XGameProtocolActivationToken? _protocolActivations;
#endif

        /// <param name="runtime">The host of the Gaming Runtime, which must run before the start.</param>
        /// <param name="clock">The clock of the online flows, which times each accept of a pending invitation.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxInvitations(GamingRuntimeHost runtime, IMonotonicClock clock)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <inheritdoc />
        public event Action<JoinRequest>? Requested;

        /// <inheritdoc />
        public event Action<PendingInvitation>? PendingReceived;

        /// <summary>
        /// An address asked for no join that the game can make. It gives the kind of the event
        /// and the problem, never a part of the address. Raised from <see cref="Update"/>.
        /// </summary>
        public event Action<JoinRequestKind, JoinAddressProblem>? AddressRefused;

        /// <summary>
        /// The accept of a pending invitation ended: its result, its HRESULT and its time, never a part of the address.
        /// After an accept that worked, the platform gives the invitation again as an accepted invitation. Raised on
        /// the main thread, from the game's accept, or from <see cref="Update"/> for an invitation with no address.
        /// </summary>
        public event Action<XboxCallEnd>? PendingAcceptEnded;

        /// <summary>
        /// Registers for the requests to join: the activation event of the GDK,
        /// else the deprecated events of accepted invitations and protocol activations.
        /// Call it once, after the start of the host of the Gaming Runtime and before the first screen.
        /// </summary>
        /// <returns>
        /// Whether requests can come, through which events, and why the activation event did not hold, if it did not.
        /// </returns>
        /// <exception cref="InvalidOperationException">The registrations have started before.</exception>
        public JoinRequestsStart Start()
        {
            _thread.Verify();

            if (_started || _stopped)
            {
                throw new InvalidOperationException("The registrations for requests to join start only once.");
            }

            _started = true;
#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                return JoinRequestsStart.Unregistered(
                    PlatformResult.Fail(
                        PlatformStatus.Unavailable,
                        "The Xbox Gaming Runtime does not run, so no request to join can come."));
            }

            var activation = RegisterActivationEvent(out int activationCode);

            return activation.Succeeded
                ? JoinRequestsStart.ThroughActivation()
                : JoinRequestsStart.ThroughInvitationAndProtocol(
                    RegisterInvitationAndProtocolEvents(),
                    activation,
                    activationCode);
#else
            return JoinRequestsStart.Unregistered(
                PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT)."));
#endif
        }

        /// <summary>
        /// Reads each address that arrived since the last update, once, in the order of arrival. It gives the game each
        /// pending invitation (<see cref="PendingReceived"/>), and it raises <see cref="Requested"/> or
        /// <see cref="AddressRefused"/> for each other address. Call it once a frame.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            while (_mailbox.TryTake(out var kind, out var address))
            {
                switch (kind)
                {
                    case AddressKind.PendingInvitation:
                        HandOver(address);
                        break;
                    case AddressKind.AcceptedInvitation:
                        Read(JoinRequestKind.AcceptedInvitation, address);
                        break;
                    case AddressKind.ProtocolActivation:
                        Read(JoinRequestKind.ProtocolActivation, address);
                        break;
                }
            }
        }

        /// <summary>
        /// Ends the registrations and drops each address that waits, at the end of the game.
        /// Nothing reads a request after it. A second call does nothing.
        /// </summary>
        public void Stop()
        {
            _thread.Verify();

            if (_stopped)
            {
                return;
            }

            _stopped = true;
            _mailbox.Close();
#if MICROSOFT_GDK_SUPPORT
            // Each wait makes sure that no callback runs after the call.
            // No callback waits for the main thread, so a wait cannot block on this thread.
            var activation = _activation;
            _activation = null;
            activation?.Unregister();

            var invitations = _invitations;
            _invitations = null;

            if (invitations is not null)
            {
                _ = Gdk.SDK.XGameInviteUnregisterForEvent(invitations, true);
            }

            var protocolActivations = _protocolActivations;
            _protocolActivations = null;

            if (protocolActivations is not null)
            {
                _ = Gdk.SDK.XGameProtocolUnregisterForActivation(protocolActivations, true);
            }
#endif
        }

        private void Read(JoinRequestKind kind, string address)
        {
            if (JoinAddress.TryRead(kind, address, out var request, out var problem))
            {
                Requested?.Invoke(request);
            }
            else
            {
                AddressRefused?.Invoke(kind, problem);
            }
        }

        // Gives the game a pending invitation to answer, with the address kept inside its accept. An invitation with no
        // address cannot be accepted, so its end comes at once, with no question, as Godot ignores it with a warning.
        private void HandOver(string address)
        {
            if (address.Length == 0)
            {
                AcceptPending(address);
                return;
            }

            PendingReceived?.Invoke(new PendingInvitation(() => AcceptPending(address)));
        }

        // Accepts one pending invitation, as Godot and MonoGame do,
        // and tells the end of the accept with its time: the call runs on the main thread.
        private void AcceptPending(string address)
        {
            _thread.Verify();
            var started = _clock.NowMilliseconds;
            var result = Accept(address, out int code);
            var end = new XboxCallEnd(result, code, TimeSpan.FromMilliseconds(_clock.NowMilliseconds - started));
            PendingAcceptEnded?.Invoke(end);
        }

        private PlatformResult Accept(string address, out int code)
        {
            code = 0;

            if (address.Length == 0)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "The pending invitation carried no address to accept.");
            }
#if MICROSOFT_GDK_SUPPORT
            // A pending invitation comes only through the activation event,
            // and the stop ends that event: an answer after the stop finds no event.
            if (_activation is not { } activation)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The activation event does not hold, so no pending invitation can be accepted.");
            }

            try
            {
                code = activation.AcceptPendingInvite(address);
            }
            catch (Exception missing) when (missing is DllNotFoundException || missing is EntryPointNotFoundException)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The player's GDK runtime library cannot accept a pending invitation.");
            }

            return Gdk.HR.SUCCEEDED(code)
                ? PlatformResult.Ok()
                : PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XGameActivationAcceptPendingInvite", code));
#else
            return PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        // The activation event of the GDK, through the game's own binding, on the process task queue:
        // the accepted and the pending invitations and the protocol activations.
        // Unavailable when the player's GDK library has no such event.
        private PlatformResult RegisterActivationEvent(out int code)
        {
            try
            {
                code = GameActivationEvents.Register(_mailbox.ReceiveActivation, out _activation);
            }
            catch (Exception missing) when (missing is DllNotFoundException || missing is EntryPointNotFoundException)
            {
                code = 0;
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The player's GDK runtime library has no activation event, which came with the GDK of April 2026.");
            }

            return _activation is null
                ? PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XGameActivationRegisterForEvent", code))
                : PlatformResult.Ok();
        }

        // The deprecated events that Unity's GDK package wraps, when the activation event does not hold: the accepted
        // invitations and the protocol activations, and no pending invitation.
        private PlatformResult RegisterInvitationAndProtocolEvents()
        {
            // The invitations come on the task queue of Unity's GDK package, the queue of the host.
            int invitations = Gdk.SDK.XGameInviteRegisterForEvent(_mailbox.ReceiveInvitation, out var invitationToken);
            _invitations = Gdk.HR.SUCCEEDED(invitations) ? invitationToken : null;

            // Unity's GDK package has no form of this call with its own task queue.
            // A null queue is the process task queue, whose callbacks can run on a
            // thread of the pool, so the callback only keeps the address, under a lock.
            int protocolActivations = Gdk.SDK.XGameProtocolRegisterForActivation(
                null,
                IntPtr.Zero,
                _mailbox.ReceiveProtocolActivation,
                out var protocolToken);
            _protocolActivations = Gdk.HR.SUCCEEDED(protocolActivations) ? protocolToken : null;

            if (_invitations is null)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XGameInviteRegisterForEvent", invitations));
            }

            return _protocolActivations is null
                ? PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XGameProtocolRegisterForActivation", protocolActivations))
                : PlatformResult.Ok();
        }
#endif

        /// <summary>
        /// What an address in the mailbox came with: a request of one kind, or a pending invitation to accept.
        /// </summary>
        private enum AddressKind : byte
        {
            AcceptedInvitation = 1,
            ProtocolActivation = 2,
            PendingInvitation = 3,
        }

        /// <summary>
        /// The addresses from the GDK's callbacks until the main thread reads them.
        /// A callback can run on a thread of the pool, so every member locks.
        /// </summary>
        private sealed class AddressMailbox
        {
            private readonly object _gate = new object();
            private readonly Queue<(AddressKind Kind, string Address)> _addresses = new Queue<(AddressKind, string)>();
            private bool _closed;

            /// <summary>
            /// The callback of the deprecated invitations. It returns into native code, so it must not throw.
            /// </summary>
            public void ReceiveInvitation(IntPtr context, string inviteUri)
                => Keep(AddressKind.AcceptedInvitation, inviteUri);

            /// <summary>
            /// The callback of the deprecated protocol activations. It returns into native code, so it must not throw.
            /// </summary>
            public void ReceiveProtocolActivation(IntPtr context, string protocolUri)
                => Keep(AddressKind.ProtocolActivation, protocolUri);

#if MICROSOFT_GDK_SUPPORT
            /// <summary>
            /// The receiver of the activation event. It returns into native code, so it must not throw.
            /// </summary>
            public void ReceiveActivation(GameActivationKind kind, string address)
            {
                switch (kind)
                {
                    case GameActivationKind.AcceptedGameInvite:
                        Keep(AddressKind.AcceptedInvitation, address);
                        return;
                    case GameActivationKind.Protocol:
                        Keep(AddressKind.ProtocolActivation, address);
                        return;
                    case GameActivationKind.PendingGameInvite:
                        Keep(AddressKind.PendingInvitation, address);
                        return;
                    default:
                        // A file activation: NetRumble has no file type, so it reads nothing of it.
                        return;
                }
            }
#endif

            /// <summary>Takes the oldest address, or returns false when none waits.</summary>
            public bool TryTake(out AddressKind kind, out string address)
            {
                lock (_gate)
                {
                    if (_addresses.Count == 0)
                    {
                        kind = default;
                        address = string.Empty;
                        return false;
                    }

                    (kind, address) = _addresses.Dequeue();
                    return true;
                }
            }

            /// <summary>Drops the addresses that wait, and keeps no later address.</summary>
            public void Close()
            {
                lock (_gate)
                {
                    _closed = true;
                    _addresses.Clear();
                }
            }

            // An event without an address keeps an empty one,
            // so its read ends in a line with its problem, never in silence.
            private void Keep(AddressKind kind, string? address)
            {
                lock (_gate)
                {
                    if (!_closed)
                    {
                        _addresses.Enqueue((kind, address ?? string.Empty));
                    }
                }
            }
        }
    }
}
